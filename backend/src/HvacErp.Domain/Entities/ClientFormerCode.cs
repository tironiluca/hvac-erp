namespace HvacErp.Domain.Entities;

/// <summary>
/// The code of a client that was merged into another. Searches and a repeated import still find the client it
/// became, and no new client may take it.
/// </summary>
public class ClientFormerCode : ITenantOwned
{
    public int TenantId { get; set; }

    public int Id { get; set; }

    /// <summary>The client that stayed.</summary>
    public int ClientId { get; set; }
    public Client Client { get; set; } = null!;

    /// <summary>The code of the one that went.</summary>
    public string Code { get; set; } = string.Empty;

    public DateTime MergedAt { get; set; }
    public string? MergedBy { get; set; }
}
