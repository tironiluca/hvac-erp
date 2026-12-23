using HvacErp.Application.Common;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Dtos;

/// <summary>
/// Maps loaded Quote aggregates to DTOs. Callers must have eager-loaded Client, Operator,
/// Products (with Product), DuctedUnits (with Outlets), ServiceItems (with ServiceItem),
/// Extras (with ExtraType), Incentives (with IncentiveScheme), StatusEvents and Attachments.
/// </summary>
public static class QuoteMappingExtensions
{
    /// <summary>Human-facing quote number: <c>Number/Version</c>, plus <c>.Revision</c> when revised (e.g. <c>12/3.2</c>).</summary>
    public static string DisplayNumber(this Quote q) => DisplayNumber(q.Number, q.Version, q.Revision);

    /// <summary>The same number from its parts, for projections that do not load the quote.</summary>
    public static string DisplayNumber(int number, int version, int revision) =>
        revision > 0 ? $"{number}/{version}.{revision}" : $"{number}/{version}";

    /// <summary>
    /// Maps a quote (with Client loaded) to its list-row DTO. The store's name is not on the quote: pass it
    /// where the row shows it (the list projects it in SQL instead).
    /// </summary>
    public static QuoteListItemDto ToListItemDto(this Quote q, string storeName = "") => new(
        q.Id, q.Number, q.Version, q.Revision,
        q.ClientId, q.Client.FullName, q.Client.Code,
        q.Department, q.CreatedAt, q.CurrentStatus, q.FinalPrice,
        q.StoreId, storeName);

    /// <summary>Maps a fully loaded quote to its detail DTO, deriving the survey / recall / confirm flags from the status history.</summary>
    public static QuoteDetailDto ToDetailDto(this Quote q)
    {
        var survey = LatestEvent(q, QuoteStatusCodes.SurveyDone);
        var recall = LatestEvent(q, QuoteStatusCodes.Recalled);
        var confirm = LatestEvent(q, QuoteStatusCodes.Confirmed);

        return new QuoteDetailDto(
            q.Id, q.Number, q.Version, q.Revision, q.ParentQuoteId,
            q.ClientId, q.Client.FullName,
            q.OperatorId, q.Operator?.Name,
            q.Department, q.CreatedAt,
            q.CurrentStatus,
            survey is not null, survey?.OccurredAt,
            recall is not null, recall?.OccurredAt, recall?.Notes,
            confirm is not null, confirm?.OccurredAt,
            q.Predisposed, q.Vat, q.ManualDiscount,
            q.MachinesPrice, q.InstallationPrice, q.Rounding, q.FinalPrice,
            q.Incentives.OrderBy(i => i.IncentiveScheme.SortOrder).Select(i => i.ToDto()).ToList(),
            q.InstallationAddress, q.InstallationCity,
            q.InstallationPositionNotes, q.FloorPlanImageUrl, q.PdfPath is not null,
            q.Products.Select(p => p.ToDto()).ToList(),
            q.DuctedUnits.Select(d => d.ToDto()).ToList(),
            q.ServiceItems.Select(s => s.ToDto()).ToList(),
            q.Extras.Select(e => e.ToDto()).ToList(),
            q.StatusEvents.OrderBy(e => e.OccurredAt)
                .Select(e => new QuoteStatusEventDto(e.Id, e.Status, e.OccurredAt, e.Notes, e.ChangedBy)).ToList(),
            q.Attachments.Select(a => new QuoteAttachmentDto(a.Id, a.FileName, a.UploadedAt)).ToList(),
            FloorPlanSketchJson.Parse(q.FloorPlanSketchJson),
            q.FollowUps.OrderBy(f => f.DoneAt is not null).ThenBy(f => f.DoneAt is null ? f.DueDate : default)
                .ThenByDescending(f => f.DoneAt).ThenBy(f => f.Id).Select(f => f.ToDto()).ToList(),
            q.StoreId,
            q.ConcurrencyToken.ToString());
    }

    /// <summary>Maps a follow-up (with its owner loaded) to its DTO.</summary>
    public static QuoteFollowUpDto ToDto(this QuoteFollowUp f) => new(
        f.Id, f.DueDate, f.Note, f.OwnerId, f.Owner?.NameOrEmail(), f.DoneAt, f.DoneBy, f.CreatedAt, f.CreatedBy);

    /// <summary>What to call a person: their name, else their e-mail address.</summary>
    public static string NameOrEmail(this AppUser user) =>
        string.IsNullOrWhiteSpace(user.DisplayName) ? user.Email : user.DisplayName;

    private static QuoteStatusEvent? LatestEvent(Quote q, string status) =>
        q.StatusEvents.Where(e => e.Status == status).OrderByDescending(e => e.OccurredAt).FirstOrDefault();

    /// <summary>Maps a quote child row to its DTO.</summary>
    public static QuoteProductDto ToDto(this QuoteProduct p) => new(
        p.Id, p.ProductId, p.Product.Brand, p.Product.Model, p.Role, p.Quantity,
        p.Price, p.DiscountedPrice);

    /// <summary>Maps a quote incentive (with its scheme loaded) to its DTO.</summary>
    public static QuoteIncentiveDto ToDto(this QuoteIncentive i) => new(
        i.IncentiveSchemeId, i.IncentiveScheme.Code, i.IncentiveScheme.Label, i.IncentiveScheme.Kind,
        i.Mode, i.Value, i.Amount, i.CustomerAmount(), i.IncentiveScheme.RequiresConfirmation, i.Confirmed);

    /// <summary>What the customer pays under an invoice discount (its share of the grossed-up total); null otherwise.</summary>
    public static decimal? CustomerAmount(this QuoteIncentive i) =>
        i.IncentiveScheme.Kind == IncentiveKinds.InvoiceDiscount && i.Amount is { } grossed && i.IncentiveScheme.Percent is { } share
            ? Math.Round(grossed * share / 100m, 2, MidpointRounding.AwayFromZero)
            : null;

    /// <summary>Maps a quote child row to its DTO.</summary>
    public static QuoteServiceItemDto ToDto(this QuoteServiceItem s) => new(
        s.Id, s.ServiceItemId, s.ServiceItem.Name, s.Quantity, s.UnitPrice);

    /// <summary>Maps a quote child row to its DTO.</summary>
    public static QuoteExtraDto ToDto(this QuoteExtra e) => new(
        e.Id, e.ExtraTypeId, e.ExtraType.Code, e.ExtraType.Label, e.ExtraType.QuantityBased, e.Quantity, e.UnitPrice);

    /// <summary>Maps a quote child row to its DTO.</summary>
    public static DuctedUnitDto ToDto(this DuctedUnit d) => new(
        d.Id,
        d.CloudQuantity, d.PlenumQuantity, d.HasFlexibleHose, d.FlexibleHoseQuantity,
        d.HasRigidHose, d.RigidHoseQuantity, d.RemoteQuantity,
        d.Outlets.OrderBy(o => o.Position)
            .Select(o => new DuctedUnitOutletDto(o.Id, o.Position, o.SystemType, o.VentCount)).ToList());
}
