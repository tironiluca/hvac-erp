namespace HvacErp.Domain.Entities;

/// <summary>
/// Two clients an Admin has said are not the same, though they share a number or an e-mail: they are no longer
/// proposed as duplicates of each other.
/// </summary>
public class ClientDistinction : ITenantOwned
{
    public int TenantId { get; set; }

    public int Id { get; set; }

    /// <summary>The one with the lower id, so a pair is kept once.</summary>
    public int FirstClientId { get; set; }
    public Client FirstClient { get; set; } = null!;

    public int SecondClientId { get; set; }
    public Client SecondClient { get; set; } = null!;

    public DateTime MarkedAt { get; set; }
    public string? MarkedBy { get; set; }
}
