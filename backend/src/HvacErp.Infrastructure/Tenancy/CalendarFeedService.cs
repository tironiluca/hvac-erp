using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Application.Scheduling;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Infrastructure.Tenancy;

/// <summary>
/// Default <see cref="ICalendarFeedService"/>. A phone that reads a feed has no sign-in and so no tenant: the key alone
/// says whose it is. That read is therefore made outside any tenant, and only for the installer the key belongs to.
/// </summary>
public class CalendarFeedService(AppDbContext context, TimeProvider clock) : ICalendarFeedService
{
    private const int KeyBytes = 32, DaysBack = 31, DaysAhead = 366;

    /// <inheritdoc />
    public async Task<CalendarFeedKeyDto> CreateAsync(int installerId, CancellationToken cancellationToken = default)
    {
        var installer = await FindAsync(installerId, cancellationToken);
        if (!installer.Active)
        {
            throw new BusinessRuleException($"{installer.Name} is retired.");
        }

        var key = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(KeyBytes));
        var now = clock.GetUtcNow().UtcDateTime;
        (installer.CalendarFeedHash, installer.CalendarFeedCreatedAt) = (Hash(key), now);
        await context.SaveChangesAsync(cancellationToken);
        return new CalendarFeedKeyDto(key, now);
    }

    /// <inheritdoc />
    public async Task RemoveAsync(int installerId, CancellationToken cancellationToken = default)
    {
        var installer = await FindAsync(installerId, cancellationToken);
        (installer.CalendarFeedHash, installer.CalendarFeedCreatedAt) = (null, null);
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<string?> ReadAsync(string key, string? language, CancellationToken cancellationToken = default)
    {
        if (key.Length != Base64Url.GetEncodedLength(KeyBytes))
        {
            return null;
        }

        using var system = context.AsSystem();
        var hash = Hash(key);
        var owner = await context.Installers.AsNoTracking()
            .Where(i => i.CalendarFeedHash == hash && i.Active)
            .Join(context.Tenants.Where(t => t.IsActive), i => i.TenantId, t => t.Id, (i, t) => new { i.Id, i.Name, Company = t.Name })
            .SingleOrDefaultAsync(cancellationToken);
        if (owner is null)
        {
            return null;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var appointments = await context.Appointments.AsNoTracking()
            .TakingDays(now.Date.AddDays(-DaysBack), now.Date.AddDays(DaysAhead))
            .Where(a => a.Status != AppointmentStatusCodes.NotDone && a.Installers.Any(i => i.InstallerId == owner.Id))
            .OrderBy(a => a.Date).ThenBy(a => a.Id)
            .Select(a => new
            {
                a.Id, a.Date, a.Slot, a.HalfDays, a.UpdatedAt,
                Notes = a is TimeBlock ? a.Notes : null,
                // The client's street only when the quote says nothing of the place: never with the city of another.
                Quote = a is ScheduledInstallation
                    ? new
                    {
                        ((ScheduledInstallation)a).Quote.Number, ((ScheduledInstallation)a).Quote.Version, ((ScheduledInstallation)a).Quote.Revision,
                        Client = ((ScheduledInstallation)a).Quote.Client.FullName,
                        Address = ((ScheduledInstallation)a).Quote.InstallationAddress
                            ?? (((ScheduledInstallation)a).Quote.InstallationCity == null ? ((ScheduledInstallation)a).Quote.Client.Address : null),
                        City = ((ScheduledInstallation)a).Quote.InstallationCity ?? ((ScheduledInstallation)a).Quote.Client.City,
                    }
                    : null,
                Repair = a is RepairScheduleEntry
                    ? new
                    {
                        Id = ((RepairScheduleEntry)a).RepairId,
                        Client = ((RepairScheduleEntry)a).Repair.Client.FullName,
                        Address = ((RepairScheduleEntry)a).Repair.Quote!.InstallationAddress
                            ?? (((RepairScheduleEntry)a).Repair.Quote!.InstallationCity == null ? ((RepairScheduleEntry)a).Repair.Client.Address : null),
                        City = ((RepairScheduleEntry)a).Repair.Quote!.InstallationCity ?? ((RepairScheduleEntry)a).Repair.Client.City,
                    }
                    : null,
                Others = a.Installers.Where(i => i.InstallerId != owner.Id).OrderBy(i => i.Installer.Name).Select(i => i.Installer.Name).ToList(),
            })
            .ToListAsync(cancellationToken);

        static string Place(string? address, string? city) => string.Join(", ", new[] { address, city }.Where(p => !string.IsNullOrWhiteSpace(p)));
        return CalendarFeed.Write(
            $"{owner.Company} · {owner.Name}",
            appointments.Select(a =>
            {
                var time = new PlannedTime(a.Date, a.Slot, a.HalfDays);
                return a.Quote is { } q
                        ? new FeedAppointment(a.Id, AppointmentTypeCodes.Installation, time, QuoteMappingExtensions.DisplayNumber(q.Number, q.Version, q.Revision), q.Client, Place(q.Address, q.City), a.Others, a.UpdatedAt)
                    : a.Repair is { } r
                        ? new FeedAppointment(a.Id, AppointmentTypeCodes.Repair, time, $"#{r.Id}", r.Client, Place(r.Address, r.City), a.Others, a.UpdatedAt)
                        : new FeedAppointment(a.Id, AppointmentTypeCodes.Block, time, null, a.Notes, null, a.Others, a.UpdatedAt);
            }),
            language, now);
    }

    private async Task<Installer> FindAsync(int id, CancellationToken cancellationToken) =>
        await context.Installers.FirstOrDefaultAsync(i => i.Id == id, cancellationToken) ?? throw new NotFoundException(nameof(Installer), id);

    /// <summary>What is kept of a key. It is 256 random bits, so nothing slower than a plain hash is needed.</summary>
    private static string Hash(string key) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
}
