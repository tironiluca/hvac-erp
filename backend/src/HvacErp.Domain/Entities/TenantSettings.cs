namespace HvacErp.Domain.Entities;

/// <summary>
/// A company's own look once its members have signed in: seed colours, title, logos and favicon.
/// One row per tenant at most; without it the company uses the deployment's
/// <see cref="PortalBranding"/>. The login page is anonymous and always shows the deployment's look.
/// The row is taken as a whole: an asset left empty here means none, not the deployment's.
/// </summary>
public class TenantBranding : ITenantOwned
{
    public int Id { get; set; }
    public int TenantId { get; set; }

    /// <summary>Primary brand seed, <c>#RRGGBB</c>.</summary>
    public string PrimarySeed { get; set; } = "#2B6CB0";

    /// <summary>Tertiary / accent seed, <c>#RRGGBB</c>.</summary>
    public string TertiarySeed { get; set; } = "#DD6B20";

    /// <summary>Neutral surface / text seed, <c>#RRGGBB</c>.</summary>
    public string NeutralSeed { get; set; } = "#5F6368";

    /// <summary>Shown in the toolbar, the sidenav header, the browser tab and the documents' header.</summary>
    public string PortalTitle { get; set; } = PortalBranding.DefaultPortalTitle;

    /// <summary>Public URL of the company logo. Null → the title is shown as text.</summary>
    public string? LogoUrl { get; set; }

    /// <summary>Optional dark-theme logo; falls back to <see cref="LogoUrl"/>.</summary>
    public string? LogoDarkUrl { get; set; }

    /// <summary>Public URL of the favicon. Null → the app's own icon.</summary>
    public string? FaviconUrl { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>E-mail of the Admin who last saved, when known.</summary>
    public string? UpdatedBy { get; set; }
}

/// <summary>
/// How a company reaches its main ERP. One row per tenant at most; without it, or while it is
/// switched off, the company's confirmed quotes are not sent anywhere. Read only by the API: the
/// table has no Data API policy, and the API key is stored encrypted.
/// </summary>
public class TenantErpConnection : ITenantOwned
{
    /// <summary>Column sizes, shared by the mapping and the edit rules.</summary>
    public const int BaseUrlMaxLength = 500, ApiKeyHeaderMaxLength = 100, ApiKeyMaxLength = 500;

    public int Id { get; set; }
    public int TenantId { get; set; }

    /// <summary>The connector that speaks to the ERP (<c>Http</c>).</summary>
    public string Provider { get; set; } = "Http";

    /// <summary>False pauses the integration: nothing is queued or sent, and what is queued waits.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Base URL of the ERP's order API, e.g. <c>https://erp.example.com/api</c>.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>Header carrying the API key.</summary>
    public string ApiKeyHeader { get; set; } = "X-Api-Key";

    /// <summary>The API key, encrypted by the server's secret protector; null when the ERP needs none.</summary>
    public string? ApiKeyProtected { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>E-mail of the Admin who last saved, when known.</summary>
    public string? UpdatedBy { get; set; }
}

/// <summary>
/// How long a company's crews take to install what a quote has, from which the length of an installation is
/// estimated; what an extra adds is on its <see cref="ExtraType"/>. One row per tenant at most; without it there
/// is no estimate.
/// </summary>
public class InstallationTimes : ITenantOwned
{
    /// <summary>The most hours one figure may be: a unit that takes longer than two weeks is a typing mistake.</summary>
    public const decimal MaxHours = 100;

    public int Id { get; set; }
    public int TenantId { get; set; }

    /// <summary>A crew's hours for one outdoor unit.</summary>
    public decimal OutdoorUnitHours { get; set; }

    /// <summary>A crew's hours for one indoor unit, its pipes included.</summary>
    public decimal IndoorUnitHours { get; set; }

    /// <summary>The same where the pipes are already in the wall (<see cref="Quote.Predisposed"/>); null: no less.</summary>
    public decimal? PreparedIndoorUnitHours { get; set; }

    /// <summary>A crew's hours for one air outlet of a ducted unit.</summary>
    public decimal AirOutletHours { get; set; }

    /// <summary>The hours a crew works in a day: half of them make a half-day of the calendar.</summary>
    public decimal HoursPerDay { get; set; } = 8;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>E-mail of the Admin who last saved, when known.</summary>
    public string? UpdatedBy { get; set; }
}

/// <summary>
/// From when on something is behind, for the company's <em>Needs attention</em>. One row per tenant at most; without it
/// the figures below hold.
/// </summary>
public class AttentionLimits : ITenantOwned
{
    /// <summary>The most days a limit may be: two years.</summary>
    public const int MaxDays = 730;

    /// <summary>The most hours a limit may be: 30 days.</summary>
    public const int MaxHours = 720;

    public int Id { get; set; }
    public int TenantId { get; set; }

    /// <summary>Days without news after which an open quote is idle.</summary>
    public int IdleQuoteDays { get; set; } = 30;

    /// <summary>The age in days past which an open quote is history, not work: more than <see cref="IdleQuoteDays"/>.</summary>
    public int QuoteDays { get; set; } = 180;

    /// <summary>How many days back an appointment nobody closed still counts.</summary>
    public int AppointmentDays { get; set; } = 60;

    /// <summary>Hours after which an order still waiting for the ERP is stalled.</summary>
    public int StalledExportHours { get; set; } = 24;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>E-mail of the Admin who last saved, when known.</summary>
    public string? UpdatedBy { get; set; }
}
