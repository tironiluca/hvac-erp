namespace HvacErp.Infrastructure.Erp;

/// <summary>
/// How the server runs the ERP integration (<c>Erp</c> section; <c>Erp__…</c> environment variables in
/// deployment). Where each company's ERP is, and its key, is the company's own connection, set by its
/// Admin and stored in the database.
/// </summary>
public sealed class ErpOptions
{
    /// <summary>Configuration section name.</summary>
    public const string Section = "Erp";

    /// <summary>Accepts <c>http://</c> ERP addresses. Development only: keys and orders would travel in clear.</summary>
    public bool AllowInsecureHttp { get; set; }

    /// <summary>
    /// Lets the server call ERP addresses on loopback and private networks. Development only (the mock
    /// ERP on localhost): in deployment it would let a company point the server at its own network.
    /// </summary>
    public bool AllowPrivateNetworks { get; set; }

    /// <summary>Request timeout in seconds.</summary>
    public int TimeoutSeconds { get; set; } = 20;

    /// <summary>How often the background job looks for due exports, in seconds.</summary>
    public int PollSeconds { get; set; } = 30;

    /// <summary><see cref="PollSeconds"/> as a wait, never below 5 seconds.</summary>
    internal TimeSpan PollInterval => TimeSpan.FromSeconds(Math.Max(5, PollSeconds));

    /// <summary>
    /// How often the status of each order the ERP accepted is read back (state, invoice number), in
    /// minutes; 0 turns the status poll off (an ERP that cannot be asked).
    /// </summary>
    public int StatusPollMinutes { get; set; } = 15;

    /// <summary>
    /// For how many days after it was sent an order's status is still read back, unless it is
    /// invoiced or cancelled before.
    /// </summary>
    public int StatusPollDays { get; set; } = 180;
}

/// <summary>The mock ERP hosted by the API for development and demos (<c>MockErp</c> section).</summary>
public sealed class MockErpOptions
{
    /// <summary>Configuration section name.</summary>
    public const string Section = "MockErp";

    /// <summary>Serves the <c>/mock-erp</c> endpoints; off by default.</summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// The mock is refused in the Production environment unless this is set as well: a mock that
    /// accepts orders on a live deployment would swallow real ones. Set it only for an end-to-end
    /// check on a deployment.
    /// </summary>
    public bool AllowInProduction { get; set; }

    /// <summary>API key callers must send (header <c>X-Api-Key</c>, or <c>?key=</c> on the page). Required when enabled.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Share of order pushes answered with 503, to exercise the retry path (0–1).</summary>
    public double FailureRate { get; set; }

    /// <summary>
    /// Moves an order one state on (open → in progress → fulfilled → invoiced) when its status is
    /// read this many minutes after its last change, so demos progress on their own; 0 leaves that
    /// to the page's buttons.
    /// </summary>
    public int AdvanceMinutes { get; set; }
}
