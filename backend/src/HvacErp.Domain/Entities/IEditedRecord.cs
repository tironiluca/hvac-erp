namespace HvacErp.Domain.Entities;

/// <summary>
/// A record several people may have open to edit. Each edit gives it a new <see cref="ConcurrencyToken"/>, its lines
/// included, and a save names the one it was opened with: a mismatch means that someone else saved it in between.
/// </summary>
public interface IEditedRecord
{
    /// <summary>
    /// Changes with every edit made by a person, not with what the application notes on the record by itself (the path of
    /// a generated PDF). Also in the <c>WHERE</c> of every update, so of two saves at the same moment one fails.
    /// </summary>
    Guid ConcurrencyToken { get; set; }

    /// <summary>When it was last edited; null when it never was.</summary>
    DateTime? UpdatedAt { get; set; }

    /// <summary>Who edited it last (Supabase e-mail / user id).</summary>
    string? UpdatedBy { get; set; }
}

/// <summary>Marks edits of an <see cref="IEditedRecord"/>.</summary>
public static class EditedRecords
{
    /// <summary>Marks an edit: a new <see cref="IEditedRecord.ConcurrencyToken"/>, and who made it when.</summary>
    public static void Touch(this IEditedRecord record, string? by)
    {
        record.ConcurrencyToken = Guid.NewGuid();
        record.UpdatedAt = DateTime.UtcNow;
        record.UpdatedBy = by;
    }
}
