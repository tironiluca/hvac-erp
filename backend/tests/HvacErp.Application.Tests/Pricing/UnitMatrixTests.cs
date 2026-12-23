using HvacErp.Application.Pricing;

namespace HvacErp.Application.Tests.Pricing;

/// <summary>Which units an outdoor one takes. <c>unit-matrix.spec.ts</c> in the SPA has the same cases.</summary>
public class UnitMatrixTests
{
    private const int Unlisted = 9;
    private static readonly Dictionary<int, string?> Sizes = new() { [1] = "20", [2] = "25", [3] = "35" };

    private static string? Check(string[] combinations, int? max, int outdoor, params (int Product, int Quantity)[] indoor) =>
        new UnitMatrix(max, Sizes, combinations).Refusal("Acme Out", outdoor, [.. indoor.Select(u => (u.Product, $"In {u.Product}", u.Quantity))]);

    [Fact]
    public void Only_the_units_it_lists_and_no_more_than_it_has_room_for()
    {
        Assert.Null(Check([], 2, 1));
        Assert.Null(Check([], 2, 1, (1, 1), (3, 1)));
        Assert.Equal("Acme Out does not take these indoor units: In 9.", Check([], 2, 1, (1, 1), (Unlisted, 1), (Unlisted, 1)));
        Assert.Equal("Acme Out takes at most 2 indoor unit(s) each, not 3 on 1.", Check([], 2, 1, (1, 2), (3, 1)));
        Assert.Null(Check([], 2, 2, (1, 2), (3, 1)));
        Assert.Null(Check([], null, 1, (1, 30)));
    }

    [Theory]
    [InlineData("20+35", 1, true)] // in any order
    [InlineData("35+20", 1, true)]
    [InlineData("25+25", 1, false)]
    [InlineData("20", 1, false)] // alone only when it says so
    [InlineData("20+25+35", 1, false)]
    [InlineData("20+35+25+35", 2, true)] // one pair on each
    [InlineData("35+35+20+20", 2, true)]
    [InlineData("25+25+20+35", 2, false)]
    [InlineData("20+35", 2, false)] // nothing left for the other
    [InlineData("20+20+20+35+35+35", 3, true)]
    public void The_sizes_must_be_a_combination_for_each_outdoor_unit(string sizes, int outdoor, bool allowed)
    {
        var units = UnitMatrix.Split(sizes).Select(s => (Sizes.First(x => x.Value == s).Key, 1)).ToArray();
        var refusal = Check(["20+35", "25+35"], 3, outdoor, units);
        Assert.Equal(allowed, refusal is null);
    }

    [Fact]
    public void A_quantity_counts_as_so_many_units_however_large()
    {
        Assert.Null(Check(["25+25"], null, 1, (2, 2)));
        Assert.Equal("Acme Out does not take indoor units of these sizes together: 25+35.", Check(["25+25"], null, 1, (3, 1), (2, 1)));
        Assert.Equal("Acme Out does not take 2000000000 indoor units together.", Check(["25+25"], null, 1, (2, 2_000_000_000)));
        Assert.Null(Check(["25+25"], null, UnitMatrix.MaxShared + 1, (3, 1))); // too many to look for a way to share them
    }

    [Fact]
    public void Sizes_are_ordered_by_number()
    {
        Assert.Equal("2.5+7+9+12", UnitMatrix.Join(["12", "2.5", "9", "7"]));
        Assert.Equal("9+12+S", UnitMatrix.Join(["S", "12", "9"]));
    }
}
