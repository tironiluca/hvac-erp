using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Application.Pricing;
using HvacErp.Domain.Entities;

namespace HvacErp.Application.Services;

/// <summary>Default <see cref="IUnitMatrixService"/> over EF Core (the tenant filter keeps other companies out).</summary>
public partial class UnitMatrixService(IAppDbContext context, ICurrentUser currentUser) : IUnitMatrixService
{
    /// <summary>The most indoor units one outdoor unit is said to take.</summary>
    private const int MostUnits = 20;

    /// <inheritdoc />
    public async Task<List<UnitMatrixListItemDto>> ListAsync(CancellationToken cancellationToken = default) =>
        await context.OutdoorUnitMatrices
            .OrderBy(m => m.Product.Brand).ThenBy(m => m.Product.Model).ThenBy(m => m.Id)
            .Select(m => new UnitMatrixListItemDto(
                m.ProductId, m.Product.Brand, m.Product.Model, m.Product.Active, m.MaxIndoorUnits, m.IndoorUnits.Count, m.Combinations.Count,
                m.Source, m.UpdatedAt, m.UpdatedBy))
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<UnitMatrixDto> GetAsync(int outdoorProductId, CancellationToken cancellationToken = default)
    {
        await FindProductAsync(outdoorProductId, cancellationToken);
        var matrix = await context.OutdoorUnitMatrices.AsNoTracking().FirstOrDefaultAsync(m => m.ProductId == outdoorProductId, cancellationToken);
        if (matrix is null)
        {
            return new UnitMatrixDto(null, null, [], []);
        }

        var units = await context.MatrixIndoorUnits.Where(u => u.MatrixId == matrix.Id)
            .OrderBy(u => u.Product.Brand).ThenBy(u => u.Product.Model).ThenBy(u => u.Id)
            .Select(u => new MatrixIndoorUnitDto(u.ProductId, u.Product.Brand, u.Product.Model, u.Product.Active, u.Size))
            .ToListAsync(cancellationToken);
        var combinations = await context.MatrixCombinations.Where(c => c.MatrixId == matrix.Id)
            .OrderBy(c => c.Id)
            .Select(c => new MatrixCombinationDto(c.Sizes, c.CoolingKw, c.HeatingKw))
            .ToListAsync(cancellationToken);
        return new UnitMatrixDto(matrix.MaxIndoorUnits, matrix.Source, units, combinations);
    }

    /// <inheritdoc />
    public async Task<UnitMatrixDto> UpdateAsync(int outdoorProductId, UpdateUnitMatrixRequest request, CancellationToken cancellationToken = default)
    {
        var outdoor = await FindProductAsync(outdoorProductId, cancellationToken);
        if (outdoor.Category != ProductCategories.Outdoor)
        {
            throw new BusinessRuleException($"{outdoor.Brand} {outdoor.Model} is not an outdoor unit.");
        }

        await SetAsync(outdoorProductId, await CheckAsync(request, cancellationToken), cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
        return await GetAsync(outdoorProductId, cancellationToken);
    }

    /// <summary>A matrix as it will be stored.</summary>
    private sealed record Checked(int? Most, string? Source, Dictionary<int, string?> Units, Dictionary<string, MatrixCombinationDto> Combinations);

    private async Task<Checked> CheckAsync(UpdateUnitMatrixRequest request, CancellationToken cancellationToken)
    {
        if (request.MaxIndoorUnits is < 1 or > MostUnits)
        {
            throw new BusinessRuleException($"An outdoor unit takes from 1 to {MostUnits} indoor units.");
        }

        var combinations = Combinations(request);
        var units = await UnitsAsync(request, combinations.Count > 0, cancellationToken);
        return new Checked(request.MaxIndoorUnits, AdminInput.Optional(request.Source, 300, "source"), units, combinations);
    }

    /// <summary>Puts <paramref name="given"/> on the outdoor unit's matrix, without saving.</summary>
    private async Task SetAsync(int outdoorProductId, Checked given, CancellationToken cancellationToken)
    {
        var (most, source, units, combinations) = given;
        var matrix = await context.OutdoorUnitMatrices
            .Include(m => m.IndoorUnits)
            .FirstOrDefaultAsync(m => m.ProductId == outdoorProductId, cancellationToken);
        if (matrix is null)
        {
            context.OutdoorUnitMatrices.Add(matrix = new OutdoorUnitMatrix { ProductId = outdoorProductId });
        }
        else
        {
            await context.MatrixCombinations.Where(c => c.MatrixId == matrix.Id).LoadAsync(cancellationToken);
        }

        matrix.MaxIndoorUnits = most;
        matrix.Source = source;
        matrix.UpdatedAt = DateTime.UtcNow;
        matrix.UpdatedBy = currentUser.Name;

        // Only what differs is written, so the audit log names the units that came and went.
        foreach (var gone in matrix.IndoorUnits.Where(u => !units.ContainsKey(u.ProductId)).ToList())
        {
            matrix.IndoorUnits.Remove(gone);
        }
        foreach (var (productId, size) in units)
        {
            if (matrix.IndoorUnits.FirstOrDefault(u => u.ProductId == productId) is { } unit)
            {
                unit.Size = size;
            }
            else
            {
                matrix.IndoorUnits.Add(new MatrixIndoorUnit { ProductId = productId, Size = size });
            }
        }

        foreach (var gone in matrix.Combinations.Where(c => !combinations.ContainsKey(c.Sizes)).ToList())
        {
            matrix.Combinations.Remove(gone);
        }
        var kept = matrix.Combinations.ToDictionary(c => c.Sizes);
        foreach (var (sizes, combined) in combinations)
        {
            if (!kept.TryGetValue(sizes, out var combination))
            {
                matrix.Combinations.Add(combination = new MatrixCombination { Sizes = sizes });
            }
            combination.CoolingKw = combined.CoolingKw;
            combination.HeatingKw = combined.HeatingKw;
        }
    }

    /// <inheritdoc />
    public async Task DeleteAsync(int outdoorProductId, CancellationToken cancellationToken = default)
    {
        await FindProductAsync(outdoorProductId, cancellationToken);
        if (await context.OutdoorUnitMatrices.Include(m => m.IndoorUnits).FirstOrDefaultAsync(m => m.ProductId == outdoorProductId, cancellationToken) is { } matrix)
        {
            context.OutdoorUnitMatrices.Remove(matrix);
            await context.SaveChangesAsync(cancellationToken);
        }
    }

    /// <summary>The indoor units given, each once, by product with its size.</summary>
    private async Task<Dictionary<int, string?>> UnitsAsync(UpdateUnitMatrixRequest request, bool sized, CancellationToken cancellationToken)
    {
        if (request.IndoorUnits is not { Count: > 0 and <= OutdoorUnitMatrix.MaxListed } given)
        {
            throw new BusinessRuleException($"List from 1 to {OutdoorUnitMatrix.MaxListed} indoor units. To allow any again, delete the matrix.");
        }

        var ids = given.Select(u => u.ProductId).Distinct().ToList();
        var products = await context.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, cancellationToken);
        var units = new Dictionary<int, string?>();
        foreach (var (productId, givenSize) in given)
        {
            var product = products.GetValueOrDefault(productId) ?? throw new NotFoundException(nameof(Product), productId);
            var name = $"{product.Brand} {product.Model}";
            if (product.Category != ProductCategories.Indoor)
            {
                throw new BusinessRuleException($"{name} is not an indoor unit.");
            }

            var size = string.IsNullOrWhiteSpace(givenSize) ? null : Size(givenSize);
            if (sized && size is null)
            {
                throw new BusinessRuleException($"Give the size of {name}, as the combinations write it.");
            }
            if (!units.TryAdd(productId, size))
            {
                throw new BusinessRuleException($"{name} is listed twice.");
            }
        }
        return units;
    }

    /// <summary>The combinations given, each once, by their sizes written one way.</summary>
    private static Dictionary<string, MatrixCombinationDto> Combinations(UpdateUnitMatrixRequest request)
    {
        var given = request.Combinations ?? [];
        if (given.Count > OutdoorUnitMatrix.MaxCombinations)
        {
            throw new BusinessRuleException($"A matrix has at most {OutdoorUnitMatrix.MaxCombinations} combinations.");
        }

        var combinations = new Dictionary<string, MatrixCombinationDto>();
        foreach (var combination in given)
        {
            var parts = UnitMatrix.Split(combination.Sizes ?? string.Empty).ConvertAll(Size);
            var most = request.MaxIndoorUnits ?? MostUnits;
            var sizes = UnitMatrix.Join(parts);
            if (parts.Count > most)
            {
                throw new BusinessRuleException($"{sizes} is more than {most} indoor unit(s).");
            }
            if (!combinations.TryAdd(sizes, combination with { CoolingKw = Capacity(combination.CoolingKw), HeatingKw = Capacity(combination.HeatingKw) }))
            {
                throw new BusinessRuleException($"The combination {sizes} is listed twice.");
            }
        }
        return combinations;
    }

    private static decimal? Capacity(decimal? kilowatts) =>
        kilowatts is { } given ? AdminInput.Figure(AdminInput.NotNegative(given, "capacity"), "capacity") : null;

    /// <summary>A size as the data books write it: letters, digits and a point, in capitals.</summary>
    private static string Size(string value) =>
        value.Trim().ToUpperInvariant() is var size && SizePattern().IsMatch(size)
            ? size
            : throw new BusinessRuleException($"'{value.Trim()[..Math.Min(value.Trim().Length, 20)]}' is not a size: up to 10 letters, digits and points, such as 25.");

    [GeneratedRegex(@"^[A-Z0-9.]{1,10}\z")]
    private static partial Regex SizePattern();

    private async Task<Product> FindProductAsync(int id, CancellationToken cancellationToken) =>
        await context.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
        ?? throw new NotFoundException(nameof(Product), id);
}
