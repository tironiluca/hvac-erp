namespace HvacErp.Application.Services;

/// <summary>How a refrigerant's designation is read.</summary>
public static class Refrigerants
{
    /// <summary>
    /// The designation without spaces, dashes and dots, its first letter in capitals: <c>r-410a</c> and
    /// <c>R 410A</c> are both <c>R410A</c> to a comparison that ignores case.
    /// </summary>
    public static string Normalize(string gas)
    {
        var letters = string.Concat(gas.Where(c => !char.IsWhiteSpace(c) && c is not ('-' or '.')));
        return letters.Length == 0 ? letters : char.ToUpperInvariant(letters[0]) + letters[1..];
    }
}
