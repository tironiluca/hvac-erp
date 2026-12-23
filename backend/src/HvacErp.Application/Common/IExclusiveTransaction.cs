namespace HvacErp.Application.Common;

/// <summary>
/// What an <see cref="IExclusiveTransaction"/> serialises. Each value is its own lock space, so a
/// key means one thing per scope (today: a store id).
/// </summary>
public enum ExclusiveScope
{
    /// <summary>Numbering a new quote in a store: number, version and revision. Key: the store id.</summary>
    QuoteNumbers = 1,

    /// <summary>Booking installers: who is free, then the appointment. Key: the tenant id, since an installer may work for several stores.</summary>
    FieldSchedule = 2,

    /// <summary>Making one client of two. Key: the tenant id.</summary>
    ClientMerges = 3,
}

/// <summary>
/// A transaction that holds a lock on one <see cref="ExclusiveScope"/> and key until it commits or is
/// disposed: everyone else asking for the same scope and key — on this API instance or another —
/// waits for it, so a read-then-write (the next free number, then the insert) cannot interleave.
/// Disposing it without <see cref="CommitAsync"/> rolls back.
/// </summary>
public interface IExclusiveTransaction : IAsyncDisposable
{
    /// <summary>Commits what was saved inside the transaction and releases the lock.</summary>
    Task CommitAsync(CancellationToken cancellationToken = default);
}
