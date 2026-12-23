using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>The company says how long its work takes; a quote then says how long its installation does.</summary>
public class InstallationTimesServiceTests
{
    private static readonly InstallationTimesDto Times = new(
        OutdoorUnitHours: 2, IndoorUnitHours: 3, PreparedIndoorUnitHours: 1.5m, AirOutletHours: 0.5m, HoursPerDay: 8);

    private readonly AppDbContext _db = TestDb.Create();
    private readonly InstallationTimesService _sut;
    private readonly Client _client;

    public InstallationTimesServiceTests()
    {
        _client = TestDb.AddClient(_db);
        _sut = new InstallationTimesService(_db, new FakeCurrentUser("admin@example.com"));
    }

    private Quote AddQuote(int outdoor = 0, int indoor = 0, bool prepared = false, int[]? outlets = null, params (decimal Quantity, decimal Hours)[] extras)
    {
        var quote = new Quote { Client = _client, Number = 1, CurrentStatus = QuoteStatusCodes.Confirmed, Predisposed = prepared };
        var product = new Product { Brand = "Acme", Model = "A1", PriceList = new ProductPriceList { Description = "Retail" } };
        if (outdoor > 0) quote.Products.Add(new QuoteProduct { Product = product, Role = ProductRole.ExternalUnit, Quantity = outdoor });
        if (indoor > 0) quote.Products.Add(new QuoteProduct { Product = product, Role = ProductRole.InternalUnit, Quantity = indoor });
        if (outlets is not null)
        {
            quote.DuctedUnits.Add(new DuctedUnit
            {
                Outlets = outlets.Select((vents, i) => new DuctedUnitOutlet { Position = i + 1, VentCount = vents }).ToList(),
            });
        }
        foreach (var (quantity, hours) in extras)
        {
            quote.Extras.Add(new QuoteExtra { Quantity = quantity, ExtraType = new ExtraType { Code = $"X{hours}", Label = "Extra", InstallationHours = hours } });
        }
        _db.Quotes.Add(quote);
        _db.SaveChanges();
        return quote;
    }

    [Fact]
    public async Task The_units_the_outlets_and_the_extras_each_take_their_hours()
    {
        await _sut.UpdateAsync(Times);
        var quote = AddQuote(outdoor: 1, indoor: 3, outlets: [4, 2], extras: [(6, 0.25m), (1, 2)]);

        // 2 + 3×3 + 6×0.5 + 6×0.25 + 2 = 17.5 hours, of 4 in half a day.
        Assert.Equal(new InstallationEstimateDto(17.5m, 5), await _sut.EstimateAsync(quote.Id));
    }

    [Fact]
    public async Task An_indoor_unit_on_a_prepared_system_takes_its_own_hours_if_there_are_any()
    {
        await _sut.UpdateAsync(Times);
        var quote = AddQuote(outdoor: 1, indoor: 2, prepared: true);
        Assert.Equal(new InstallationEstimateDto(5, 2), await _sut.EstimateAsync(quote.Id));

        await _sut.UpdateAsync(Times with { PreparedIndoorUnitHours = null });
        Assert.Equal(new InstallationEstimateDto(8, 2), await _sut.EstimateAsync(quote.Id));

        await _sut.UpdateAsync(Times with { PreparedIndoorUnitHours = 0 });
        Assert.Equal(new InstallationEstimateDto(2, 1), await _sut.EstimateAsync(quote.Id));
    }

    [Theory]
    [InlineData(1, 8, 1)] // 2 hours: never less than half a day
    [InlineData(2, 8, 1)] // 4 hours: exactly one
    [InlineData(3, 8, 2)] // 6 hours: a begun one counts
    [InlineData(3, 6, 2)] // 6 hours of a shorter day: two halves of 3
    [InlineData(4, 7.5, 3)]
    [InlineData(500, 0.01, 28)] // the longest one appointment may be
    public async Task A_begun_half_day_counts_whole(int outdoorUnits, double hoursPerDay, int halfDays)
    {
        await _sut.UpdateAsync(Times with { HoursPerDay = (decimal)hoursPerDay });

        Assert.Equal(halfDays, (await _sut.EstimateAsync(AddQuote(outdoor: outdoorUnits).Id)).HalfDays);
    }

    [Fact]
    public async Task There_is_no_estimate_until_the_company_says_how_long_a_unit_takes()
    {
        var quote = AddQuote(outdoor: 1, indoor: 1, extras: (1, 2));
        var none = new InstallationEstimateDto(null, null);
        Assert.Equal(new InstallationTimesDto(0, 0, null, 0, 8), await _sut.GetAsync());
        Assert.Equal(none, await _sut.EstimateAsync(quote.Id));

        // The extras and outlets alone would promise a short job.
        await _sut.UpdateAsync(Times with { OutdoorUnitHours = 0, IndoorUnitHours = 0 });
        Assert.Equal(none, await _sut.EstimateAsync(quote.Id));

        await _sut.UpdateAsync(Times);
        Assert.Equal(new InstallationEstimateDto(7, 2), await _sut.EstimateAsync(quote.Id));
        Assert.Equal(none, await _sut.EstimateAsync(AddQuote().Id)); // nothing to install
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.EstimateAsync(987));
    }

    [Fact]
    public async Task The_hours_are_kept_once_and_in_reason()
    {
        await _sut.UpdateAsync(Times);
        Assert.Equal(Times with { AirOutletHours = 1.25m }, await _sut.UpdateAsync(Times with { AirOutletHours = 1.25m }));
        var stored = Assert.Single(_db.InstallationTimes);
        Assert.Equal((1.25m, "admin@example.com"), (stored.AirOutletHours, stored.UpdatedBy));

        foreach (var wrong in new[]
                 {
                     Times with { OutdoorUnitHours = -1 }, Times with { IndoorUnitHours = 100.5m }, Times with { AirOutletHours = 0.125m },
                     Times with { PreparedIndoorUnitHours = -1 }, Times with { HoursPerDay = 0 }, Times with { HoursPerDay = 24.5m },
                 })
        {
            await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.UpdateAsync(wrong));
        }
    }

    [Fact]
    public async Task The_jobs_to_plan_say_how_long_each_installation_takes()
    {
        await _sut.UpdateAsync(Times);
        AddQuote(outdoor: 1, indoor: 3);
        _db.Repairs.Add(new Repair { ClientId = _client.Id, Description = "Leak" });
        await _db.SaveChangesAsync();

        var jobs = (await TestDb.CalendarOf(_db).ListUnscheduledAsync(new UnscheduledJobQuery())).Items;
        Assert.Equal([(AppointmentTypeCodes.Installation, 3), (AppointmentTypeCodes.Repair, (int?)null)],
            jobs.OrderBy(j => j.Type).Select(j => (j.Type, j.EstimatedHalfDays)));
    }
}
