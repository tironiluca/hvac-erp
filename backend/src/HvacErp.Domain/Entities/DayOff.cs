namespace HvacErp.Domain.Entities;

/// <summary>
/// Days on which nobody should be booked: a public holiday or closure of the whole company, or one installer's
/// leave. Planning on them is a warning, like a double booking.
/// </summary>
public class DayOff : ITenantOwned
{
    /// <summary>The longest <see cref="Name"/>.</summary>
    public const int NameMaxLength = 100;

    /// <summary>The longest one entry may be, in days.</summary>
    public const int MaxDays = 366;

    public int TenantId { get; set; }

    public int Id { get; set; }

    /// <summary>Whose leave it is; null when the whole company is closed.</summary>
    public int? InstallerId { get; set; }
    public Installer? Installer { get; set; }

    /// <summary>The holiday, or why the company is closed. Null for leave: why someone is away is theirs to know.</summary>
    public string? Name { get; set; }

    /// <summary>The first and the last day off, both stored as midnight UTC.</summary>
    public DateTime FirstDay { get; set; }
    public DateTime LastDay { get; set; }

    /// <summary>The morning or afternoon (<see cref="Enums.DaySlotCodes"/>) when only half of a single day is off; null for whole days.</summary>
    public string? Slot { get; set; }

    /// <summary>A holiday on the same date each year, from <see cref="FirstDay"/> on.</summary>
    public bool EveryYear { get; set; }

    public DateTime UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}
