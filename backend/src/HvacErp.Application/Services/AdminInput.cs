using System.Net.Mail;
using HvacErp.Application.Common;

namespace HvacErp.Application.Services;

/// <summary>
/// Checks shared by the Admin's list editors (<see cref="ReferenceListService"/>,
/// <see cref="CatalogueService"/>) and time blocks: text trimmed and bounded, e-mail addresses, amounts and
/// percentages in range, and the refusal to delete an entry a record still names.
/// </summary>
internal static class AdminInput
{
    /// <summary>Trimmed text that must be there and fit <paramref name="maxLength"/>.</summary>
    public static string Required(string? value, int maxLength, string message)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new BusinessRuleException(message);
        }
        return trimmed.Length > maxLength
            ? throw new BusinessRuleException($"'{trimmed[..20]}…' is longer than {maxLength} characters.")
            : trimmed;
    }

    /// <summary>Trimmed text, null when blank, that must fit <paramref name="maxLength"/>.</summary>
    public static string? Optional(string? value, int maxLength, string what)
    {
        var trimmed = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        return trimmed is { Length: var length } && length > maxLength
            ? throw new BusinessRuleException($"The {what} is longer than {maxLength} characters.")
            : trimmed;
    }

    /// <summary>An optional e-mail address, which must be a plain valid one when given.</summary>
    public static string? Email(string? value)
    {
        var email = Optional(value, 150, "e-mail address");
        if (email is not null && (!MailAddress.TryCreate(email, out var parsed) || parsed.Address != email))
        {
            throw new BusinessRuleException($"'{email}' is not a valid e-mail address.");
        }
        return email;
    }

    /// <summary>An amount of money or a count that cannot be negative.</summary>
    public static decimal NotNegative(decimal value, string what) =>
        value < 0 ? throw new BusinessRuleException($"The {what} cannot be negative.") : value;

    /// <summary>A percentage from 0 to 100.</summary>
    public static decimal Percentage(decimal value, string what) =>
        value is < 0 or > 100 ? throw new BusinessRuleException($"The {what} is a percentage from 0 to 100.") : value;

    /// <summary>
    /// A figure the database holds as it was sent: at most two decimals (it would round the rest, and a
    /// rate of 1.225 would price as 1.23) and below ten billion.
    /// </summary>
    public static decimal Figure(decimal value, string what) =>
        value != Math.Round(value, 2) ? throw new BusinessRuleException($"The {what} takes at most two decimals.")
        : Math.Abs(value) >= 10_000_000_000m ? throw new BusinessRuleException($"The {what} is too large.")
        : value;

    /// <summary>A figure that must be there and be above zero.</summary>
    public static decimal Positive(decimal? value, string what) =>
        value is { } given and > 0
            ? Figure(given, what)
            : throw new BusinessRuleException($"The {what} must be above zero.");

    /// <summary>Refuses to delete an entry <paramref name="uses"/> records name: it is retired instead.</summary>
    public static void EnsureUnused(string name, int uses, string instead = "Mark it inactive instead: it stays on those records and is no longer offered.")
    {
        if (uses > 0)
        {
            throw new ConflictException($"'{name}' is named on {uses} record(s), so it cannot be deleted. {instead}");
        }
    }
}
