namespace HvacErp.Domain.Entities;

/// <summary>
/// One change a person made to an audited record: who, when, which record, and the columns that
/// changed with their values before and after. Written by the database context in the same
/// transaction as the change; never edited or deleted by the application.
/// </summary>
public class AuditEntry : ITenantOwned
{
    /// <summary>Column sizes.</summary>
    public const int EntityMaxLength = 60, EntityKeyMaxLength = 100, ActionMaxLength = 10, UserMaxLength = 200;

    /// <summary>Identity.</summary>
    public int Id { get; set; }

    /// <summary>The company whose record changed (for a company's own row, that company).</summary>
    public int TenantId { get; set; }

    /// <summary>When the change was saved (UTC).</summary>
    public DateTime At { get; set; }

    /// <summary>The Supabase user id of the person who made it.</summary>
    public string? UserId { get; set; }

    /// <summary>Their e-mail at the time (else their user id), kept so the entry reads after they leave.</summary>
    public string? UserName { get; set; }

    /// <summary>The kind of record: the entity's name, e.g. <c>Product</c>.</summary>
    public string Entity { get; set; } = string.Empty;

    /// <summary>The record's key; a composite key's parts joined by a comma.</summary>
    public string EntityKey { get; set; } = string.Empty;

    /// <summary><see cref="AuditActions"/>.</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>
    /// The changed columns as a JSON object, keyed by property name: <c>{"old": …, "new": …}</c>
    /// (only <c>new</c> for a created record, only <c>old</c> for a deleted one). A column whose
    /// values are never copied here (a secret, a drawing) shows <c>{"changed": true}</c> instead.
    /// </summary>
    public string Changes { get; set; } = "{}";
}

/// <summary>What happened to the record in an <see cref="AuditEntry"/>.</summary>
public static class AuditActions
{
    /// <summary>The record was created.</summary>
    public const string Created = "Created";

    /// <summary>Some of its columns changed.</summary>
    public const string Updated = "Updated";

    /// <summary>The record was deleted.</summary>
    public const string Deleted = "Deleted";

    /// <summary>Everything held about the record was exported (a client's data-access request); nothing changed.</summary>
    public const string Exported = "Exported";

    /// <summary>Another client was merged into this one; <see cref="AuditEntry.Changes"/> says which, and what moved.</summary>
    public const string Merged = "Merged";

    /// <summary>Every action, for validating a filter.</summary>
    public static readonly IReadOnlyList<string> All = [Created, Updated, Deleted, Exported, Merged];
}
