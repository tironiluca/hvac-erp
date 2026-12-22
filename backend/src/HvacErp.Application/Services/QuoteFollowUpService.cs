using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Services;

/// <summary>Default <see cref="IQuoteFollowUpService"/>. Every follow-up is reached through its quote, so the caller's stores apply.</summary>
public class QuoteFollowUpService(IAppDbContext context, ICurrentUser currentUser) : IQuoteFollowUpService
{
    /// <summary>A date-only value as it is stored: midnight UTC of the calendar day sent, whatever its kind.</summary>
    internal static DateTime Day(DateTime date) => DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);

    /// <summary>A follow-up for the caller, not yet on a quote.</summary>
    internal static QuoteFollowUp New(DateTime dueDate, string? note, ICurrentUser user) => new()
    {
        DueDate = Due(dueDate), Note = Note(note), OwnerId = user.ProfileId(), CreatedBy = user.Name,
    };

    /// <inheritdoc />
    public async Task<List<FollowUpOwnerDto>> GetOwnersAsync(int quoteId, CancellationToken cancellationToken = default)
    {
        var members = await Owners(await GetStoreAsync(quoteId, cancellationToken))
            .Select(m => m.User).AsNoTracking().ToListAsync(cancellationToken);
        return members
            .Select(u => new FollowUpOwnerDto(u.Id, u.NameOrEmail()))
            .OrderBy(o => o.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <inheritdoc />
    public async Task<QuoteFollowUpDto> AddAsync(int quoteId, SaveFollowUpRequest request, CancellationToken cancellationToken = default)
    {
        EnsureAllowed();
        var storeId = await GetStoreAsync(quoteId, cancellationToken);
        var followUp = New(request.DueDate, request.Note, currentUser);
        followUp.QuoteId = quoteId;
        if (request.OwnerId is { } ownerId && ownerId != followUp.OwnerId)
        {
            await EnsureOwnerAsync(ownerId, storeId, cancellationToken);
            followUp.OwnerId = ownerId;
        }

        context.QuoteFollowUps.Add(followUp);
        await context.SaveChangesAsync(cancellationToken);
        return await ReadAsync(quoteId, followUp.Id, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<QuoteFollowUpDto> UpdateAsync(int quoteId, int id, SaveFollowUpRequest request, CancellationToken cancellationToken = default)
    {
        EnsureAllowed();
        var followUp = await GetAsync(quoteId, id, cancellationToken);
        followUp.DueDate = Due(request.DueDate);
        followUp.Note = Note(request.Note);
        // Someone who has left the store since keeps what they had; only a new owner is checked.
        if (request.OwnerId is { } ownerId && ownerId != followUp.OwnerId)
        {
            await EnsureOwnerAsync(ownerId, await GetStoreAsync(quoteId, cancellationToken), cancellationToken);
            followUp.OwnerId = ownerId;
        }

        await context.SaveChangesAsync(cancellationToken);
        return await ReadAsync(quoteId, id, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<QuoteFollowUpDto> SetDoneAsync(int quoteId, int id, bool done, CancellationToken cancellationToken = default)
    {
        EnsureAllowed();
        var followUp = await GetAsync(quoteId, id, cancellationToken);
        if (done != (followUp.DoneAt is not null))
        {
            followUp.DoneAt = done ? DateTime.UtcNow : null;
            followUp.DoneBy = done ? currentUser.Name : null;
            await context.SaveChangesAsync(cancellationToken);
        }
        return await ReadAsync(quoteId, id, cancellationToken);
    }

    /// <inheritdoc />
    public async Task DeleteAsync(int quoteId, int id, CancellationToken cancellationToken = default)
    {
        EnsureAllowed();
        context.QuoteFollowUps.Remove(await GetAsync(quoteId, id, cancellationToken));
        await context.SaveChangesAsync(cancellationToken);
    }

    private void EnsureAllowed() => currentUser.EnsureInRole("change a quote's follow-ups", UserRole.Sales, UserRole.Admin);

    private static DateTime Due(DateTime date) =>
        date == default ? throw new BusinessRuleException("A follow-up needs the day it is due.") : Day(date);

    private static string? Note(string? text)
    {
        var note = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        return note?.Length > QuoteFollowUp.NoteMaxLength
            ? throw new BusinessRuleException($"The note must be at most {QuoteFollowUp.NoteMaxLength} characters.")
            : note;
    }

    private async Task<int> GetStoreAsync(int quoteId, CancellationToken cancellationToken) =>
        await context.Quotes.Where(q => q.Id == quoteId).Select(q => (int?)q.StoreId).FirstOrDefaultAsync(cancellationToken)
        ?? throw new NotFoundException(nameof(Quote), quoteId);

    private IQueryable<TenantMembership> Owners(int storeId) =>
        context.TenantMemberships.Where(m =>
            m.User.IsActive && (m.Role == UserRole.Sales || m.Role == UserRole.Admin)
            && (m.AllStores || m.Stores.Any(s => s.StoreId == storeId)));

    private async Task EnsureOwnerAsync(Guid ownerId, int storeId, CancellationToken cancellationToken)
    {
        if (!await Owners(storeId).AnyAsync(m => m.UserId == ownerId, cancellationToken))
        {
            throw new BusinessRuleException("A follow-up can only be given to someone in Sales or Admin who works in the quote's store.");
        }
    }

    private IQueryable<QuoteFollowUp> Of(int quoteId, int id) =>
        context.QuoteFollowUps.Include(f => f.Owner).Where(f => f.Id == id && f.Quote.Id == quoteId);

    private async Task<QuoteFollowUp> GetAsync(int quoteId, int id, CancellationToken cancellationToken) =>
        await Of(quoteId, id).FirstOrDefaultAsync(cancellationToken) ?? throw new NotFoundException(nameof(QuoteFollowUp), id);

    /// <summary>The follow-up as saved, with the name of an owner that may just have changed.</summary>
    private async Task<QuoteFollowUpDto> ReadAsync(int quoteId, int id, CancellationToken cancellationToken) =>
        (await Of(quoteId, id).AsNoTracking().FirstAsync(cancellationToken)).ToDto();
}
