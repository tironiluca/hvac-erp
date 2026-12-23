using System.Globalization;
using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Pricing;

/// <summary>
/// What an outdoor unit takes (<see cref="OutdoorUnitMatrix"/>), ready to check a quote's units against. The SPA's
/// <c>unit-matrix.ts</c> says the same while a quote is being written.
/// </summary>
/// <param name="MaxIndoorUnits">How many indoor units each outdoor one takes.</param>
/// <param name="Sizes">The size of each indoor unit it takes, by product.</param>
/// <param name="Combinations">The sizes it takes together, as <see cref="Join"/> writes them; empty when any are.</param>
public sealed record UnitMatrix(int? MaxIndoorUnits, IReadOnlyDictionary<int, string?> Sizes, IReadOnlyCollection<string> Combinations)
{
    /// <summary>
    /// Several outdoor units on one line share its indoor units in some way. It is looked for up to this many of them;
    /// beyond, only the units and their number are checked.
    /// </summary>
    public const int MaxShared = 4;

    /// <summary>Why the matrix does not allow <paramref name="indoor"/> on <paramref name="outdoor"/>; null when it does.</summary>
    public string? Refusal(string outdoor, int outdoorQuantity, IReadOnlyCollection<(int ProductId, string Name, int Quantity)> indoor)
    {
        if (indoor.Count == 0)
        {
            return null;
        }

        var unknown = indoor.Where(u => !Sizes.ContainsKey(u.ProductId)).Select(u => u.Name).Distinct().ToList();
        if (unknown.Count > 0)
        {
            return $"{outdoor} does not take these indoor units: {string.Join(", ", unknown)}.";
        }

        var count = indoor.Sum(u => (long)u.Quantity);
        if (MaxIndoorUnits is { } max && count > (long)max * outdoorQuantity)
        {
            return $"{outdoor} takes at most {max} indoor unit(s) each, not {count} on {outdoorQuantity}.";
        }

        if (Combinations.Count == 0 || outdoorQuantity > MaxShared)
        {
            return null;
        }

        // Checked first, so that a mistyped quantity does not become a list of a million sizes.
        var combinations = Combinations.Select(Split).ToList();
        if (count > combinations.Max(c => c.Count) * outdoorQuantity)
        {
            return $"{outdoor} does not take {count} indoor units together.";
        }

        var sizes = indoor.SelectMany(u => Enumerable.Repeat(Sizes[u.ProductId] ?? "?", u.Quantity)).Order(BySize).ToList();
        return CanShare(sizes, outdoorQuantity, combinations, [])
            ? null
            : $"{outdoor} does not take indoor units of these sizes together: {Join(sizes)}.";
    }

    /// <summary>The sizes joined by <c>+</c>, smallest first.</summary>
    public static string Join(IEnumerable<string> sizes) => string.Join('+', sizes.Order(BySize));

    /// <summary>The sizes of a combination.</summary>
    public static List<string> Split(string sizes) => [.. sizes.Split('+', StringSplitOptions.TrimEntries)];

    /// <summary>Whether <paramref name="sizes"/> (in order) split into <paramref name="outdoorUnits"/> of the combinations.</summary>
    private static bool CanShare(List<string> sizes, int outdoorUnits, List<List<string>> combinations, HashSet<string> refused)
    {
        if (outdoorUnits == 0 || sizes.Count == 0)
        {
            return outdoorUnits == 0 && sizes.Count == 0;
        }

        // The largest unit is on one of them; which, does not matter.
        var largest = sizes[^1];
        return refused.Add($"{outdoorUnits}:{string.Join('+', sizes)}")
            && combinations.Any(c => c.Contains(largest) && Without(sizes, c) is { } left && CanShare(left, outdoorUnits - 1, combinations, refused));
    }

    /// <summary><paramref name="sizes"/> without those of <paramref name="taken"/>; null when one is not there.</summary>
    private static List<string>? Without(List<string> sizes, List<string> taken)
    {
        var left = sizes.ToList();
        return taken.TrueForAll(left.Remove) ? left : null;
    }

    /// <summary>Sizes by number (7 before 12), then any that is not one, by name.</summary>
    private static readonly Comparer<string> BySize = Comparer<string>.Create((a, b) =>
        (Number(a) ?? decimal.MaxValue).CompareTo(Number(b) ?? decimal.MaxValue) is var order and not 0
            ? order
            : string.CompareOrdinal(a, b));

    private static decimal? Number(string size) =>
        decimal.TryParse(size, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) ? number : null;
}

/// <summary>Reading the matrices of outdoor units and checking quotes against them.</summary>
public static class UnitMatrices
{
    /// <summary>The matrix of an outdoor unit; null when it has none.</summary>
    public static async Task<UnitMatrix?> UnitMatrixAsync(this IAppDbContext context, int outdoorProductId, CancellationToken cancellationToken)
    {
        var matrix = await context.OutdoorUnitMatrices.Where(m => m.ProductId == outdoorProductId)
            .Select(m => new { m.Id, m.MaxIndoorUnits })
            .FirstOrDefaultAsync(cancellationToken);
        return matrix is null
            ? null
            : new UnitMatrix(
                matrix.MaxIndoorUnits,
                await context.MatrixIndoorUnits.Where(u => u.MatrixId == matrix.Id).ToDictionaryAsync(u => u.ProductId, u => u.Size, cancellationToken),
                await context.MatrixCombinations.Where(c => c.MatrixId == matrix.Id).Select(c => c.Sizes).ToListAsync(cancellationToken));
    }

    /// <summary>Why the matrix does not allow the units of a quote; null when it does.</summary>
    public static string? Refusal(this UnitMatrix matrix, QuoteProduct outdoor, IEnumerable<QuoteProduct> lines, IReadOnlyDictionary<int, Product> products) =>
        matrix.Refusal(
            Name(products[outdoor.ProductId]),
            Math.Max(outdoor.Quantity, 1),
            [.. lines.Where(l => l.Role == ProductRole.InternalUnit && l.Quantity > 0 && products.ContainsKey(l.ProductId))
                .Select(l => (l.ProductId, Name(products[l.ProductId]), l.Quantity))]);

    private static string Name(Product product) => $"{product.Brand} {product.Model}";
}
