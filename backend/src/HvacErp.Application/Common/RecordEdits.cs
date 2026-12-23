using Microsoft.EntityFrameworkCore;
using HvacErp.Domain.Entities;

namespace HvacErp.Application.Common;

/// <summary>The last edit of a record, as told to someone whose own save came after it.</summary>
/// <param name="By">Who saved it; null when unknown.</param>
/// <param name="At">When (UTC); null when unknown.</param>
/// <param name="RowVersion">The version it left: sent with a save, it says that this edit was seen and is replaced.</param>
public record RecordChangeDto(string? By, DateTime? At, string RowVersion);

/// <summary>
/// The record was edited since the caller opened it, so their save would undo that edit unseen. A 409 whose
/// <c>changed</c> names it.
/// </summary>
public sealed class StaleRecordException(RecordChangeDto changed)
    : ConflictException("Someone else changed this record since you opened it, so nothing was saved.")
{
    /// <summary>The edit the caller has not seen.</summary>
    public RecordChangeDto Changed { get; } = changed;
}

/// <summary>Saves the edit of a record without undoing one made since it was opened (<see cref="IEditedRecord"/>).</summary>
internal static class RecordEdits
{
    /// <summary>
    /// The caller edits what it opened as <paramref name="rowVersion"/>: refused when the record was edited since.
    /// Not asked without a version, which a page opened before the version existed does not send.
    /// </summary>
    public static void EnsureUnchangedSince(this IEditedRecord record, string? rowVersion)
    {
        if (!string.IsNullOrEmpty(rowVersion)
            && !string.Equals(rowVersion, record.ConcurrencyToken.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            throw new StaleRecordException(new RecordChangeDto(record.UpdatedBy, record.UpdatedAt, record.ConcurrencyToken.ToString()));
        }
    }

    /// <summary>Saves an edit of <paramref name="record"/> and its lines; one that lost the race to another is refused as above.</summary>
    /// <param name="id">Its id.</param>
    /// <param name="stored">The record alone, to read what the other edit left.</param>
    public static async Task SaveEditAsync<T>(
        this IAppDbContext context, T record, int id, IQueryable<T> stored, string? by, CancellationToken cancellationToken)
        where T : class, IEditedRecord
    {
        record.Touch(by);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            var now = await stored.AsNoTracking()
                .Select(r => new { r.ConcurrencyToken, r.UpdatedAt, r.UpdatedBy })
                .FirstOrDefaultAsync(cancellationToken)
                ?? throw new NotFoundException(typeof(T).Name, id);
            throw new StaleRecordException(new RecordChangeDto(now.UpdatedBy, now.UpdatedAt, now.ConcurrencyToken.ToString()));
        }
    }
}
