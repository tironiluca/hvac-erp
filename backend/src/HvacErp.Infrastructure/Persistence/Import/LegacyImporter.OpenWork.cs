using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using static HvacErp.Application.Common.CsvTable;

namespace HvacErp.Infrastructure.Persistence.Import;

/// <summary>
/// The work still open in the previous system: quotes and repairs with their lines, in the store the
/// context writes to. Prices are the imported ones, not recalculated: they are what the customer was
/// told. A quote confirmed here and a repair closed here are left as they are, so a late rerun cannot
/// undo work done since.
/// </summary>
public sealed partial class LegacyImporter
{
    private static readonly string[] QuoteFields =
        [nameof(Quote.FinalPrice), nameof(Quote.MachinesPrice), nameof(Quote.InstallationPrice), nameof(Quote.ManualDiscount),
         nameof(Quote.Predisposed), nameof(Quote.InstallationAddress), nameof(Quote.InstallationCity),
         nameof(Quote.InstallationPositionNotes)];

    private static readonly string[] RepairFields =
        [nameof(Repair.Description), nameof(Repair.Brand), nameof(Repair.Urgent), nameof(Repair.Predisposed),
         nameof(Repair.AllInclusive), nameof(Repair.UnitCount), nameof(Repair.SplitCount), nameof(Repair.Rounding)];

    private static readonly string[] DayFormats =
        ["yyyy-MM-dd", "d/M/yyyy", "d.M.yyyy", "d-M-yyyy", "yyyy/M/d"];

    private const string KindColumn = "kind";
    private const string FromColumn = "from";
    private const string ToColumn = "to";
    private const string NumberColumn = "number";
    private const string VersionColumn = "version";
    private const string RevisionColumn = "revision";
    private const string ClientColumn = "client";
    private const string DateColumn = "date";
    private const string StatusColumn = "status";
    private const string StatusDateColumn = "statusdate";
    private const string DepartmentColumn = "department";
    private const string VatColumn = "vat";
    private const string TypeColumn = "type";
    private const string InstallationDateColumn = "installationdate";
    private const string BrandColumn = "brand";
    private const string ModelColumn = "model";
    private const string ServiceItemColumn = "serviceitem";
    private const string ExtraColumn = "extra";
    private const string QuantityColumn = "quantity";
    private const string UnitPriceColumn = "unitprice";

    /// <summary>Who a status event of an imported record names.</summary>
    private const string ImportedBy = "import";

    /// <summary>The old system's wording, by kind (<c>quote</c>, <c>repair</c>) and text, to a status code.</summary>
    private readonly Dictionary<string, string> _statuses = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(int Number, int Version, int Revision), Quote> _quotes = [];
    private readonly Dictionary<string, Repair> _repairs = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Loads the lookups and the store's quotes and repairs, when a file needs them.</summary>
    private async Task LoadOpenWorkAsync(IReadOnlyCollection<ImportKind> kinds, CancellationToken cancellationToken)
    {
        var (quotes, repairs) = (kinds.Any(k => k is ImportKind.Quotes or ImportKind.QuoteLines), kinds.Any(k => k is ImportKind.Repairs or ImportKind.RepairLines));
        if (!quotes && !repairs && !kinds.Contains(ImportKind.Statuses))
        {
            return;
        }

        await context.QuoteStatuses.LoadAsync(cancellationToken);
        await context.RepairStatuses.LoadAsync(cancellationToken);
        await context.QuoteDepartments.LoadAsync(cancellationToken);
        await context.VatOptions.LoadAsync(cancellationToken);
        await context.ServiceItems.LoadAsync(cancellationToken);

        if (quotes)
        {
            var store = context.Tenant.RequireStoreId();
            await context.ExtraTypes.LoadAsync(cancellationToken);
            await context.QuoteProducts.Where(l => l.Quote.StoreId == store).LoadAsync(cancellationToken);
            await context.QuoteServiceItems.Where(l => l.Quote.StoreId == store).LoadAsync(cancellationToken);
            await context.QuoteExtras.Where(l => l.Quote.StoreId == store).LoadAsync(cancellationToken);
            foreach (var quote in await context.Quotes.Where(q => q.StoreId == store).ToListAsync(cancellationToken))
            {
                _quotes[(quote.Number, quote.Version, quote.Revision)] = quote;
            }
        }

        if (repairs)
        {
            var store = context.Tenant.RequireStoreId();
            await context.RepairServiceItems.Where(l => l.Repair.StoreId == store).LoadAsync(cancellationToken);
            foreach (var repair in await context.Repairs.Where(r => r.StoreId == store).OrderBy(r => r.Id).ToListAsync(cancellationToken))
            {
                _repairs.TryAdd(RepairKey(repair.Client, repair.InsertedAt, repair.Description), repair);
            }
        }
    }

    private void ImportStatuses(CsvTable table, ImportFileReport result)
    {
        var columns = MapColumns<Quote>(table, [], [KindColumn, FromColumn, ToColumn], result);
        if (!Require(columns, result, KindColumn, FromColumn, ToColumn))
        {
            return;
        }

        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var mapped = 0;
        foreach (var row in table.Rows)
        {
            var (kind, from, to) = (Cell(columns, row, KindColumn).ToLowerInvariant(), Cell(columns, row, FromColumn), Cell(columns, row, ToColumn));
            if (!CheckKey(kind.Length == 0 || from.Length == 0 ? null : StatusKey(kind, from), "kind and from", row, seen, result))
            {
                continue;
            }

            IReadOnlyList<LookupBase>? statuses = kind switch
            {
                "quote" => [.. context.QuoteStatuses.Local],
                "repair" => [.. context.RepairStatuses.Local],
                _ => null,
            };
            if (statuses is null)
            {
                result.Reject(row.Line, $"kind must be quote or repair, not '{kind}'");
            }
            else if (Find(statuses, to) is not { } status)
            {
                result.Reject(row.Line, $"to: '{to}' is not a {kind} status ({Codes(statuses)})");
            }
            else
            {
                _statuses[StatusKey(kind, from)] = status.Code;
                mapped++;
            }
        }
        result.Notes.Add($"{mapped} old statuses mapped, for the files after this one");
    }

    private void ImportQuotes(CsvTable table, ImportFileReport result)
    {
        var columns = MapColumns<Quote>(table, QuoteFields,
            [NumberColumn, VersionColumn, RevisionColumn, ClientColumn, DateColumn, StatusColumn, StatusDateColumn, DepartmentColumn, VatColumn], result);
        if (!Require(columns, result, NumberColumn))
        {
            return;
        }

        var clients = context.Clients.Local.ToDictionary(c => c.Code, StringComparer.OrdinalIgnoreCase);
        // A number belongs to one client: its versions and revisions are that client's alternatives.
        var owners = _quotes.Values.GroupBy(q => q.Number).ToDictionary(g => g.Key, g => g.First().Client);
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var added = new List<Quote>();
        var confirmed = 0;

        foreach (var row in table.Rows)
        {
            if (!TryQuoteKey(columns, row, result, out var key) || !CheckKey(Display(key), "number", row, seen, result))
            {
                continue;
            }

            var existing = _quotes.GetValueOrDefault(key);
            var quote = existing ?? new Quote { Number = key.Number, Version = key.Version, Revision = key.Revision };
            var changes = Read(quote, columns, row, out var errors, []);
            var client = FindClient(columns, row, clients, existing is null ? "a new quote" : null, errors);
            if (client is not null && owners.GetValueOrDefault(key.Number) is { } owner && !ReferenceEquals(owner, client))
            {
                errors.Add($"number {key.Number} belongs to client {owner.Code}");
            }
            if (existing is null && Cell(columns, row, nameof(Quote.FinalPrice)).Length == 0)
            {
                errors.Add("final_price is required for a new quote");
            }

            var day = ReadDay(columns, row, DateColumn, "date", errors);
            if (existing is null && day is null && Cell(columns, row, DateColumn).Length == 0)
            {
                errors.Add("date is required for a new quote");
            }
            if (day is { } created && created.Date != quote.CreatedAt.Date)
            {
                changes.Add((typeof(Quote).GetProperty(nameof(Quote.CreatedAt))!, created));
            }

            ReadLookup(columns, row, DepartmentColumn, nameof(Quote.Department), context.QuoteDepartments.Local, changes, errors);
            ReadLookup(columns, row, VatColumn, nameof(Quote.Vat), context.VatOptions.Local, changes, errors);
            var status = ReadStatus(columns, row, "quote", context.QuoteStatuses.Local, errors);
            var statusDay = ReadDay(columns, row, StatusDateColumn, "status_date", errors);

            if (errors.Count > 0)
            {
                result.Reject(row.Line, string.Join("; ", errors));
                continue;
            }

            var statusChanges = status is not null && status != quote.CurrentStatus;
            if (existing?.CurrentStatus == QuoteStatusCodes.Confirmed)
            {
                if (statusChanges || Differs(quote, changes))
                {
                    result.Notes.Add($"line {row.Line}: quote {Display(key)} is confirmed here, left as it is");
                }
                result.Unchanged++;
                continue;
            }

            var changed = Apply(quote, changes);
            if (statusChanges)
            {
                quote.CurrentStatus = status!;
                quote.StatusEvents.Add(new QuoteStatusEvent
                {
                    Status = status!, OccurredAt = statusDay ?? (existing is null ? quote.CreatedAt : DateTime.UtcNow), ChangedBy = ImportedBy,
                });
                confirmed += status == QuoteStatusCodes.Confirmed ? 1 : 0;
                changed = true;
            }

            Count(existing is null, changed, result, () =>
            {
                quote.Client = client!;
                context.Quotes.Add(quote);
                _quotes[key] = quote;
                owners.TryAdd(key.Number, client!);
                added.Add(quote);
            });
        }

        // Every row is in place: the later quotes of a number hang from its first, as those made in the app.
        var firsts = _quotes.Values.GroupBy(q => q.Number).ToDictionary(g => g.Key, g => g.OrderBy(q => q.Version).ThenBy(q => q.Revision).First());
        foreach (var quote in added.Where(q => !ReferenceEquals(q, firsts[q.Number])))
        {
            quote.ParentQuote = firsts[quote.Number];
        }
        if (confirmed > 0)
        {
            result.Notes.Add($"{confirmed} confirmed: the import queues no ERP order for them");
        }
    }

    private void ImportQuoteLines(CsvTable table, ImportFileReport result)
    {
        var columns = MapColumns<Quote>(table, [],
            [NumberColumn, VersionColumn, RevisionColumn, PriceListColumn, BrandColumn, ModelColumn, ServiceItemColumn, ExtraColumn, QuantityColumn, UnitPriceColumn], result);
        if (!Require(columns, result, NumberColumn))
        {
            return;
        }

        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in table.Rows)
        {
            if (!TryQuoteKey(columns, row, result, out var key))
            {
                continue;
            }
            if (!_quotes.TryGetValue(key, out var quote))
            {
                result.Reject(row.Line, $"quote {Display(key)} does not exist: import it first, in a quotes file before this one");
                continue;
            }

            var unit = new[] { PriceListColumn, BrandColumn, ModelColumn }.Select(c => Cell(columns, row, c)).ToArray();
            var (serviceItem, extra) = (Cell(columns, row, ServiceItemColumn), Cell(columns, row, ExtraColumn));
            var isUnit = unit.Any(c => c.Length > 0);
            if ((isUnit ? 1 : 0) + (serviceItem.Length > 0 ? 1 : 0) + (extra.Length > 0 ? 1 : 0) != 1 || (isUnit && unit.Any(c => c.Length == 0)))
            {
                result.Reject(row.Line, "name one thing: price_list, brand and model, or service_item, or extra");
                continue;
            }
            if (!CheckKey($"{Display(key)}\u001f{string.Join('\u001f', unit)}\u001f{serviceItem}\u001f{extra}", "quote and item", row, seen, result)
                || !TryAmounts(columns, row, result, out var quantity, out var price))
            {
                continue;
            }
            var locked = quote.CurrentStatus == QuoteStatusCodes.Confirmed && quote.Id != 0
                ? $"line {row.Line}: quote {Display(key)} is confirmed here, left as it is"
                : null;

            if (isUnit)
            {
                var product = context.Products.Local.FirstOrDefault(p =>
                    Same(p.PriceList.Description, unit[0]) && Same(p.Brand, unit[1]) && Same(p.Model, unit[2]));
                if (product?.Category is null)
                {
                    result.Reject(row.Line, product is null
                        ? $"'{unit[1]} {unit[2]}' is not in price list '{unit[0]}'"
                        : $"'{unit[1]} {unit[2]}' has no category: say in the products file whether it is Outdoor or Indoor");
                    continue;
                }
                if (quantity is { } count && count != Math.Truncate(count))
                {
                    result.Reject(row.Line, "quantity of a unit must be a whole number");
                    continue;
                }
                var role = product.Category == ProductCategories.Outdoor ? ProductRole.ExternalUnit : ProductRole.InternalUnit;
                Line(quote.Products, l => ReferenceEquals(l.Product, product), () => new QuoteProduct { Product = product, Role = role },
                    product.Price, l => (l.Quantity, l.DiscountedPrice),
                    (l, q, p) => (l.Quantity, l.Price, l.DiscountedPrice) = ((int)q, p, p), quantity, price, locked, result);
            }
            else if (serviceItem.Length > 0)
            {
                if (FindServiceItem(serviceItem, row, result) is not { } item)
                {
                    continue;
                }
                Line(quote.ServiceItems, l => ReferenceEquals(l.ServiceItem, item), () => new QuoteServiceItem { ServiceItem = item },
                    item.Price, l => (l.Quantity, l.UnitPrice), (l, q, p) => (l.Quantity, l.UnitPrice) = (q, p), quantity, price, locked, result);
            }
            else
            {
                var type = context.ExtraTypes.Local.FirstOrDefault(t => Same(t.Code, extra)) ?? context.ExtraTypes.Local.FirstOrDefault(t => Same(t.Label, extra));
                if (type is null)
                {
                    result.Reject(row.Line, $"extra '{extra}' does not exist: add it under Settings, Catalogue, Extra types");
                    continue;
                }
                Line(quote.Extras, l => ReferenceEquals(l.ExtraType, type), () => new QuoteExtra { ExtraType = type },
                    type.DefaultPrice, l => (l.Quantity, l.UnitPrice), (l, q, p) => (l.Quantity, l.UnitPrice) = (q, p), quantity, price, locked, result);
            }
        }
    }

    private void ImportRepairs(CsvTable table, ImportFileReport result)
    {
        var columns = MapColumns<Repair>(table, RepairFields,
            [ClientColumn, DateColumn, TypeColumn, StatusColumn, StatusDateColumn, InstallationDateColumn], result);
        if (!Require(columns, result, ClientColumn, DateColumn, nameof(Repair.Description)))
        {
            return;
        }

        var clients = context.Clients.Local.ToDictionary(c => c.Code, StringComparer.OrdinalIgnoreCase);
        var closed = context.RepairStatuses.Local.Where(s => s.IsTerminal).Select(s => s.Code).ToHashSet();
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in table.Rows)
        {
            if (!TryRepairKey(columns, row, clients, result, out var client, out var day, out var key)
                || !CheckKey(key, "client, date and description", row, seen, result))
            {
                continue;
            }

            var existing = _repairs.GetValueOrDefault(key);
            var repair = existing ?? new Repair { Client = client, InsertedAt = day };
            var changes = Read(repair, columns, row, out var errors, existing is null ? [] : [nameof(Repair.Description)]);
            var type = Cell(columns, row, TypeColumn);
            if (type.Length > 0)
            {
                if (Enum.GetNames<RepairType>().FirstOrDefault(n => Same(n, type)) is { } name)
                {
                    changes.Add((typeof(Repair).GetProperty(nameof(Repair.Type))!, Enum.Parse<RepairType>(name)));
                }
                else
                {
                    errors.Add($"type must be {nameof(RepairType.Repair)} or {nameof(RepairType.Revision)}, not '{type}'");
                }
            }
            if (ReadDay(columns, row, InstallationDateColumn, "installation_date", errors) is { } installed && installed.Date != repair.InstallationDate?.Date)
            {
                changes.Add((typeof(Repair).GetProperty(nameof(Repair.InstallationDate))!, installed));
            }
            var status = ReadStatus(columns, row, "repair", context.RepairStatuses.Local, errors);
            var statusDay = ReadDay(columns, row, StatusDateColumn, "status_date", errors);

            if (errors.Count > 0)
            {
                result.Reject(row.Line, string.Join("; ", errors));
                continue;
            }

            var statusChanges = status is not null && status != repair.Status;
            if (existing is not null && closed.Contains(existing.Status))
            {
                if (statusChanges || Differs(repair, changes))
                {
                    result.Notes.Add($"line {row.Line}: repair #{repair.Id} is closed here, left as it is");
                }
                result.Unchanged++;
                continue;
            }

            var changed = Apply(repair, changes);
            if (statusChanges)
            {
                repair.Status = status!;
                repair.StatusEvents.Add(new RepairStatusEvent
                {
                    Status = status!, OccurredAt = statusDay ?? (existing is null ? repair.InsertedAt : DateTime.UtcNow), ChangedBy = ImportedBy,
                });
                changed = true;
            }

            Count(existing is null, changed, result, () =>
            {
                context.Repairs.Add(repair);
                _repairs[key] = repair;
            });
        }
    }

    private void ImportRepairLines(CsvTable table, ImportFileReport result)
    {
        var columns = MapColumns<Repair>(table, [nameof(Repair.Description)],
            [ClientColumn, DateColumn, ServiceItemColumn, QuantityColumn, UnitPriceColumn], result);
        if (!Require(columns, result, ClientColumn, DateColumn, nameof(Repair.Description), ServiceItemColumn))
        {
            return;
        }

        var clients = context.Clients.Local.ToDictionary(c => c.Code, StringComparer.OrdinalIgnoreCase);
        var closed = context.RepairStatuses.Local.Where(s => s.IsTerminal).Select(s => s.Code).ToHashSet();
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in table.Rows)
        {
            if (!TryRepairKey(columns, row, clients, result, out _, out _, out var key))
            {
                continue;
            }
            if (!_repairs.TryGetValue(key, out var repair))
            {
                result.Reject(row.Line, "the repair does not exist: import it first, in a repairs file before this one");
                continue;
            }
            var name = Cell(columns, row, ServiceItemColumn);
            if (!CheckKey(name.Length == 0 ? null : $"{key}\u001f{name}", "repair and service_item", row, seen, result)
                || !TryAmounts(columns, row, result, out var quantity, out var price)
                || FindServiceItem(name, row, result) is not { } item)
            {
                continue;
            }
            var locked = repair.Id != 0 && closed.Contains(repair.Status)
                ? $"line {row.Line}: repair #{repair.Id} is closed here, left as it is"
                : null;

            Line(repair.ServiceItems, l => ReferenceEquals(l.ServiceItem, item), () => new RepairServiceItem { ServiceItem = item },
                item.Price, l => (l.Quantity, l.UnitPrice), (l, q, p) => (l.Quantity, l.UnitPrice) = (q, p), quantity, price, locked, result);
        }
    }

    /// <summary>
    /// Adds a line or updates the one for the same item. A quantity or price left empty keeps the line's
    /// own; on a new line they are one and the catalogue's price. A change to a locked record becomes the
    /// note <paramref name="locked"/>.
    /// </summary>
    private static void Line<T>(
        ICollection<T> lines, Func<T, bool> isSameItem, Func<T> create, decimal cataloguePrice, Func<T, (decimal Quantity, decimal Price)> get,
        Action<T, decimal, decimal> set, decimal? quantity, decimal? price, string? locked, ImportFileReport result) where T : class
    {
        var existing = lines.FirstOrDefault(isSameItem);
        var line = existing ?? create();
        var before = existing is null ? (Quantity: 1m, Price: cataloguePrice) : get(existing);
        var after = (Quantity: quantity ?? before.Quantity, Price: price ?? before.Price);
        var changes = existing is null || after != before;
        if (changes && locked is not null)
        {
            result.Notes.Add(locked);
            result.Unchanged++;
            return;
        }
        if (changes)
        {
            set(line, after.Quantity, after.Price);
        }
        Count(existing is null, after != before, result, () => lines.Add(line));
    }

    private ServiceItem? FindServiceItem(string text, CsvRow row, ImportFileReport result)
    {
        var item = context.ServiceItems.Local.FirstOrDefault(s => Same(s.Code, text)) ?? context.ServiceItems.Local.FirstOrDefault(s => Same(s.Name, text));
        if (item is null)
        {
            result.Reject(row.Line, $"service item '{text}' does not exist: add it under Settings, Catalogue, Service items");
        }
        return item;
    }

    private static Client? FindClient(Columns columns, CsvRow row, Dictionary<string, Client> clients, string? requiredFor, List<string> errors)
    {
        var code = Cell(columns, row, ClientColumn);
        if (code.Length == 0)
        {
            if (requiredFor is not null)
            {
                errors.Add($"client is required for {requiredFor}");
            }
            return null;
        }
        if (!clients.TryGetValue(code, out var client))
        {
            errors.Add($"client '{code}' does not exist: import it first, in a clients file before this one");
        }
        return client;
    }

    /// <summary>
    /// The number, version and revision a row names: <c>12</c>, <c>12/2</c> or <c>12/2.1</c> in
    /// <c>number</c>, or the parts in <c>version</c> and <c>revision</c>. Version 1, revision 0 unless said.
    /// </summary>
    private static bool TryQuoteKey(Columns columns, CsvRow row, ImportFileReport result, out (int Number, int Version, int Revision) key)
    {
        key = default;
        var match = QuoteNumber().Match(Cell(columns, row, NumberColumn));
        var version = Cell(columns, row, VersionColumn) is { Length: > 0 } v ? v : match.Groups[2].Value;
        var revision = Cell(columns, row, RevisionColumn) is { Length: > 0 } r ? r : match.Groups[3].Value;
        if (!match.Success
            || !TryPart(match.Groups[1].Value, 0, 1, out var number)
            || !TryPart(version, 1, 1, out var versionNumber)
            || !TryPart(revision, 0, 0, out var revisionNumber))
        {
            result.Reject(row.Line, $"number '{Cell(columns, row, NumberColumn)}' is not a quote number such as 12, 12/2 or 12/2.1 (version from 1, revision from 0)");
            return false;
        }
        key = (number, versionNumber, revisionNumber);
        return true;

        static bool TryPart(string text, int fallback, int min, out int value)
        {
            value = fallback;
            return text.Length == 0 ? fallback >= min : int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= min;
        }
    }

    private static bool TryRepairKey(
        Columns columns, CsvRow row, Dictionary<string, Client> clients, ImportFileReport result, out Client client, out DateTime day, out string key)
    {
        var errors = new List<string>();
        var found = FindClient(columns, row, clients, "a repair", errors);
        var date = ReadDay(columns, row, DateColumn, "date", errors);
        var description = Cell(columns, row, nameof(Repair.Description));
        if (date is null && Cell(columns, row, DateColumn).Length == 0)
        {
            errors.Add("date is required for a repair");
        }
        if (description.Length == 0)
        {
            errors.Add("description is required for a repair");
        }

        (client, day, key) = (found!, date ?? default, string.Empty);
        if (errors.Count > 0)
        {
            result.Reject(row.Line, string.Join("; ", errors));
            return false;
        }
        key = RepairKey(client, day, description);
        return true;
    }

    /// <summary>A repair has no number of its own: the client, the day and what was reported tell it apart.</summary>
    private static string RepairKey(Client client, DateTime day, string description) =>
        $"{client.Code}\u001f{day:yyyyMMdd}\u001f{description.Trim()}";

    private static bool TryAmounts(Columns columns, CsvRow row, ImportFileReport result, out decimal? quantity, out decimal? price)
    {
        (quantity, price) = (null, null);
        var (quantityText, priceText) = (Cell(columns, row, QuantityColumn), Cell(columns, row, UnitPriceColumn));
        if (quantityText.Length > 0)
        {
            if (!TryDecimal(quantityText, out var number) || number <= 0)
            {
                result.Reject(row.Line, $"quantity: '{quantityText}' is not a number above zero");
                return false;
            }
            quantity = number;
        }
        if (priceText.Length > 0)
        {
            if (!TryDecimal(priceText, out var number))
            {
                result.Reject(row.Line, $"unit_price: '{priceText}' is not a number");
                return false;
            }
            price = number;
        }
        return true;
    }

    /// <summary>
    /// A calendar day as the moment a record keeps: noon UTC, which is the same day in every time zone
    /// a screen may show it in.
    /// </summary>
    private static DateTime? ReadDay(Columns columns, CsvRow row, string column, string label, List<string> errors)
    {
        var raw = Cell(columns, row, column);
        if (raw.Length == 0)
        {
            return null;
        }
        // An export often adds a time (2026-05-04 00:00:00, 2026-05-04T00:00:00): only the day counts.
        if (DateTime.TryParseExact(raw.Split(' ', 'T')[0], DayFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            return DateTime.SpecifyKind(day.Date.AddHours(12), DateTimeKind.Utc);
        }
        errors.Add($"{label}: '{raw}' is not a day such as 2026-05-31 or 31/05/2026");
        return null;
    }

    private static void ReadLookup<T>(
        Columns columns, CsvRow row, string column, string property, IEnumerable<T> rows, List<(System.Reflection.PropertyInfo, object?)> changes, List<string> errors)
        where T : LookupBase
    {
        var text = Cell(columns, row, column);
        if (text.Length == 0)
        {
            return;
        }
        if (Find(rows, text) is { } found)
        {
            changes.Add((typeof(Quote).GetProperty(property)!, found.Code));
        }
        else
        {
            errors.Add($"{column}: '{text}' is not one of {Codes(rows)}");
        }
    }

    /// <summary>A status by the statuses file's mapping, else by its code or label; null when the cell is empty.</summary>
    private string? ReadStatus(Columns columns, CsvRow row, string kind, IEnumerable<LookupBase> statuses, List<string> errors)
    {
        var text = Cell(columns, row, StatusColumn);
        if (text.Length == 0)
        {
            return null;
        }
        var code = _statuses.GetValueOrDefault(StatusKey(kind, text)) ?? Find(statuses, text)?.Code;
        if (code is null)
        {
            errors.Add($"status: '{text}' is not one of {Codes(statuses)}: map it in a statuses file before this one");
        }
        return code;
    }

    private static T? Find<T>(IEnumerable<T> rows, string text) where T : LookupBase
    {
        var active = rows.Where(r => r.Active).ToList();
        return active.FirstOrDefault(r => Same(r.Code, text)) ?? active.FirstOrDefault(r => Same(r.Label, text));
    }

    private static string Codes(IEnumerable<LookupBase> rows) =>
        string.Join(", ", rows.Where(r => r.Active).OrderBy(r => r.SortOrder).ThenBy(r => r.Code, StringComparer.Ordinal).Select(r => r.Code));

    private static string StatusKey(string kind, string text) => $"{kind}\u001f{text}";

    private static string Display((int Number, int Version, int Revision) key) =>
        Application.Dtos.QuoteMappingExtensions.DisplayNumber(key.Number, key.Version, key.Revision);

    private static bool Same(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>A cell by its column's name (a special column or a field), empty when the file has none.</summary>
    private static string Cell(Columns columns, CsvRow row, string column) =>
        columns.Specials.TryGetValue(column, out var special) ? row[special]
        : columns.Fields.TryGetValue(column, out var field) ? row[field]
        : string.Empty;

    private static bool Differs(object entity, List<(System.Reflection.PropertyInfo Property, object? Value)> changes) =>
        changes.Any(c => !Equals(c.Property.GetValue(entity), c.Value));

    [GeneratedRegex(@"^(\d+)(?:/(\d+)(?:\.(\d+))?)?$")]
    private static partial Regex QuoteNumber();
}
