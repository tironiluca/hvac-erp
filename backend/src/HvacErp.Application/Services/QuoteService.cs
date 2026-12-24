using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Erp;
using HvacErp.Application.Interfaces;
using HvacErp.Application.Modules;
using HvacErp.Application.Pricing;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Services;

/// <summary>Default <see cref="Interfaces.IQuoteService"/>: delegates numbering and pricing, owns the lifecycle.</summary>
public class QuoteService(
    IAppDbContext context,
    IQuoteNumberingService numbering,
    IQuotePricingService pricing,
    ICurrentUser currentUser,
    IErpExportService? erp = null,
    IFileStorageService? storage = null,
    IModuleSwitches? modules = null) : IQuoteService
{
    // Built per instance: the status order reads the lookup table through this request's context. A
    // number sorts its versions and revisions by id, which is their creation order.
    private readonly ListSort<Quote> listSort = new ListSort<Quote>(q => q.Id, "createdAt", defaultDescending: true)
        .Add("createdAt", q => q.CreatedAt)
        .Add("number", q => q.Number)
        .Add("client", q => q.Client.FullName)
        .Add("department", q => q.Department)
        .Add("status", q => context.QuoteStatuses.Where(s => s.Code == q.CurrentStatus).Select(s => s.SortOrder).FirstOrDefault())
        .Add("finalPrice", q => q.FinalPrice)
        .Add("store", q => context.Stores.Where(s => s.Id == q.StoreId).Select(s => s.Name).FirstOrDefault());

    // Per instance too: the store name is read through this request's context.
    private System.Linq.Expressions.Expression<Func<Quote, QuoteListItemDto>> ToListItem => q => new QuoteListItemDto(
        q.Id, q.Number, q.Version, q.Revision, q.ClientId, q.Client.FullName, q.Client.Code,
        q.Department, q.CreatedAt, q.CurrentStatus, q.FinalPrice,
        q.StoreId, context.Stores.Where(s => s.Id == q.StoreId).Select(s => s.Name).FirstOrDefault() ?? "");

    public async Task<PagedResult<QuoteListItemDto>> ListAsync(QuoteListQuery request, CancellationToken cancellationToken = default)
    {
        var query = context.Quotes.AsQueryable();

        if (request.SearchTerm is { } search)
        {
            var term = search.ToLower();
            var number = int.TryParse(search, out var parsed) ? parsed : (int?)null;
            query = query.Where(q =>
                q.Number == number ||
                q.Client.FullName.ToLower().Contains(term) ||
                q.Client.Code.ToLower().Contains(term));
        }

        if (request.ClientId is { } clientId)
        {
            query = query.Where(q => q.ClientId == clientId);
        }

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            query = query.Where(q => q.CurrentStatus == request.Status);
        }

        if (!string.IsNullOrWhiteSpace(request.Department))
        {
            query = query.Where(q => q.Department == request.Department);
        }

        // Narrows within the stores the tenancy filter already allows; it can never reach another store.
        if (request.StoreId is { } storeId)
        {
            query = query.Where(q => q.StoreId == storeId);
        }

        if (request.FollowUpBy is { } followUpBy)
        {
            var day = QuoteFollowUpService.Day(followUpBy);
            var mine = request.FollowUpMine == true;
            var me = currentUser.ProfileId();
            query = query.Where(q => q.FollowUps.Any(f => f.DoneAt == null && f.DueDate <= day && (!mine || f.OwnerId == me)));
        }

        if (!string.IsNullOrEmpty(request.Attention))
        {
            query = query.NeedingAttention(request.Attention, QuoteFollowUpService.Day(request.Today ?? DateTime.UtcNow),
                await context.GetAttentionLimitsAsync(cancellationToken), context);
        }

        return await query.ToPageAsync(request, listSort, ToListItem, cancellationToken);
    }

    public async Task<QuoteDetailDto> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var quote = await LoadDetailedAsync(id, cancellationToken);
        return quote.ToDetailDto();
    }

    public async Task<QuoteDetailDto> CreateAsync(UpsertQuoteRequest request, CancellationToken cancellationToken = default)
    {
        _ = await context.Clients.FindAsync([request.ClientId], cancellationToken)
            ?? throw new NotFoundException(nameof(Client), request.ClientId);

        // The store is decided first: without one there is nothing to price or number against.
        var quote = new Quote { ClientId = request.ClientId, StoreId = context.Tenant.RequireStoreId() };
        await ApplyRequestAsync(quote, request, cancellationToken);
        await pricing.PriceAsync(quote, cancellationToken: cancellationToken);

        return await AddNumberedAsync(quote, () => numbering.AssignNumberingAsync(quote, cancellationToken), cancellationToken);
    }

    public async Task<QuoteDetailDto> CreateRevisionAsync(int id, CancellationToken cancellationToken = default)
    {
        var source = await LoadDetailedAsync(id, cancellationToken);
        var copy = await CopyAsync(source, source.ClientId, cancellationToken);
        return await AddNumberedAsync(copy, () => numbering.AssignRevisionAsync(copy, source, cancellationToken), cancellationToken);
    }

    public async Task<QuoteDetailDto> CreateVersionAsync(int id, CancellationToken cancellationToken = default)
    {
        var source = await LoadDetailedAsync(id, cancellationToken);
        var copy = await CopyAsync(source, source.ClientId, cancellationToken);
        return await AddNumberedAsync(copy, () => numbering.AssignVersionAsync(copy, source, cancellationToken), cancellationToken);
    }

    public async Task<QuoteDetailDto> DuplicateAsync(int id, DuplicateQuoteRequest request, CancellationToken cancellationToken = default)
    {
        var source = await LoadDetailedAsync(id, cancellationToken);
        var clientId = request.ClientId ?? source.ClientId;
        if (clientId != source.ClientId)
        {
            _ = await context.Clients.FindAsync([clientId], cancellationToken)
                ?? throw new NotFoundException(nameof(Client), clientId);
        }

        var copy = await CopyAsync(source, clientId, cancellationToken);
        return await AddNumberedAsync(copy, () => numbering.AssignNewNumberAsync(copy, cancellationToken), cancellationToken);
    }

    public async Task<IReadOnlyList<QuoteListItemDto>> GetSeriesAsync(int id, CancellationToken cancellationToken = default)
    {
        var quote = await context.Quotes
            .Where(q => q.Id == id)
            .Select(q => new { q.StoreId, q.Number })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException(nameof(Quote), id);

        // Not paged: a number holds one client's alternatives and their corrections, a handful of rows.
        return await context.Quotes
            .Where(q => q.StoreId == quote.StoreId && q.Number == quote.Number)
            .OrderBy(q => q.Version)
            .ThenBy(q => q.Revision)
            .Select(ToListItem)
            .ToListAsync(cancellationToken);
    }

    public async Task<QuoteDetailDto> UpdateAsync(int id, UpsertQuoteRequest request, CancellationToken cancellationToken = default)
    {
        var quote = await context.Quotes
            .Include(q => q.Products)
            .Include(q => q.DuctedUnits).ThenInclude(d => d.Outlets)
            .Include(q => q.ServiceItems)
            .Include(q => q.Extras)
            .Include(q => q.Incentives)
            .FirstOrDefaultAsync(q => q.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Quote), id);

        if (quote.CurrentStatus == QuoteStatusCodes.Confirmed)
        {
            throw new BusinessRuleException("A confirmed quote can no longer be edited — create a new revision instead.");
        }

        quote.EnsureUnchangedSince(request.RowVersion);

        // Where the quote sits in its series is settled when it is created, not by an edit.
        request = request with { ParentQuoteId = quote.ParentQuoteId };

        context.QuoteProducts.RemoveRange(quote.Products);
        context.DuctedUnitOutlets.RemoveRange(quote.DuctedUnits.SelectMany(d => d.Outlets));
        context.DuctedUnits.RemoveRange(quote.DuctedUnits);
        context.QuoteServiceItems.RemoveRange(quote.ServiceItems);
        context.QuoteExtras.RemoveRange(quote.Extras);
        // Customer acceptances are not part of the edit form: they survive a save.
        var previousIncentives = quote.Incentives.ToDictionary(i => i.IncentiveSchemeId);
        // A retired product, service item or extra the quote already has may stay on it.
        var previous = new QuoteLines(
            quote.Products.Select(p => p.ProductId).ToList(),
            quote.ServiceItems.Select(s => s.ServiceItemId).ToList(),
            quote.Extras.Select(e => e.ExtraTypeId).ToList());
        context.QuoteIncentives.RemoveRange(quote.Incentives);
        quote.Products.Clear();
        quote.DuctedUnits.Clear();
        quote.ServiceItems.Clear();
        quote.Extras.Clear();
        quote.Incentives.Clear();

        await ApplyRequestAsync(quote, request, cancellationToken, previousIncentives, previous);
        await pricing.PriceAsync(quote, cancellationToken: cancellationToken);

        await SaveEditAsync(quote, cancellationToken);

        var reloaded = await LoadDetailedAsync(quote.Id, cancellationToken);
        return reloaded.ToDetailDto();
    }

    /// <summary>Saves an edit of the quote, unless someone else's was saved since it was read here.</summary>
    private Task SaveEditAsync(Quote quote, CancellationToken cancellationToken) =>
        context.SaveEditAsync(quote, quote.Id, context.Quotes.Where(q => q.Id == quote.Id), currentUser.Name, cancellationToken);

    public async Task MarkSurveyDoneAsync(int id, CancellationToken cancellationToken = default)
    {
        var quote = await GetTrackedAsync(id, cancellationToken);
        AppendStatusEvent(quote, QuoteStatusCodes.SurveyDone, notes: null);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task RecallAsync(int id, RecallQuoteRequest request, CancellationToken cancellationToken = default)
    {
        var quote = await GetTrackedAsync(id, cancellationToken);
        AppendStatusEvent(quote, QuoteStatusCodes.Recalled, request.Notes);
        if (request.FollowUpDate is { } date)
        {
            quote.FollowUps.Add(QuoteFollowUpService.New(date, request.Notes, currentUser));
        }
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task ConfirmAsync(int id, string? rowVersion = null, CancellationToken cancellationToken = default)
    {
        currentUser.EnsureInRole("confirm a quote", UserRole.Sales, UserRole.Admin);
        var quote = await GetTrackedAsync(id, cancellationToken);
        // What is confirmed is sold: it must be the quote they were looking at.
        quote.EnsureUnchangedSince(rowVersion);
        await EnsureUnitsAllowedAsync(id, cancellationToken);
        AppendStatusEvent(quote, QuoteStatusCodes.Confirmed, notes: null);
        if (erp is not null && (modules ?? AllModulesOn.Instance).IsEnabled(AppModules.Erp))
        {
            // Same transaction as the confirmation: the order cannot be lost if the ERP is down.
            await erp.EnqueueAsync(id, quote.StatusEvents.Last().OccurredAt, cancellationToken);
        }
        await SaveEditAsync(quote, cancellationToken);
    }

    /// <summary>
    /// Refuses units the outdoor one's matrix does not allow. Saving the quote checks it too, but the matrix may be newer
    /// than the last save, and what is confirmed is sold.
    /// </summary>
    private async Task EnsureUnitsAllowedAsync(int id, CancellationToken cancellationToken)
    {
        var lines = await context.QuoteProducts.AsNoTracking().Include(l => l.Product)
            .Where(l => l.QuoteId == id).OrderBy(l => l.Id)
            .ToListAsync(cancellationToken);
        if (lines.Find(l => l.Role == ProductRole.ExternalUnit) is { } outdoor
            && await context.UnitMatrixAsync(outdoor.ProductId, cancellationToken) is { } matrix
            && matrix.Refusal(outdoor, lines, lines.DistinctBy(l => l.ProductId).ToDictionary(l => l.ProductId, l => l.Product)) is { } refusal)
        {
            throw new BusinessRuleException($"{refusal} Edit the quote before confirming it.");
        }
    }

    /// <summary>
    /// Toggles the customer's acceptance of an incentive that requires it (an invoice discount).
    /// Separate from <see cref="UpdateAsync"/> so it can still be flipped once the quote is locked
    /// (legacy toggled <c>PP_CONFERMATO_SF</c> independently).
    /// </summary>
    public async Task ToggleIncentiveConfirmationAsync(int id, int schemeId, CancellationToken cancellationToken = default)
    {
        currentUser.EnsureInRole("change an incentive confirmation", UserRole.Sales, UserRole.Admin);
        var incentive = await context.QuoteIncentives
            .Include(i => i.IncentiveScheme)
            // Through the quote, so its store filter applies (child rows are filtered by tenant only).
            .FirstOrDefaultAsync(i => i.Quote.Id == id && i.IncentiveSchemeId == schemeId, cancellationToken)
            ?? throw new NotFoundException(nameof(QuoteIncentive), $"{id}/{schemeId}");

        if (!incentive.IncentiveScheme.RequiresConfirmation)
        {
            throw new BusinessRuleException($"'{incentive.IncentiveScheme.Label}' does not need the customer's confirmation.");
        }

        incentive.Confirmed = !incentive.Confirmed;
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var quote = await GetTrackedAsync(id, cancellationToken);

        // A quote other records depend on is not deleted from under them.
        if (await context.ScheduledInstallations.AnyAsync(s => s.QuoteId == id, cancellationToken))
        {
            throw new BusinessRuleException("This quote has a scheduled installation — remove it from the calendar first.");
        }

        // Later versions and revisions point at the first quote of their number.
        if (await context.Quotes.AnyAsync(q => q.ParentQuoteId == id, cancellationToken))
        {
            throw new BusinessRuleException("Other versions or revisions were made from this quote — delete those first.");
        }

        // Deleting would cascade to the export row and lose the only trace of an order the ERP holds.
        if (await context.ErpOrderExports.AnyAsync(e => e.QuoteId == id && e.Status == ErpExportStatuses.Sent, cancellationToken))
        {
            throw new BusinessRuleException("This quote's order is already in the ERP, so it can no longer be deleted.");
        }

        // The register keeps every record, voided or not, and deleting would cascade to them.
        if (await context.FGasRecords.AnyAsync(f => f.QuoteId == id, cancellationToken))
        {
            throw new BusinessRuleException("This quote has F-Gas records, which must be kept, so it can no longer be deleted.");
        }

        // The quote's files go with it, after the rows: a leftover file is clutter, a leftover row
        // pointing at a deleted file is a broken link.
        var files = await context.QuoteAttachments.Where(a => a.QuoteId == id).Select(a => a.FilePath).ToListAsync(cancellationToken);
        if (quote.PdfPath is not null)
        {
            files.Add(quote.PdfPath);
        }

        context.Quotes.Remove(quote);
        await context.SaveChangesAsync(cancellationToken);

        if (storage is not null)
        {
            foreach (var path in files)
            {
                await storage.TryDeleteAsync(path, cancellationToken);
            }
        }
    }

    /// <summary>
    /// Appends a lifecycle event and moves the denormalized <see cref="Quote.CurrentStatus"/> forward.
    /// Confirmed is terminal: it never regresses to Survey/Recalled.
    /// </summary>
    private void AppendStatusEvent(Quote quote, string status, string? notes)
    {
        quote.StatusEvents.Add(new QuoteStatusEvent
        {
            Status = status,
            OccurredAt = DateTime.UtcNow,
            Notes = notes,
            ChangedBy = currentUser.Name
        });

        if (quote.CurrentStatus != QuoteStatusCodes.Confirmed)
        {
            quote.CurrentStatus = status;
        }
    }

    /// <summary>
    /// A new draft with the source's content, in the source's store, priced from today's catalogue. What
    /// happened to the source stays with it: status history, customer acceptances, PDF, attachments,
    /// appointments and ERP order. The installation site is left out for another client.
    /// </summary>
    private async Task<Quote> CopyAsync(Quote source, int clientId, CancellationToken cancellationToken)
    {
        var from = source.ToDetailDto();
        var sameClient = clientId == source.ClientId;
        var request = new UpsertQuoteRequest(
            clientId,
            from.OperatorId,
            ParentQuoteId: null,
            from.Department,
            from.Predisposed,
            from.Vat,
            from.ManualDiscount,
            sameClient ? from.InstallationAddress : null,
            sameClient ? from.InstallationCity : null,
            sameClient ? from.InstallationPositionNotes : null,
            from.Products.Select(p => new QuoteProductInput(p.ProductId, p.Role, p.Quantity)).ToList(),
            from.DuctedUnits.Select(d => new DuctedUnitInput(
                d.CloudQuantity, d.PlenumQuantity, d.HasFlexibleHose, d.FlexibleHoseQuantity, d.HasRigidHose,
                d.RigidHoseQuantity, d.RemoteQuantity,
                d.Outlets.OrderBy(o => o.Position).Select(o => new DuctedUnitOutletInput(o.Position, o.SystemType, o.VentCount)).ToList())).ToList(),
            from.ServiceItems.Select(s => new QuoteServiceItemInput(s.ServiceItemId, s.Quantity)).ToList(),
            from.Extras.Select(e => new QuoteExtraInput(e.ExtraTypeId, e.Quantity)).ToList(),
            sameClient ? from.FloorPlanSketch : null,
            from.Incentives.Select(i => new QuoteIncentiveInput(i.IncentiveSchemeId, i.Mode, i.Value)).ToList());

        // What has been retired since may stay, as it does when the source itself is edited.
        var copy = new Quote
        {
            ClientId = clientId,
            StoreId = source.StoreId,
            OperatorId = source.OperatorId,
            Vat = source.Vat,
            Department = source.Department,
        };
        var carried = new QuoteLines(
            source.Products.Select(p => p.ProductId).ToList(),
            source.ServiceItems.Select(s => s.ServiceItemId).ToList(),
            source.Extras.Select(e => e.ExtraTypeId).ToList());
        await ApplyRequestAsync(copy, request, cancellationToken, source.Incentives.ToDictionary(i => i.IncentiveSchemeId), carried);
        foreach (var incentive in copy.Incentives)
        {
            // The customer accepted the source's amounts, not these.
            incentive.Confirmed = false;
        }
        await pricing.PriceAsync(copy, carriedUnits: true, cancellationToken);
        return copy;
    }

    /// <summary>
    /// Numbers and saves a new quote. Numbering reads the store's series (the next free number, the
    /// client's versions and revisions) and the insert claims it: the store's lock is held across both,
    /// so two people creating quotes at once never pick the same number.
    /// </summary>
    private async Task<QuoteDetailDto> AddNumberedAsync(Quote quote, Func<Task> assignNumber, CancellationToken cancellationToken)
    {
        await using (var series = await context.BeginExclusiveAsync(ExclusiveScope.QuoteNumbers, quote.StoreId, cancellationToken))
        {
            await assignNumber();
            context.Quotes.Add(quote);
            await context.SaveChangesAsync(cancellationToken);
            await series.CommitAsync(cancellationToken);
        }

        var reloaded = await LoadDetailedAsync(quote.Id, cancellationToken);
        return reloaded.ToDetailDto();
    }

    private async Task<Quote> GetTrackedAsync(int id, CancellationToken cancellationToken) =>
        await context.Quotes
            .Include(q => q.StatusEvents)
            .FirstOrDefaultAsync(q => q.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Quote), id);

    private async Task<Quote> LoadDetailedAsync(int id, CancellationToken cancellationToken) =>
        await context.Quotes
            .Include(q => q.Client)
            .Include(q => q.Operator)
            .Include(q => q.Products).ThenInclude(p => p.Product)
            .Include(q => q.DuctedUnits).ThenInclude(d => d.Outlets)
            .Include(q => q.ServiceItems).ThenInclude(s => s.ServiceItem)
            .Include(q => q.Extras).ThenInclude(e => e.ExtraType)
            .Include(q => q.Incentives).ThenInclude(i => i.IncentiveScheme)
            .Include(q => q.StatusEvents)
            .Include(q => q.Attachments)
            .Include(q => q.FollowUps).ThenInclude(f => f.Owner)
            .FirstOrDefaultAsync(q => q.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Quote), id);

    private async Task ApplyRequestAsync(
        Quote quote,
        UpsertQuoteRequest request,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<int, QuoteIncentive>? previousIncentives = null,
        QuoteLines? previousLines = null)
    {
        previousIncentives ??= new Dictionary<int, QuoteIncentive>();
        var schemes = await LoadRequestedSchemesAsync(request, previousIncentives, cancellationToken);

        await context.EnsureOfferedOperatorAsync(request.OperatorId, quote.OperatorId, cancellationToken);
        await context.EnsureOfferedProductsAsync(
            request.Products.Select(p => p.ProductId), previousLines?.ProductIds ?? [], cancellationToken);
        await context.EnsureOfferedServiceItemsAsync(
            request.ServiceItems.Select(s => s.ServiceItemId), previousLines?.ServiceItemIds ?? [], cancellationToken);
        await context.EnsureOfferedExtraTypesAsync(
            request.Extras.Select(e => e.ExtraTypeId), previousLines?.ExtraTypeIds ?? [], cancellationToken);
        // A retired VAT option or department the quote already has may stay on it.
        await context.VatOptions.EnsureOfferedCodeAsync(request.Vat, quote.Vat, "VAT option", cancellationToken);
        await context.QuoteDepartments.EnsureOfferedCodeAsync(request.Department, quote.Department, "quote department", cancellationToken);
        quote.OperatorId = request.OperatorId;
        quote.ParentQuoteId = request.ParentQuoteId;
        quote.Department = request.Department;
        quote.Predisposed = request.Predisposed;
        quote.Vat = request.Vat;
        quote.ManualDiscount = request.ManualDiscount;
        quote.InstallationAddress = string.IsNullOrWhiteSpace(request.InstallationAddress) ? null : request.InstallationAddress.Trim();
        quote.InstallationCity = string.IsNullOrWhiteSpace(request.InstallationCity) ? null : request.InstallationCity.Trim();
        quote.InstallationPositionNotes = request.InstallationPositionNotes;
        quote.FloorPlanSketchJson = FloorPlanSketchValidator.Validate(request.FloorPlanSketch);

        foreach (var p in request.Products)
        {
            _ = await context.Products.FindAsync([p.ProductId], cancellationToken)
                ?? throw new NotFoundException(nameof(Product), p.ProductId);

            quote.Products.Add(new QuoteProduct
            {
                ProductId = p.ProductId,
                Role = p.Role,
                Quantity = p.Quantity,
            });
        }

        foreach (var d in request.DuctedUnits)
        {
            var ducted = new DuctedUnit
            {
                CloudQuantity = d.CloudQuantity,
                PlenumQuantity = d.PlenumQuantity,
                HasFlexibleHose = d.HasFlexibleHose,
                FlexibleHoseQuantity = d.FlexibleHoseQuantity,
                HasRigidHose = d.HasRigidHose,
                RigidHoseQuantity = d.RigidHoseQuantity,
                RemoteQuantity = d.RemoteQuantity
            };

            var position = 1;
            foreach (var o in d.Outlets)
            {
                ducted.Outlets.Add(new DuctedUnitOutlet
                {
                    Position = o.Position > 0 ? o.Position : position,
                    SystemType = o.SystemType,
                    VentCount = o.VentCount
                });
                position++;
            }

            quote.DuctedUnits.Add(ducted);
        }

        foreach (var s in request.ServiceItems)
        {
            var serviceItem = await context.ServiceItems.FindAsync([s.ServiceItemId], cancellationToken)
                ?? throw new NotFoundException(nameof(ServiceItem), s.ServiceItemId);

            quote.ServiceItems.Add(new QuoteServiceItem
            {
                ServiceItemId = s.ServiceItemId,
                Quantity = s.Quantity,
                UnitPrice = serviceItem.Price
            });
        }

        foreach (var e in request.Extras)
        {
            var extraType = await context.ExtraTypes.FindAsync([e.ExtraTypeId], cancellationToken)
                ?? throw new NotFoundException(nameof(ExtraType), e.ExtraTypeId);

            quote.Extras.Add(new QuoteExtra
            {
                ExtraTypeId = extraType.Id,
                Quantity = extraType.QuantityBased ? e.Quantity : 1m,
                UnitPrice = extraType.DefaultPrice
            });
        }

        foreach (var input in (request.Incentives ?? []).DistinctBy(i => i.IncentiveSchemeId))
        {
            var scheme = schemes[input.IncentiveSchemeId];
            (string? mode, decimal? value) = scheme.Kind == IncentiveKinds.QuoteAmount
                ? ResolveAmountInput(scheme, input)
                : ((string?)null, (decimal?)null);

            quote.Incentives.Add(new QuoteIncentive
            {
                IncentiveSchemeId = scheme.Id,
                IncentiveScheme = scheme,
                Mode = mode,
                Value = value,
                // Amounts are filled in by the pricing engine.
                Confirmed = previousIncentives.TryGetValue(scheme.Id, out var previous) && previous.Confirmed,
            });
        }

        if (quote.Incentives.Count(i => i.IncentiveScheme.Kind == IncentiveKinds.InvoiceDiscount) > 1)
        {
            throw new BusinessRuleException("A quote can carry only one invoice-discount scheme.");
        }
    }

    /// <summary>
    /// The mode and value of a quote amount: as sent, else the scheme's default. A mode sent without a
    /// value takes the scheme's default for that mode.
    /// </summary>
    private static (string Mode, decimal Value) ResolveAmountInput(IncentiveScheme scheme, QuoteIncentiveInput input)
    {
        var (defaultMode, defaultValue) = QuotePricingService.DefaultQuoteAmount(scheme);
        var mode = input.Mode ?? defaultMode;
        if (!AmountModes.All.Contains(mode))
        {
            throw new BusinessRuleException(
                $"'{mode}' is not a way to price '{scheme.Label}'. Use {string.Join(" or ", AmountModes.All)}.");
        }

        var value = input.Value
                    ?? (mode == defaultMode ? defaultValue : mode == AmountModes.Fixed ? scheme.DefaultAmount ?? 0m : scheme.Percent ?? 0m);
        if (value < 0)
        {
            throw new BusinessRuleException($"The value for '{scheme.Label}' cannot be negative.");
        }

        return (mode, value);
    }

    /// <summary>
    /// Loads every scheme the request refers to. A scheme an admin has since deactivated can stay on
    /// a quote that already had it, but cannot be newly added.
    /// </summary>
    private async Task<Dictionary<int, IncentiveScheme>> LoadRequestedSchemesAsync(
        UpsertQuoteRequest request,
        IReadOnlyDictionary<int, QuoteIncentive> previousQuoteIncentives,
        CancellationToken cancellationToken)
    {
        var ids = (request.Incentives ?? []).Select(i => i.IncentiveSchemeId)
            .Distinct()
            .ToList();
        var schemes = await context.IncentiveSchemes
            .Where(s => ids.Contains(s.Id))
            .ToDictionaryAsync(s => s.Id, cancellationToken);

        foreach (var id in ids)
        {
            if (!schemes.TryGetValue(id, out var scheme))
            {
                throw new NotFoundException(nameof(IncentiveScheme), id);
            }
            if (!scheme.Active && !previousQuoteIncentives.ContainsKey(id))
            {
                throw new BusinessRuleException($"'{scheme.Label}' is no longer offered.");
            }
        }

        return schemes;
    }

    /// <summary>The products, service items and extra types a quote held before an edit.</summary>
    private sealed record QuoteLines(
        IReadOnlyCollection<int> ProductIds, IReadOnlyCollection<int> ServiceItemIds, IReadOnlyCollection<int> ExtraTypeIds);
}
