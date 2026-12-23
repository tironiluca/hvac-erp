using System.Globalization;
using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Pricing;
using HvacErp.Domain.Entities;

namespace HvacErp.Application.Services;

public partial class UnitMatrixService
{
    /// <summary>The most problems sent back; the first ones usually explain the rest.</summary>
    private const int MostProblems = 100;

    private static readonly string[] ImportColumns =
        ["brand", "outdoor", "indoor_brand", "indoor", "size", "combination", "cooling_kw", "heating_kw", "max_indoor_units", "source"];

    /// <summary>What the file says about one outdoor unit; null or empty where it says nothing.</summary>
    private sealed class Named(int line)
    {
        public int Line { get; } = line;
        public int? Most { get; set; }
        public List<string> Sources { get; } = [];
        public Dictionary<int, string?> Units { get; } = [];
        public List<MatrixCombinationDto> Combinations { get; } = [];
        public HashSet<string> Seen { get; } = [];
    }

    /// <inheritdoc />
    public async Task<UnitMatrixImportDto> ImportAsync(Stream file, bool apply, CancellationToken cancellationToken = default)
    {
        var table = await UploadedTable.ReadAsync(file, cancellationToken);
        var columns = new Dictionary<string, int>();
        var ignored = new List<string>();
        for (var i = 0; i < table.Header.Count; i++)
        {
            var known = ImportColumns.FirstOrDefault(c => CsvTable.Normalise(c) == CsvTable.Normalise(table.Header[i]));
            if ((known is null || !columns.TryAdd(known, i)) && table.Header[i].Length > 0)
            {
                ignored.Add(table.Header[i]);
            }
        }
        if (!columns.ContainsKey("outdoor"))
        {
            throw new BusinessRuleException($"The first row must name the columns, with at least 'outdoor'. Known: {string.Join(", ", ImportColumns)}.");
        }

        var problems = new List<ImportProblemDto>();
        var catalogue = new CatalogueNames(await context.Products.AsNoTracking()
            .OrderBy(p => p.Id).Select(p => new CatalogueName(p.Id, p.Brand, p.Model, p.Category)).ToListAsync(cancellationToken));
        var named = Read(table, columns, catalogue, problems);
        var stored = await StoredAsync(named.Keys, cancellationToken);

        var items = new List<UnitMatrixImportItemDto>();
        var changes = new List<(int ProductId, Checked Matrix)>();
        foreach (var (outdoorId, given) in named)
        {
            var before = stored.GetValueOrDefault(outdoorId);
            try
            {
                var matrix = await CheckAsync(
                    new UpdateUnitMatrixRequest(
                        given.Most ?? before?.Most,
                        given.Sources.Count > 0 ? string.Join("; ", given.Sources) : before?.Source,
                        [.. (given.Units.Count > 0 ? given.Units : before?.Units ?? []).Select(u => new MatrixIndoorUnitInput(u.Key, u.Value))],
                        given.Combinations.Count > 0 ? given.Combinations : before?.Combinations.Values.ToList() ?? []),
                    cancellationToken);
                var item = Difference(catalogue.ById[outdoorId], before, matrix);
                items.Add(item);
                if (item is { IsNew: true } or { DetailsChanged: true } || item.IndoorUnits != None || item.Combinations != None)
                {
                    changes.Add((outdoorId, matrix));
                }
            }
            catch (BusinessRuleException ex)
            {
                problems.Add(new ImportProblemDto(given.Line, $"{catalogue.ById[outdoorId].Name}: {ex.Message}"));
            }
        }
        if (named.Count == 0 && problems.Count == 0)
        {
            problems.Add(new ImportProblemDto(1, "The file has no rows."));
        }

        var applied = apply && problems.Count == 0;
        if (applied)
        {
            foreach (var (outdoorId, matrix) in changes)
            {
                await SetAsync(outdoorId, matrix, cancellationToken);
            }
            await context.SaveChangesAsync(cancellationToken);
        }
        return new UnitMatrixImportDto(applied, items, [.. problems.OrderBy(p => p.Line).Take(MostProblems)], problems.Count, ignored);
    }

    /// <summary>What each outdoor unit of the file is said to take, by product. A row can name an indoor unit, a combination or both.</summary>
    private static Dictionary<int, Named> Read(CsvTable table, Dictionary<string, int> columns, CatalogueNames catalogue, List<ImportProblemDto> problems)
    {
        var named = new Dictionary<int, Named>();
        List<CatalogueName>? outdoor = null;
        var (brand, given) = (string.Empty, false);
        foreach (var row in table.Rows)
        {
            string Cell(string column) => columns.TryGetValue(column, out var index) ? row[index].Trim() : string.Empty;
            void Problem(string message) => problems.Add(new ImportProblemDto(row.Line, message));

            // A blank brand or outdoor unit is the one above, as in a table whose cells are merged.
            brand = Cell("brand") is { Length: > 0 } newBrand ? newBrand : brand;
            if (Cell("outdoor") is { Length: > 0 } model)
            {
                (outdoor, given) = (catalogue.Find(ProductCategories.Outdoor, brand, model, out var problem), true);
                if (problem is not null)
                {
                    Problem(problem);
                }
            }
            if (outdoor is null)
            {
                if (!given)
                {
                    Problem("No outdoor unit is named here or above.");
                }
                continue; // said where it was named
            }

            // The same unit in several price lists is several products: the file is about each.
            var about = outdoor.ConvertAll(o => named.TryGetValue(o.Id, out var known) ? known : named[o.Id] = new Named(row.Line));
            var size = Cell("size") is { Length: > 0 } written ? written : null;
            if (Cell("indoor") is { Length: > 0 } indoorModel)
            {
                var indoorBrand = Cell("indoor_brand") is { Length: > 0 } other ? other : outdoor[0].Brand;
                var indoor = catalogue.Find(ProductCategories.Indoor, indoorBrand, indoorModel, out var problem);
                if (problem is not null)
                {
                    Problem(problem);
                }
                else if (indoor!.Any(u => !about[0].Units.TryAdd(u.Id, size)))
                {
                    Problem($"{indoor![0].Name} is already listed for {outdoor[0].Name}.");
                }
                else
                {
                    about.Skip(1).ToList().ForEach(a => indoor!.ForEach(u => a.Units.TryAdd(u.Id, size)));
                }
            }
            else if (size is not null)
            {
                Problem("A size needs the indoor unit it is of.");
            }

            var (cooling, coolingRead) = Number(Cell("cooling_kw"));
            var (heating, heatingRead) = Number(Cell("heating_kw"));
            if (!coolingRead || !heatingRead)
            {
                Problem($"'{Cell(coolingRead ? "heating_kw" : "cooling_kw")}' is not a capacity in kW.");
            }
            if (Cell("combination") is { Length: > 0 } sizes)
            {
                try
                {
                    var combination = UnitMatrix.Join(UnitMatrix.Split(sizes).ConvertAll(Size));
                    if (!about[0].Seen.Add(combination))
                    {
                        Problem($"The combination {combination} is already listed for {outdoor[0].Name}.");
                    }
                    else
                    {
                        about.ForEach(a => a.Combinations.Add(new MatrixCombinationDto(combination, cooling, heating)));
                    }
                }
                catch (BusinessRuleException ex)
                {
                    Problem(ex.Message);
                }
            }
            else if (cooling is not null || heating is not null)
            {
                Problem("A capacity needs the combination it is of.");
            }

            if (Cell("max_indoor_units") is { Length: > 0 } most)
            {
                if (!int.TryParse(most, NumberStyles.None, CultureInfo.InvariantCulture, out var units))
                {
                    Problem($"'{most}' is not a number of indoor units.");
                }
                else if (about[0].Most is { } earlier && earlier != units)
                {
                    Problem($"{outdoor[0].Name} takes {earlier} indoor units at most further up, and {units} here.");
                }
                else
                {
                    about.ForEach(a => a.Most = units);
                }
            }
            if (Cell("source") is { Length: > 0 } source && !about[0].Sources.Contains(source))
            {
                about.ForEach(a => a.Sources.Add(source));
            }
        }
        return named;
    }

    private static (decimal? Value, bool Read) Number(string cell) =>
        cell.Length == 0 ? (null, true) : CsvTable.TryDecimal(cell, out var number) ? (number, true) : (null, false);

    /// <summary>The matrices these outdoor units have now, by product.</summary>
    private async Task<Dictionary<int, Checked>> StoredAsync(IEnumerable<int> outdoorIds, CancellationToken cancellationToken)
    {
        var ids = outdoorIds.ToList();
        var matrices = await context.OutdoorUnitMatrices.AsNoTracking().Where(m => ids.Contains(m.ProductId)).ToListAsync(cancellationToken);
        var matrixIds = matrices.ConvertAll(m => m.Id);
        var units = (await context.MatrixIndoorUnits.AsNoTracking().Where(u => matrixIds.Contains(u.MatrixId)).ToListAsync(cancellationToken)).ToLookup(u => u.MatrixId);
        var combinations = (await context.MatrixCombinations.AsNoTracking().Where(c => matrixIds.Contains(c.MatrixId)).OrderBy(c => c.Id).ToListAsync(cancellationToken)).ToLookup(c => c.MatrixId);
        return matrices.ToDictionary(m => m.ProductId, m => new Checked(
            m.MaxIndoorUnits, m.Source,
            units[m.Id].ToDictionary(u => u.ProductId, u => u.Size),
            combinations[m.Id].ToDictionary(c => c.Sizes, c => new MatrixCombinationDto(c.Sizes, c.CoolingKw, c.HeatingKw))));
    }

    private static readonly ImportCountsDto None = new(0, 0, 0);

    private static UnitMatrixImportItemDto Difference(CatalogueName outdoor, Checked? before, Checked after) => new(
        outdoor.Id, outdoor.Brand, outdoor.Model, before is null,
        Counts(before?.Units ?? [], after.Units), Counts(before?.Combinations ?? [], after.Combinations),
        before is not null && (before.Most, before.Source) != (after.Most, after.Source));

    private static ImportCountsDto Counts<TKey, TValue>(Dictionary<TKey, TValue> before, Dictionary<TKey, TValue> after) where TKey : notnull => new(
        after.Keys.Count(k => !before.ContainsKey(k)),
        after.Count(a => before.TryGetValue(a.Key, out var was) && !Equals(was, a.Value)),
        before.Keys.Count(k => !after.ContainsKey(k)));

    private sealed record CatalogueName(int Id, string Brand, string Model, string? Category)
    {
        public string Name => $"{Brand} {Model}";

        // Compared with every name in the file, so worked out once.
        public string BrandKey { get; } = CsvTable.Normalise(Brand);
        public string ModelKey { get; } = CsvTable.Normalise(Model);
        public string[] WordKeys { get; } = [.. Model.Split(' ').Select(CsvTable.Normalise)];
    }

    /// <summary>
    /// Finds catalogue units by the names a manufacturer's document uses: ignoring case, spaces and hyphens, and by the
    /// code alone where the catalogue's model has the series too (<c>FTXM25R</c> for <c>Perfera FTXM25R</c>).
    /// </summary>
    private sealed class CatalogueNames(List<CatalogueName> units)
    {
        private readonly Dictionary<(string Category, string Brand, string Model), (List<CatalogueName>? Found, string? Problem)> _asked = [];

        public Dictionary<int, CatalogueName> ById { get; } = units.ToDictionary(u => u.Id);

        /// <summary>The unit of that name, once for each price list that has it; null, with the <paramref name="problem"/>, when it is not one unit.</summary>
        public List<CatalogueName>? Find(string category, string brand, string model, out string? problem)
        {
            var asked = (category, CsvTable.Normalise(brand), CsvTable.Normalise(model));
            if (!_asked.TryGetValue(asked, out var answer))
            {
                _asked[asked] = answer = Look(category, asked.Item2, asked.Item3, $"{brand} {model}".Trim());
            }
            problem = answer.Problem;
            return answer.Found;
        }

        private (List<CatalogueName>? Found, string? Problem) Look(string category, string brand, string model, string name)
        {
            var ofBrand = units.Where(u => brand.Length == 0 || u.BrandKey == brand).ToList();
            var named = ofBrand.Where(u => u.ModelKey == model).ToList();
            if (named.Count == 0)
            {
                named = [.. ofBrand.Where(u => u.WordKeys.Contains(model))];
            }

            var kind = category == ProductCategories.Outdoor ? "outdoor" : "indoor";
            var found = named.Where(u => u.Category == category).ToList();
            var names = found.Select(u => u.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return (model.Length == 0 ? 0 : names.Count, named.Count) switch
            {
                (1, _) => (found, null),
                (0, 0) => (null, $"{name} is not in the catalogue."),
                (0, _) => (null, $"{name} is not an {kind} unit."),
                _ => (null, $"{name} can be {string.Join(" or ", names.Take(5))}: write its whole model."),
            };
        }
    }
}
