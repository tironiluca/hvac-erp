using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Scheduling;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>The installation list on the paging contract, and the calendar's bounded window.</summary>
public class InstallationListTests
{
    // Installation dates are calendar days at midnight UTC.
    private static DateTime On(int day) => new(2026, 12, day, 0, 0, 0, DateTimeKind.Utc);

    private readonly AppDbContext _db = TestDb.Create();
    private readonly InstallationService _sut;
    private readonly Client _rossi;
    private readonly Client _bianchi;
    private readonly Installer _luigi;
    private readonly Installer _anna;

    public InstallationListTests()
    {
        _rossi = TestDb.AddClient(_db, "CP0001", "Rossi Impianti");
        _bianchi = TestDb.AddClient(_db, "CP0002", "Bianchi Srl");
        _luigi = new Installer { Name = "Luigi", Crew = 1 };
        _anna = new Installer { Name = "Anna", Crew = 2 };
        _db.Installers.AddRange(_luigi, _anna);
        _db.SaveChanges();
        _sut = new InstallationService(_db, new FakeCurrentUser(), new RecordingCalendarNotifier());
    }

    private ScheduledInstallation Add(Client client, int number, int day, bool report = false, params Installer[] crew)
    {
        var quote = new Quote { ClientId = client.Id, Number = number, Version = 1, CurrentStatus = QuoteStatusCodes.Confirmed };
        var installation = new ScheduledInstallation
        {
            Quote = quote, Date = On(day), Slot = DaySlotCodes.Morning, ReportPdfPath = report ? $"installations/{number}.pdf" : null,
        };
        foreach (var installer in crew)
        {
            installation.Installers.Add(new AppointmentInstaller { InstallerId = installer.Id });
        }
        _db.ScheduledInstallations.Add(installation);
        _db.SaveChanges();
        return installation;
    }

    private async Task<List<string>> Numbers(InstallationListQuery query) =>
        (await _sut.ListAsync(query)).Items.Select(i => i.QuoteNumber).ToList();

    [Fact]
    public async Task Lists_the_latest_date_first_with_the_quote_number_client_and_crew()
    {
        Add(_rossi, 10, day: 3);
        Add(_bianchi, 11, day: 9, report: true, _luigi, _anna);
        Add(_rossi, 12, day: 5);

        var page = await _sut.ListAsync(new InstallationListQuery());

        Assert.Equal(["11/1", "12/1", "10/1"], page.Items.Select(i => i.QuoteNumber));
        var first = page.Items[0];
        Assert.Equal(("Bianchi Srl", "Milano", On(9), true), (first.ClientName, first.City, first.Date, first.HasReportPdf));
        Assert.Equal(["Anna", "Luigi"], first.Installers.Select(i => i.Name));
    }

    [Theory]
    [InlineData("date", "10/1,12/1,11/1")]
    [InlineData("client", "11/1,10/1,12/1")]
    [InlineData("client:desc", "10/1,12/1,11/1")]
    public async Task Sorts_by_date_or_client(string sort, string expected)
    {
        Add(_rossi, 10, day: 3);
        Add(_bianchi, 11, day: 9);
        Add(_rossi, 12, day: 5);

        Assert.Equal(expected, string.Join(",", await Numbers(new InstallationListQuery { Sort = sort })));
    }

    [Fact]
    public async Task Searches_the_client_or_the_quote_number_and_filters_by_days_and_work_order()
    {
        Add(_rossi, 10, day: 3, report: true);
        Add(_bianchi, 11, day: 9);
        Add(_rossi, 12, day: 5);

        Assert.Equal(["12/1", "10/1"], await Numbers(new InstallationListQuery { Search = "rossi" }));
        Assert.Equal(["11/1"], await Numbers(new InstallationListQuery { Search = "11" }));
        Assert.Equal(["12/1", "10/1"], await Numbers(new InstallationListQuery { From = new DateOnly(2026, 12, 3), To = new DateOnly(2026, 12, 5) }));
        Assert.Equal(["11/1"], await Numbers(new InstallationListQuery { From = new DateOnly(2026, 12, 6) }));
        Assert.Equal(["10/1"], await Numbers(new InstallationListQuery { HasReportPdf = true }));
        Assert.Equal(["11/1", "12/1"], await Numbers(new InstallationListQuery { HasReportPdf = false }));
    }

    [Fact]
    public async Task Refuses_a_field_the_list_does_not_sort_by()
    {
        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.ListAsync(new InstallationListQuery { Sort = "slot" }));

        Assert.Equal("Cannot sort by 'slot'. Sortable fields: client, date, store.", error.Message);
    }

    [Fact]
    public async Task The_calendar_loads_its_window_inclusive_with_what_it_edits()
    {
        Add(_rossi, 10, day: 3, false, _luigi);
        Add(_bianchi, 11, day: 9);
        Add(_rossi, 12, day: 5);

        var window = await _sut.GetCalendarAsync(On(3), On(5));

        Assert.Equal(["10/1", "12/1"], window.Select(i => i.QuoteNumber));
        Assert.Equal("Luigi", Assert.Single(window[0].Installers).Name);
        Assert.False(string.IsNullOrEmpty(window[0].RowVersion));
    }

    [Fact]
    public async Task The_calendar_window_runs_forwards_and_is_at_most_93_days()
    {
        await _sut.GetCalendarAsync(On(1), On(1).AddDays(CalendarAppointments.MaxDays));

        var reversed = await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.GetCalendarAsync(On(5), On(3)));
        var tooLong = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _sut.GetCalendarAsync(On(1), On(1).AddDays(CalendarAppointments.MaxDays + 1)));

        Assert.Contains("ends before it starts", reversed.Message);
        Assert.Contains("at most 93 days", tooLong.Message);
    }
}
