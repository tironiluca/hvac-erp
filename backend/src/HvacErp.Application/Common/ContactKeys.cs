namespace HvacErp.Application.Common;

/// <summary>
/// Tax codes, numbers and addresses as they are compared, whatever spaces, dots or prefixes they were typed with.
/// Null when there is too little to compare.
/// </summary>
public static class ContactKeys
{
    /// <summary>How many of its last digits tell a phone number apart, with or without a country prefix.</summary>
    private const int PhoneDigits = 9;

    /// <summary>A tax code or VAT number: letters and digits, without the country in front of a VAT number (<c>IT 0123…</c>).</summary>
    public static string? TaxCode(string? value)
    {
        var code = string.Concat((value ?? "").Where(char.IsAsciiLetterOrDigit)).ToUpperInvariant();
        if (code.Length >= 10 && char.IsAsciiLetter(code[0]) && char.IsAsciiLetter(code[1]) && code.Skip(2).All(char.IsAsciiDigit))
        {
            code = code[2..];
        }
        return code.Length >= 5 && !Filler(code) ? code : null;
    }

    /// <summary>A phone number: its last nine digits, or all of a shorter one.</summary>
    public static string? Phone(string? value)
    {
        var digits = string.Concat((value ?? "").Where(char.IsAsciiDigit));
        if (digits.Length < 6 || Filler(digits)) return null;
        return digits.Length <= PhoneDigits ? digits : digits[^PhoneDigits..];
    }

    /// <summary>An e-mail address, in lower case.</summary>
    public static string? Email(string? value)
    {
        var email = (value ?? "").Trim().ToLowerInvariant();
        return email.Contains('@') ? email : null;
    }

    /// <summary>Typed only to fill the field: <c>0000000</c>.</summary>
    private static bool Filler(string value) => value.All(c => c == value[0]);
}
