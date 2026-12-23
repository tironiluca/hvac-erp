using System.Text;
using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Scheduling;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;
using HvacErp.Infrastructure.Tenancy;

namespace HvacErp.Application.Tests.Scheduling;

/// <summary>An installer's appointments as their phone's calendar reads them: the file, whose it is, and who may read it.</summary>
public class CalendarFeedTests
{
    private static readonly DateTime Now = new(2027, 3, 10, 9, 30, 0, DateTimeKind.Utc);
    private static readonly DateTime Today = Now.Date;

    private readonly string _database = $"calendar-feed-{Guid.NewGuid():N}";
    private readonly Installer _anna = new() { Name = "Anna" }, _bruno = new() { Name = "Bruno" };
    private readonly Quote _quote;

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    public CalendarFeedTests()
    {
        using var db = Db();
        TestDb.EnsureTenant(db, name: "Acme");
        var client = TestDb.AddClient(db, name: "Rossi, Mario");
        (client.Address, client.Phone, client.City) = ("Via Roma 1", "555 0100", "Milano");
        _quote = new Quote { Client = client, Number = 12, CurrentStatus = QuoteStatusCodes.Confirmed, InstallationAddress = "Via Verdi 2", InstallationCity = "Como" };
        db.AddRange(_quote, _anna, _bruno);
        db.SaveChanges();
    }

    private AppDbContext Db(ITenantContext? tenant = null) => TestDb.Create(tenant, _database, new FakeCurrentUser("admin@example.com"));

    private async Task<string> KeyOf(Installer installer)
    {
        await using var db = Db();
        return (await new CalendarFeedService(db, new Clock()).CreateAsync(installer.Id)).Key;
    }

    // As a phone asks: nobody signed in, no tenant.
    private async Task<string?> Read(string key, string? language = null)
    {
        await using var db = Db(FixedTenantContext.None);
        return (await new CalendarFeedService(db, new Clock()).ReadAsync(key, language))?.Replace("\r\n ", "");
    }

    private async Task Plan(Appointment appointment, params Installer[] people)
    {
        await using var db = Db();
        foreach (var person in people)
        {
            appointment.Installers.Add(new AppointmentInstaller { InstallerId = person.Id });
        }
        db.Add(appointment);
        await db.SaveChangesAsync();
    }

    private ScheduledInstallation Job(DateTime day, string slot = DaySlotCodes.Morning, int? halfDays = null) =>
        new() { QuoteId = _quote.Id, StoreId = _quote.StoreId, Date = day, Slot = slot, HalfDays = halfDays, Notes = "Gate code 1234" };

    [Fact]
    public async Task The_owner_reads_their_own_appointments_and_nothing_private_beside_them()
    {
        var repair = new Repair { ClientId = _quote.ClientId, StoreId = _quote.StoreId };
        await using (var db = Db())
        {
            db.Add(repair);
            await db.SaveChangesAsync();
        }
        await Plan(Job(Today.AddDays(2)), _anna, _bruno);
        await Plan(new RepairScheduleEntry { RepairId = repair.Id, StoreId = _quote.StoreId, Date = Today }, _anna);
        await Plan(new TimeBlock { StoreId = _quote.StoreId, Date = Today.AddDays(1), Slot = DaySlotCodes.Afternoon, Notes = "Van service" }, _anna);
        await Plan(Job(Today.AddDays(3)), _bruno);
        await Plan(Job(Today.AddDays(-32)), _anna);
        await Plan(Job(Today.AddDays(366)), _anna);
        var refused = Job(Today.AddDays(4));
        refused.Reach(AppointmentStatusCodes.NotDone, "Nobody home", Now);
        await Plan(refused, _anna);

        var file = (await Read(await KeyOf(_anna)))!;

        Assert.StartsWith("BEGIN:VCALENDAR\r\nVERSION:2.0\r\n", file);
        Assert.EndsWith("END:VCALENDAR\r\n", file);
        Assert.Contains("X-WR-CALNAME:Acme · Anna\r\n", file);
        Assert.Equal(
            [$"SUMMARY:Repair #{repair.Id}: Rossi\\, Mario", "SUMMARY:Reserved: Van service (afternoon)", "SUMMARY:Installation 12/1: Rossi\\, Mario (morning)"],
            Lines(file, "SUMMARY"));
        Assert.Equal(["LOCATION:Via Roma 1\\, Milano", "LOCATION:Via Verdi 2\\, Como"], Lines(file, "LOCATION"));
        Assert.Equal(["DESCRIPTION:With: Bruno"], Lines(file, "DESCRIPTION"));
        Assert.DoesNotContain("1234", file);
        Assert.DoesNotContain("555", file);

        Assert.Contains("SUMMARY:Installazione 12/1: Rossi\\, Mario (mattina)\r\n", await Read(await KeyOf(_anna), "it"));
    }

    [Fact]
    public async Task A_key_works_until_it_is_replaced_or_removed_or_its_owner_leaves()
    {
        var first = await KeyOf(_anna);
        Assert.NotNull(await Read(first));
        Assert.Null(await Read(first + "x"));
        Assert.Null(await Read(new string('A', first.Length)));

        var second = await KeyOf(_anna);
        Assert.Null(await Read(first));
        await using (var db = Db())
        {
            var stored = await db.Installers.SingleAsync(i => i.Id == _anna.Id);
            Assert.NotEqual(second, stored.CalendarFeedHash);
            Assert.Equal(Now, stored.CalendarFeedCreatedAt);
            // The audit log says that it changed, not to what.
            Assert.DoesNotContain(stored.CalendarFeedHash!, string.Join("\n", (await db.AuditEntries.ToListAsync()).Select(a => a.Changes)));

            stored.Active = false;
            await db.SaveChangesAsync();
            Assert.Null(await Read(second));
            await Assert.ThrowsAsync<BusinessRuleException>(() => KeyOf(_anna));
            stored.Active = true;
            await db.SaveChangesAsync();
            Assert.NotNull(await Read(second));

            (await db.Tenants.SingleAsync()).IsActive = false;
            await db.SaveChangesAsync();
            Assert.Null(await Read(second));
            (await db.Tenants.SingleAsync()).IsActive = true;
            await db.SaveChangesAsync();
        }

        await using (var db = Db())
        {
            await new CalendarFeedService(db, new Clock()).RemoveAsync(_anna.Id);
        }
        Assert.Null(await Read(second));
    }

    [Fact]
    public async Task Another_company_cannot_make_or_remove_an_address()
    {
        await using var other = Db(FixedTenantContext.For(2, 2));
        var sut = new CalendarFeedService(other, new Clock());
        await Assert.ThrowsAsync<NotFoundException>(() => sut.CreateAsync(_anna.Id));
        await Assert.ThrowsAsync<NotFoundException>(() => sut.RemoveAsync(_anna.Id));
    }

    [Theory]
    [InlineData(DaySlotCodes.Morning, null, "20270311", " (morning)")]
    [InlineData(DaySlotCodes.FullDay, null, "20270311", "")]
    [InlineData(null, null, "20270311", "")]
    [InlineData(DaySlotCodes.FullDay, 4, "20270312", "")]
    [InlineData(DaySlotCodes.FullDay, 3, "20270312", " (until noon of the last day)")]
    [InlineData(DaySlotCodes.Afternoon, 3, "20270312", " (from the afternoon)")]
    [InlineData(DaySlotCodes.Afternoon, 2, "20270312", " (from the afternoon\\, until noon of the last day)")]
    public void An_event_takes_whole_days_and_says_what_part_of_them(string? slot, int? halfDays, string end, string when)
    {
        var file = CalendarFeed.Write("A", [new(7, AppointmentTypeCodes.Repair, new PlannedTime(Today, slot, halfDays), "#1", "C", "", [], null)], "de", Now);

        Assert.Contains($"UID:appointment-7@hvac-erp\r\nDTSTAMP:20270310T093000Z\r\nDTSTART;VALUE=DATE:20270310\r\nDTEND;VALUE=DATE:{end}\r\nSUMMARY:Repair #1: C{when}\r\nEND:VEVENT\r\n", file);
    }

    [Fact]
    public void What_people_typed_stays_text_and_long_lines_are_folded_between_characters()
    {
        var title = "a;b\\c\r\nEND:VCALENDAR\n" + string.Concat(Enumerable.Repeat("è😀", 40));
        var file = CalendarFeed.Write("A", [new(1, AppointmentTypeCodes.Block, new PlannedTime(Today, null, null), null, title, null, [], null)], null, Now);

        Assert.All(file.Split("\r\n"), line => Assert.InRange(Encoding.UTF8.GetByteCount(line), 0, 75));
        Assert.DoesNotContain('\uFFFD', Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(file)));
        Assert.Contains("SUMMARY:Reserved: a\\;b\\\\c\\nEND:VCALENDAR\\n" + string.Concat(Enumerable.Repeat("è😀", 40)) + "\r\n", file.Replace("\r\n ", ""));
    }

    private static IEnumerable<string> Lines(string file, string property) => file.Split("\r\n").Where(l => l.StartsWith(property + ":"));
}
