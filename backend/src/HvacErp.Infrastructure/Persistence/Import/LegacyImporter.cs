using System.Globalization;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using HvacErp.Application.Common;
using HvacErp.Domain.Entities;
using static HvacErp.Application.Common.CsvTable;

namespace HvacErp.Infrastructure.Persistence.Import;

/// <summary>What a CSV file holds.</summary>
public enum ImportKind
{
    /// <summary>Clients, matched on <c>code</c>.</summary>
    Clients,

    /// <summary>Price lists, matched on <c>description</c>.</summary>
    PriceLists,

    /// <summary>Catalogue units, matched on <c>price_list</c> + <c>brand</c> + <c>model</c>.</summary>
    Products,

    /// <summary>What the previous system calls a status, and the status it is here. Stored nowhere: it serves the files after it.</summary>
    Statuses,

    /// <summary>Quotes, matched on <c>number</c> with its version and revision, in one store.</summary>
    Quotes,

    /// <summary>Units, service items and extras of quotes, matched on the quote and the item.</summary>
    QuoteLines,

    /// <summary>Repairs and revisions, matched on <c>client</c> + <c>date</c> + <c>description</c>, in one store.</summary>
    Repairs,

    /// <summary>Service items of repairs, matched on the repair and the item.</summary>
    RepairLines,
}

/// <summary>One file to import: its kind, a name for the report and its text.</summary>
public sealed record ImportFile(ImportKind Kind, string Name, string Text);

/// <summary>
/// Imports clients, the catalogue and open quotes and repairs from CSV exports of a previous system, repeatably: a row whose
/// key already exists updates that row, a new key adds one, so running the same files again changes
/// nothing. A dry run by default; only a run with no rejected row in any file writes, and it writes
/// every file in one transaction.
/// </summary>
/// <remarks>
/// <para>Headers name columns case-insensitively, ignoring spaces, <c>_</c> and <c>-</c>
/// (<c>full_name</c>, <c>Full Name</c>, <c>FullName</c>). Unknown columns are reported and ignored.
/// An empty cell keeps what the database holds: the importer adds and updates, it never erases.</para>
/// <para>Lengths and required fields come from the EF model, so the dry run refuses what the database
/// would. Numbers take either decimal separator (<c>1234.50</c>, <c>1234,50</c>, <c>1.234,50</c>,
/// <c>1,234.50</c>); a single <c>.</c> or <c>,</c> is always the decimal point. Yes/no columns take
/// <c>true/false</c>, <c>yes/no</c>, <c>si/no</c>, <c>1/0</c> or <c>x</c>.</para>
/// <para>Files run in the order given and see each other's rows, so a price-list file before a
/// products file lets the products name the new lists, even in a dry run. The context must work for
/// the tenant being imported into, and write to one of its stores (see <c>SeedContext</c>): rows are
/// stamped and matched there.</para>
/// </remarks>
public sealed partial class LegacyImporter(AppDbContext context)
{
    private static readonly string[] ClientFields =
        [nameof(Client.Code), nameof(Client.FullName), nameof(Client.Address), nameof(Client.City), nameof(Client.Phone),
         nameof(Client.Mobile), nameof(Client.Email), nameof(Client.TaxCode), nameof(Client.ShippingAddress), nameof(Client.ShippingCity)];

    private static readonly string[] PriceListFields =
        [nameof(ProductPriceList.Description), nameof(ProductPriceList.Vat), nameof(ProductPriceList.Markup),
         nameof(ProductPriceList.InitialDiscount), nameof(ProductPriceList.TransportFee), nameof(ProductPriceList.WasteDisposalFee),
         nameof(ProductPriceList.DepositFee), nameof(ProductPriceList.CoversExternalCode)];

    private static readonly string[] ProductFields =
        [nameof(Product.Brand), nameof(Product.Model), nameof(Product.Accessories), nameof(Product.CoolingClass),
         nameof(Product.HeatingClass), nameof(Product.CoverCode), nameof(Product.Color), nameof(Product.Dimensions),
         nameof(Product.Ean), nameof(Product.ExtraPrice), nameof(Product.Filters), nameof(Product.RefWarranty),
         nameof(Product.Stock), nameof(Product.StockNotes), nameof(Product.Location), nameof(Product.MaxBtu),
         nameof(Product.MaxLiters), nameof(Product.Power), nameof(Product.Price), nameof(Product.HydronicPrice),
         nameof(Product.IsHydronic), nameof(Product.PriceNotPrepared), nameof(Product.PricePrepared),
         nameof(Product.NoiseLevel), nameof(Product.RefrigerantGas), nameof(Product.Wifi), nameof(Product.Active)];

    private const string SourceColumn = "source";
    private const string ReferredByColumn = "referredby";
    private const string DiscountTiersColumn = "discounttiers";
    private const string PriceListColumn = "pricelist";
    private const string CategoryColumn = "category";

    /// <summary>
    /// Reads every file into the context and, when <paramref name="apply"/> is set and no row was
    /// rejected, saves them all at once. Otherwise nothing is written.
    /// </summary>
    public async Task<ImportReport> RunAsync(IReadOnlyList<ImportFile> files, bool apply, CancellationToken cancellationToken = default)
    {
        await context.ClientSources.LoadAsync(cancellationToken);
        await context.Clients.LoadAsync(cancellationToken);
        await context.ClientFormerCodes.LoadAsync(cancellationToken);
        await context.ProductPriceLists.Include(p => p.DiscountTiers).LoadAsync(cancellationToken);
        await context.Products.LoadAsync(cancellationToken);
        await LoadOpenWorkAsync(files.Select(f => f.Kind).ToHashSet(), cancellationToken);

        var report = new ImportReport();
        foreach (var file in files)
        {
            var result = new ImportFileReport(file.Name, file.Kind);
            report.Files.Add(result);

            CsvTable table;
            try
            {
                table = CsvTable.Parse(file.Text);
            }
            catch (FormatException ex)
            {
                result.Reject(0, ex.Message);
                continue;
            }

            switch (file.Kind)
            {
                case ImportKind.Clients:
                    ImportClients(table, result);
                    break;
                case ImportKind.PriceLists:
                    ImportPriceLists(table, result);
                    break;
                case ImportKind.Products:
                    ImportProducts(table, result);
                    break;
                case ImportKind.Statuses:
                    ImportStatuses(table, result);
                    break;
                case ImportKind.Quotes:
                    ImportQuotes(table, result);
                    break;
                case ImportKind.QuoteLines:
                    ImportQuoteLines(table, result);
                    break;
                case ImportKind.Repairs:
                    ImportRepairs(table, result);
                    break;
                case ImportKind.RepairLines:
                    ImportRepairLines(table, result);
                    break;
            }
        }

        if (apply && !report.HasRejections)
        {
            MarkEdits();
            await context.SaveChangesAsync(cancellationToken);
            report.Applied = true;
        }
        else
        {
            context.ChangeTracker.Clear();
        }

        return report;
    }

    /// <summary>What the files change counts as edited, so whoever has it open does not save over it unseen.</summary>
    private void MarkEdits()
    {
        var edited = context.ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified)
            .Select(e => e.Entity switch
            {
                IEditedRecord record => record,
                QuoteProduct line => line.Quote,
                QuoteServiceItem line => line.Quote,
                QuoteExtra line => line.Quote,
                RepairServiceItem line => line.Repair,
                _ => null,
            })
            .OfType<IEditedRecord>().Distinct().Where(r => context.Entry(r).State != EntityState.Added).ToList();
        edited.ForEach(r => r.Touch(ImportedBy));
    }

    /// <summary>The clients by code, and by the codes of those merged into them.</summary>
    private Dictionary<string, Client> ClientsByCode()
    {
        var byCode = context.Clients.Local.ToDictionary(c => c.Code, StringComparer.OrdinalIgnoreCase);
        foreach (var former in context.ClientFormerCodes.Local)
        {
            byCode.TryAdd(former.Code, former.Client);
        }
        return byCode;
    }

    private void ImportClients(CsvTable table, ImportFileReport result)
    {
        var columns = MapColumns<Client>(table, ClientFields, [SourceColumn, ReferredByColumn], result);
        if (!Require(columns, result, nameof(Client.Code)))
        {
            return;
        }

        var byCode = ClientsByCode();
        var codeColumn = columns.Fields[nameof(Client.Code)];
        // Every code the file brings, so a referral can name a client further down the file.
        var codesInFile = table.Rows.Select(r => r[codeColumn]).Where(c => c.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var referrals = new List<(Client Client, string Code)>();
        var unchanged = new HashSet<Client>();
        var merged = new List<string>();

        foreach (var row in table.Rows)
        {
            var code = row[codeColumn];
            if (!CheckKey(code.Length == 0 ? null : code, "code", row, seen, result))
            {
                continue;
            }

            var existing = byCode.GetValueOrDefault(code);
            if (existing is not null && !string.Equals(existing.Code, code, StringComparison.OrdinalIgnoreCase))
            {
                // Its values were weighed when it was merged; the old system still has it as it was.
                merged.Add(code);
                result.Unchanged++;
                continue;
            }
            var client = existing ?? new Client();
            var changes = Read(client, columns, row, out var errors, existing is null ? [] : [nameof(Client.Code)]);

            if (existing is null && (!columns.Fields.TryGetValue(nameof(Client.FullName), out var nameColumn) || row[nameColumn].Length == 0))
            {
                errors.Add("full_name is required for a new client");
            }

            ClientSource? source = null;
            if (columns.Specials.TryGetValue(SourceColumn, out var sourceColumn) && row[sourceColumn].Length > 0)
            {
                source = FindOrPlanSource(row[sourceColumn], errors);
            }

            string? referredBy = null;
            if (columns.Specials.TryGetValue(ReferredByColumn, out var referralColumn) && row[referralColumn].Length > 0)
            {
                referredBy = row[referralColumn];
                if (string.Equals(referredBy, code, StringComparison.OrdinalIgnoreCase))
                {
                    errors.Add("referred_by names the client itself");
                }
                else if (!byCode.ContainsKey(referredBy) && !codesInFile.Contains(referredBy))
                {
                    errors.Add($"referred_by '{referredBy}' is not a client code in the file or the database");
                }
            }

            if (errors.Count > 0)
            {
                result.Reject(row.Line, string.Join("; ", errors));
                continue;
            }

            var changed = Apply(client, changes);
            if (source is not null && !ReferenceEquals(client.Source, source) && (source.Id == 0 || client.SourceId != source.Id))
            {
                if (source.Id == 0 && context.Entry(source).State == EntityState.Detached)
                {
                    context.ClientSources.Add(source);
                    result.Notes.Add($"client source '{source.Description}' will be created");
                }
                client.Source = source;
                changed = true;
            }
            if (referredBy is not null)
            {
                referrals.Add((client, referredBy));
            }

            Count(existing is null, changed, result, () =>
            {
                context.Clients.Add(client);
                byCode[client.Code] = client;
            });
            if (existing is not null && !changed)
            {
                unchanged.Add(client);
            }
        }

        if (merged.Count > 0)
        {
            result.Notes.Add($"{merged.Count} rows left alone, their clients were merged into others: {string.Join(", ", merged.Take(10))}{(merged.Count > 10 ? ", …" : "")}");
        }

        // Every row is in place now: resolve the referrals, which may point further down the file.
        foreach (var (client, code) in referrals)
        {
            var referrer = byCode.GetValueOrDefault(code);
            // No referrer: its own row was rejected, so the run writes nothing anyway.
            // The client itself: whoever referred it was merged into it.
            if (referrer is null || ReferenceEquals(client, referrer) || ReferenceEquals(client.ReferredByClient, referrer) || (referrer.Id != 0 && client.ReferredByClientId == referrer.Id))
            {
                continue;
            }
            client.ReferredByClient = referrer;
            if (unchanged.Remove(client))
            {
                result.Unchanged--;
                result.Updated++;
            }
        }
    }

    private void ImportPriceLists(CsvTable table, ImportFileReport result)
    {
        var columns = MapColumns<ProductPriceList>(table, PriceListFields, [DiscountTiersColumn], result);
        if (!Require(columns, result, nameof(ProductPriceList.Description)))
        {
            return;
        }

        var byName = context.ProductPriceLists.Local.ToDictionary(p => p.Description, StringComparer.OrdinalIgnoreCase);
        var nameColumn = columns.Fields[nameof(ProductPriceList.Description)];
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in table.Rows)
        {
            var name = row[nameColumn];
            if (!CheckKey(name.Length == 0 ? null : name, "description", row, seen, result))
            {
                continue;
            }

            var existing = byName.GetValueOrDefault(name);
            var priceList = existing ?? new ProductPriceList();
            var changes = Read(priceList, columns, row, out var errors, existing is null ? [] : [nameof(ProductPriceList.Description)]);

            List<decimal>? tiers = null;
            if (columns.Specials.TryGetValue(DiscountTiersColumn, out var tiersColumn) && row[tiersColumn].Length > 0)
            {
                tiers = [];
                foreach (var part in row[tiersColumn].Split(['|', '+'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    if (TryDecimal(part.TrimEnd('%'), out var percentage) && percentage is >= 0 and < 100)
                    {
                        tiers.Add(percentage);
                    }
                    else
                    {
                        errors.Add($"discount_tiers: '{part}' is not a percentage between 0 and 100");
                    }
                }
            }

            if (errors.Count > 0)
            {
                result.Reject(row.Line, string.Join("; ", errors));
                continue;
            }

            var changed = Apply(priceList, changes);
            var currentTiers = priceList.DiscountTiers.OrderBy(t => t.TierOrder).Select(t => t.Percentage).ToList();
            if (tiers is not null && !currentTiers.SequenceEqual(tiers))
            {
                foreach (var tier in priceList.DiscountTiers.ToList())
                {
                    priceList.DiscountTiers.Remove(tier);
                    if (existing is not null)
                    {
                        context.PriceListDiscountTiers.Remove(tier);
                    }
                }
                for (var i = 0; i < tiers.Count; i++)
                {
                    priceList.DiscountTiers.Add(new PriceListDiscountTier { TierOrder = i + 1, Percentage = tiers[i] });
                }
                changed = true;
            }

            Count(existing is null, changed, result, () =>
            {
                context.ProductPriceLists.Add(priceList);
                byName[priceList.Description] = priceList;
            });
        }
    }

    private void ImportProducts(CsvTable table, ImportFileReport result)
    {
        var columns = MapColumns<Product>(table, ProductFields, [PriceListColumn, CategoryColumn], result);
        if (!Require(columns, result, PriceListColumn, nameof(Product.Brand), nameof(Product.Model)))
        {
            return;
        }

        var priceLists = context.ProductPriceLists.Local.ToDictionary(p => p.Description, StringComparer.OrdinalIgnoreCase);
        var products = context.Products.Local.ToList();
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var listColumn = columns.Specials[PriceListColumn];
        var brandColumn = columns.Fields[nameof(Product.Brand)];
        var modelColumn = columns.Fields[nameof(Product.Model)];

        foreach (var row in table.Rows)
        {
            var (listName, brand, model) = (row[listColumn], row[brandColumn], row[modelColumn]);
            var key = listName.Length == 0 || brand.Length == 0 || model.Length == 0 ? null : $"{listName}\u001f{brand}\u001f{model}";
            if (!CheckKey(key, "price_list, brand and model", row, seen, result))
            {
                continue;
            }

            if (!priceLists.TryGetValue(listName, out var priceList))
            {
                result.Reject(row.Line, $"price list '{listName}' does not exist: import it first, in a price-lists file before this one");
                continue;
            }

            var existing = products.FirstOrDefault(p =>
                (ReferenceEquals(p.PriceList, priceList) || (priceList.Id != 0 && p.PriceListId == priceList.Id))
                && string.Equals(p.Brand, brand, StringComparison.OrdinalIgnoreCase)
                && string.Equals(p.Model, model, StringComparison.OrdinalIgnoreCase));
            var product = existing ?? new Product { PriceList = priceList };
            var changes = Read(product, columns, row, out var errors, existing is null ? [] : [nameof(Product.Brand), nameof(Product.Model)]);
            if (existing is null && (!columns.Fields.TryGetValue(nameof(Product.Price), out var priceColumn) || row[priceColumn].Length == 0))
            {
                errors.Add("price is required for a new product");
            }

            if (columns.Specials.TryGetValue(CategoryColumn, out var categoryColumn) && row[categoryColumn].Length > 0)
            {
                var category = new[] { ProductCategories.Outdoor, ProductCategories.Indoor }
                    .FirstOrDefault(c => string.Equals(c, row[categoryColumn], StringComparison.OrdinalIgnoreCase));
                if (category is null)
                {
                    errors.Add($"category must be {ProductCategories.Outdoor} or {ProductCategories.Indoor}, not '{row[categoryColumn]}'");
                }
                else
                {
                    changes.Add((typeof(Product).GetProperty(nameof(Product.Category))!, category));
                }
            }

            if (errors.Count > 0)
            {
                result.Reject(row.Line, string.Join("; ", errors));
                continue;
            }

            var changed = Apply(product, changes);
            Count(existing is null, changed, result, () =>
            {
                context.Products.Add(product);
                products.Add(product);
            });
        }
    }

    private ClientSource? FindOrPlanSource(string description, List<string> errors)
    {
        var source = context.ClientSources.Local.FirstOrDefault(s => string.Equals(s.Description, description, StringComparison.OrdinalIgnoreCase));
        if (source is not null)
        {
            return source;
        }

        var max = context.Model.FindEntityType(typeof(ClientSource))?.FindProperty(nameof(ClientSource.Description))?.GetMaxLength();
        if (max is not null && description.Length > max)
        {
            errors.Add($"source is longer than {max} characters");
            return null;
        }

        // Created on first use; later rows find it in Local once it is added.
        return _plannedSources.TryGetValue(description, out var planned)
            ? planned
            : _plannedSources[description] = new ClientSource { Description = description };
    }

    private readonly Dictionary<string, ClientSource> _plannedSources = new(StringComparer.OrdinalIgnoreCase);

    private static void Count(bool isNew, bool changed, ImportFileReport result, Action add)
    {
        if (isNew)
        {
            add();
            result.Added++;
        }
        else if (changed)
        {
            result.Updated++;
        }
        else
        {
            result.Unchanged++;
        }
    }

    private static bool CheckKey(string? key, string what, CsvRow row, Dictionary<string, int> seen, ImportFileReport result)
    {
        if (key is null)
        {
            result.Reject(row.Line, $"{what} missing");
            return false;
        }
        if (seen.TryGetValue(key, out var first))
        {
            result.Reject(row.Line, $"same {what} as line {first}");
            return false;
        }
        seen[key] = row.Line;
        return true;
    }

    private static bool Require(Columns columns, ImportFileReport result, params string[] names)
    {
        var missing = names
            .Where(n => !columns.Fields.ContainsKey(n) && !columns.Specials.ContainsKey(n))
            .Select(n => Snake(n))
            .ToList();
        if (missing.Count > 0)
        {
            result.Reject(1, $"the header has no {string.Join(", ", missing)} column");
            return false;
        }
        return true;
    }

    private sealed record Columns(Dictionary<string, int> Fields, Dictionary<string, int> Specials, IEntityType EntityType);

    private Columns MapColumns<T>(CsvTable table, string[] fields, string[] specials, ImportFileReport result)
    {
        var byKey = fields.ToDictionary(Normalise, f => f);
        var mapped = new Dictionary<string, int>();
        var special = new Dictionary<string, int>();
        for (var i = 0; i < table.Header.Count; i++)
        {
            var key = Normalise(table.Header[i]);
            if (byKey.TryGetValue(key, out var field) && !mapped.ContainsKey(field))
            {
                mapped[field] = i;
            }
            else if (specials.Contains(key) && !special.ContainsKey(key))
            {
                special[key] = i;
            }
            else if (table.Header[i].Length > 0)
            {
                result.IgnoredColumns.Add(table.Header[i]);
            }
        }
        return new Columns(mapped, special, context.Model.FindEntityType(typeof(T))!);
    }

    /// <summary>
    /// The changes a row asks for, converted and checked, without touching the entity. The key columns
    /// of a matched row (<paramref name="keys"/>) are left alone: they matched ignoring case, and the
    /// stored spelling stays.
    /// </summary>
    private static List<(PropertyInfo Property, object? Value)> Read(
        object entity, Columns columns, CsvRow row, out List<string> errors, string[] keys)
    {
        errors = [];
        var changes = new List<(PropertyInfo, object?)>();
        foreach (var (name, index) in columns.Fields)
        {
            var raw = row[index];
            if (raw.Length == 0 || keys.Contains(name))
            {
                continue; // an empty cell keeps what is there
            }

            var property = entity.GetType().GetProperty(name)!;
            var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            var column = Snake(name);
            object? value;
            if (type == typeof(string))
            {
                var max = columns.EntityType.FindProperty(name)?.GetMaxLength();
                if (max is not null && raw.Length > max)
                {
                    errors.Add($"{column} is longer than {max} characters");
                    continue;
                }
                value = raw;
            }
            else if (type == typeof(decimal))
            {
                if (!TryDecimal(raw, out var number))
                {
                    errors.Add($"{column}: '{raw}' is not a number");
                    continue;
                }
                value = number;
            }
            else if (type == typeof(int))
            {
                if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var whole))
                {
                    errors.Add($"{column}: '{raw}' is not a whole number");
                    continue;
                }
                value = whole;
            }
            else if (type == typeof(bool))
            {
                if (!TryBool(raw, out var flag))
                {
                    errors.Add($"{column}: '{raw}' is not yes or no");
                    continue;
                }
                value = flag;
            }
            else
            {
                throw new InvalidOperationException($"No conversion for {type.Name} ({name}).");
            }
            changes.Add((property, value));
        }
        return changes;
    }

    private static bool Apply(object entity, List<(PropertyInfo Property, object? Value)> changes)
    {
        var changed = false;
        foreach (var (property, value) in changes)
        {
            if (!Equals(property.GetValue(entity), value))
            {
                property.SetValue(entity, value);
                changed = true;
            }
        }
        return changed;
    }

    private static bool TryBool(string raw, out bool value)
    {
        switch (raw.Trim().ToLowerInvariant())
        {
            case "true" or "yes" or "y" or "si" or "sì" or "1" or "x":
                value = true;
                return true;
            case "false" or "no" or "n" or "0":
                value = false;
                return true;
            default:
                value = false;
                return false;
        }
    }

    private static string Snake(string name) =>
        string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
}

/// <summary>What an import did, or would do, file by file.</summary>
public sealed class ImportReport
{
    /// <summary>One entry per file, in the order given.</summary>
    public List<ImportFileReport> Files { get; } = [];

    /// <summary>Whether the rows were written (an applied run with no rejection).</summary>
    public bool Applied { get; set; }

    /// <summary>Whether any file rejected a row; such a run writes nothing.</summary>
    public bool HasRejections => Files.Any(f => f.Rejected.Count > 0);

    /// <summary>The report as text, for the console.</summary>
    public void Write(TextWriter output, bool apply)
    {
        foreach (var file in Files)
        {
            output.WriteLine($"{file.Name} ({file.Kind}): {file.Added} to add, {file.Updated} to update, {file.Unchanged} unchanged, {file.Rejected.Count} rejected");
            foreach (var column in file.IgnoredColumns)
            {
                output.WriteLine($"  ignored column: {column}");
            }
            foreach (var note in file.Notes)
            {
                output.WriteLine($"  note: {note}");
            }
            foreach (var problem in file.Rejected)
            {
                output.WriteLine(problem.Line > 0 ? $"  line {problem.Line}: {problem.Reason}" : $"  {problem.Reason}");
            }
        }

        output.WriteLine(Applied
            ? "Imported."
            : HasRejections
                ? "Nothing written: fix the rejected rows and run again."
                : apply ? "Nothing to write." : "Dry run: nothing written. Run again with --apply to write.");
    }
}

/// <summary>One file's counts and problems.</summary>
public sealed class ImportFileReport(string name, ImportKind kind)
{
    /// <summary>The file's name as given.</summary>
    public string Name { get; } = name;

    /// <summary>What the file holds.</summary>
    public ImportKind Kind { get; } = kind;

    /// <summary>Rows with a new key.</summary>
    public int Added { get; set; }

    /// <summary>Rows matching an existing record whose values differ.</summary>
    public int Updated { get; set; }

    /// <summary>Rows matching an existing record that already holds their values.</summary>
    public int Unchanged { get; set; }

    /// <summary>Rows refused, with the reason; line 0 is about the whole file.</summary>
    public List<ImportProblem> Rejected { get; } = [];

    /// <summary>Header cells that name no known column.</summary>
    public List<string> IgnoredColumns { get; } = [];

    /// <summary>Side effects worth knowing, such as a client source the import creates.</summary>
    public List<string> Notes { get; } = [];

    /// <summary>Records a refused row.</summary>
    public void Reject(int line, string reason) => Rejected.Add(new ImportProblem(line, reason));
}

/// <summary>A refused row: its line in the file and why.</summary>
public sealed record ImportProblem(int Line, string Reason);
