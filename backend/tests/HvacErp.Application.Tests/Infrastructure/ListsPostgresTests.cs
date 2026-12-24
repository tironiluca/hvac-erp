using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Infrastructure;

/// <summary>
/// The quote, repair and installation lists on a real Postgres: every sort (the status order read from
/// the lookup table, a repair's total summed from its lines), the search, the filters and the projections
/// translate to SQL, and the totals count the caller's company only; the store column and filter for a
/// member of two stores, which never reach a store outside theirs; an incentive scheme's quote count,
/// over every store of its company; the product list; the F-Gas register and its totals. Runs only when <c>POSTGRES_TEST_CONNECTION</c> is set.
/// </summary>
public class ListsPostgresTests
{
    private const int Rows = 60;
    private const int OtherTenantId = 2;
    private const int OtherStoreId = 2;
    private const int BranchId = 3;
    private static readonly DateTime Start = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly string? Server = Environment.GetEnvironmentVariable("POSTGRES_TEST_CONNECTION");
    private static readonly string[] QuoteStatuses =
        [QuoteStatusCodes.Draft, QuoteStatusCodes.SurveyDone, QuoteStatusCodes.Recalled, QuoteStatusCodes.Confirmed];

    private static AppDbContext Open(string database, ITenantContext? tenant = null) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql($"{Server};Database={database}")
            .UseSnakeCaseNamingConvention()
            .Options, tenant ?? TestDb.DefaultTenant);

    /// <summary>Installers of one store and of every store: the store's filter and order, translated to SQL.</summary>
    private static async Task InstallersAsync(ReferenceListService sut)
    {
        await sut.CreateInstallerAsync(new UpsertInstallerRequest("Bruno", null, null, null, 1));
        var branch = await sut.CreateInstallerAsync(new UpsertInstallerRequest("Carla", null, null, null, 1, StoreId: BranchId));
        Assert.NotNull(branch.StoreName);

        foreach (var sort in new[] { "store", "store:desc" }) // no store sorts last either way
        {
            var page = await sut.ListInstallersAsync(new InstallerListQuery { Sort = sort });
            Assert.Equal([("Carla", branch.StoreName), ("Bruno", null)], page.Items.Select(i => (i.Name, i.StoreName)));
        }
        Assert.Equal(["Bruno"], (await sut.ListInstallersAsync(new InstallerListQuery { StoreId = Store.DefaultId })).Items.Select(i => i.Name));
        Assert.Equal(2, (await sut.ListInstallersAsync(new InstallerListQuery { StoreId = BranchId })).Total);
    }

    /// <summary>A company's clients, quotes (every fourth confirmed and scheduled), repairs with lines, and two installers.</summary>
    private static async Task SeedCompanyAsync(AppDbContext db)
    {
        var clients = Enumerable.Range(1, 3).Select(i => new Client { Code = $"CL{i}", FullName = $"Client {i}", City = "Milano" }).ToList();
        var labour = new ServiceItem { Name = "Labour" };
        var crew = new[] { new Installer { Name = "Zeno", Crew = 1 }, new Installer { Name = "Anna", Crew = 1 } };
        db.AddRange(clients);
        db.Add(labour);
        db.AddRange(crew);

        for (var n = 1; n <= Rows; n++)
        {
            var client = clients[n % 3];
            var quote = new Quote
            {
                Client = client, Number = n, Version = 1, CreatedAt = Start.AddHours(n),
                CurrentStatus = QuoteStatuses[n % 4], Department = n % 2 == 0 ? QuoteDepartmentCodes.Field : QuoteDepartmentCodes.Store,
                FinalPrice = 1000m + n,
            };
            db.Add(quote);

            var repair = new Repair
            {
                Client = client, InsertedAt = Start.AddHours(n), Description = $"Repair {n}",
                Brand = n % 5 == 0 ? null : $"Brand {n % 7}", Status = n % 2 == 0 ? RepairStatusCodes.Closed : RepairStatusCodes.New,
                Type = n % 3 == 0 ? RepairType.Revision : RepairType.Repair, Urgent = n % 10 == 0, Rounding = -1m,
            };
            if (n % 4 != 0)
            {
                repair.ServiceItems.Add(new RepairServiceItem { ServiceItem = labour, Quantity = 2, UnitPrice = n });
                repair.ServiceItems.Add(new RepairServiceItem { ServiceItem = labour, Quantity = 1, UnitPrice = 10 });
            }
            db.Add(repair);

            // Quotes hold the odd ones, repairs the even ones: 30 of each.
            var gas = new FGasRecord { GasType = n % 3 == 0 ? "r32" : "R32", KilogramsOfGas = 1.5m, IsRefill = n % 2 == 0, RecordedAt = Start.AddHours(n) };
            (n % 2 == 0 ? repair.FGasRecords : quote.FGasRecords).Add(gas);

            if (quote.CurrentStatus == QuoteStatusCodes.Confirmed)
            {
                quote.StatusEvents.Add(new QuoteStatusEvent { Status = QuoteStatusCodes.Confirmed, OccurredAt = quote.CreatedAt });
                var installation = new ScheduledInstallation
                {
                    Quote = quote, Date = Start.AddDays(n), ReportPdfPath = n % 8 == 3 ? $"installations/{n}.pdf" : null,
                };
                foreach (var installer in crew)
                {
                    installation.Installers.Add(new AppointmentInstaller { Installer = installer });
                }
                db.Add(installation);
            }
        }

        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Quote_repair_and_installation_lists_translate_and_stay_in_the_company()
    {
        if (Server is null) return;

        var database = $"hvac_erp_lists_{Guid.NewGuid():N}";
        await using var db = Open(database);
        try
        {
            await db.Database.MigrateAsync();
            await db.Database.ExecuteSqlRawAsync($"""
                INSERT INTO tenants (id, name, is_active, created_at) VALUES ({OtherTenantId}, 'Other company', true, now());
                INSERT INTO stores (id, tenant_id, name, is_active, created_at) VALUES ({OtherStoreId}, {OtherTenantId}, 'Main', true, now());
                """);
            await SeedCompanyAsync(db);
            await using (var other = Open(database, FixedTenantContext.For(OtherTenantId, OtherStoreId)))
            {
                await SeedCompanyAsync(other);
            }

            await QuotesAsync(new QuoteService(db, new QuoteNumberingService(db), new QuotePricingService(db), new FakeCurrentUser()));
            await RepairsAsync(new RepairService(db, new FakeCurrentUser()));
            await InstallationsAsync(new InstallationService(db, new FakeCurrentUser(), new RecordingCalendarNotifier()));
            await FGasRegisterAsync(new FGasRecordService(db, new FakeCurrentUser(), TimeProvider.System));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task A_member_of_two_stores_sees_and_sorts_by_each_row_s_store_and_filters_within_theirs()
    {
        if (Server is null) return;

        var database = $"hvac_erp_list_stores_{Guid.NewGuid():N}";
        await using var db = Open(database);
        try
        {
            await db.Database.MigrateAsync();
            await db.Database.ExecuteSqlRawAsync($"""
                INSERT INTO stores (id, tenant_id, name, is_active, created_at) VALUES ({BranchId}, {Tenant.DefaultId}, 'Branch', true, now());
                INSERT INTO tenants (id, name, is_active, created_at) VALUES ({OtherTenantId}, 'Other company', true, now());
                INSERT INTO stores (id, tenant_id, name, is_active, created_at) VALUES ({OtherStoreId}, {OtherTenantId}, 'Elsewhere', true, now());
                """);
            await SeedCompanyAsync(db); // the main store
            await using (var other = Open(database, FixedTenantContext.For(OtherTenantId, OtherStoreId)))
            {
                await SeedCompanyAsync(other);
            }
            await using (var branch = Open(database, FixedTenantContext.For(Tenant.DefaultId, BranchId)))
            {
                var client = await branch.Clients.FirstAsync(c => c.Code == "CL1");
                var quote = new Quote
                {
                    Client = client, Number = 1, Version = 1, CreatedAt = Start, CurrentStatus = QuoteStatusCodes.Confirmed, FinalPrice = 1m,
                };
                quote.StatusEvents.Add(new QuoteStatusEvent { Status = QuoteStatusCodes.Confirmed, OccurredAt = Start });
                branch.AddRange(
                    quote,
                    new ScheduledInstallation { Quote = quote, Date = Start },
                    new Repair
                    {
                        Client = client, InsertedAt = Start, Description = "Branch repair", Type = RepairType.Repair,
                        ScheduleEntries = { new RepairScheduleEntry { Date = Start, StoreId = BranchId } },
                    });
                await branch.SaveChangesAsync();
            }

            // Both stores, neither selected: what the lists show as "All stores".
            await using var both = Open(database, FixedTenantContext.For(Tenant.DefaultId, [Store.DefaultId, BranchId]));
            var quotes = new QuoteService(both, new QuoteNumberingService(both), new QuotePricingService(both), new FakeCurrentUser());
            var repairs = new RepairService(both, new FakeCurrentUser());
            var installations = new InstallationService(both, new FakeCurrentUser(), new RecordingCalendarNotifier());

            var byStore = await quotes.ListAsync(new QuoteListQuery { Sort = "store", Size = 100 });
            Assert.Equal(Rows + 1, byStore.Total);
            Assert.Equal((BranchId, "Branch"), (byStore.Items[0].StoreId, byStore.Items[0].StoreName));
            Assert.All(byStore.Items.Skip(1), q => Assert.Equal((Store.DefaultId, "Main store"), (q.StoreId, q.StoreName)));
            Assert.Equal("Branch", (await quotes.ListAsync(new QuoteListQuery { Sort = "store:desc", Size = 100 })).Items[^1].StoreName);
            Assert.Equal(Rows, (await quotes.ListAsync(new QuoteListQuery { StoreId = Store.DefaultId })).Total);
            Assert.Equal([1], (await quotes.ListAsync(new QuoteListQuery { StoreId = BranchId })).Items.Select(q => q.Number));

            Assert.Equal("Branch", (await repairs.ListAsync(new RepairListQuery { Sort = "store" })).Items[0].StoreName);
            Assert.Equal(["Branch repair"], (await repairs.ListAsync(new RepairListQuery { StoreId = BranchId })).Items.Select(r => r.Description));

            Assert.Equal("Branch", (await installations.ListAsync(new InstallationListQuery { Sort = "store" })).Items[0].StoreName);
            Assert.Equal(Rows / 4, (await installations.ListAsync(new InstallationListQuery { StoreId = Store.DefaultId })).Total);

            // The calendar reads both types, and moves a visit of the other store, in SQL.
            var calendar = TestDb.CalendarOf(both);
            var branchDay = (await calendar.GetCalendarAsync(Start, Start)).Where(a => a.StoreId == BranchId).OrderBy(a => a.Type).ToList();
            Assert.Equal(["1/1", $"#{both.Repairs.Single(r => r.StoreId == BranchId).Id}"], branchDay.Select(a => a.Reference));
            Assert.Equal(["Installation", "Repair"], branchDay.Select(a => a.Type));
            var moved = await calendar.RescheduleAsync(
                branchDay[1].Id, new RescheduleAppointmentRequest(Start.AddDays(1), null, [], branchDay[1].RowVersion));
            Assert.Equal((branchDay[1].Id, Start.AddDays(1)), (moved.Id, moved.Date));
            Assert.DoesNotContain(
                await TestDb.CalendarOf(db).GetCalendarAsync(Start, Start.AddDays(1)),
                a => a.StoreId != Store.DefaultId);

            // The jobs to plan come from two tables, in one order, from the caller's stores only.
            Assert.Equal(Rows / 2, (await calendar.ListUnscheduledAsync(new UnscheduledJobQuery())).Total);
            await installations.DeleteAsync(branchDay[0].Id);
            await repairs.DeleteScheduleEntryAsync(moved.JobId!.Value, moved.Id);
            var toPlan = await calendar.ListUnscheduledAsync(new UnscheduledJobQuery { Size = 100 });
            Assert.Equal(Rows / 2 + 2, toPlan.Total);
            Assert.Equal(toPlan.Items.OrderBy(j => j.Since).Select(j => j.Since), toPlan.Items.Select(j => j.Since));
            Assert.Equal(["1/1", moved.Reference], toPlan.Items.Where(j => j.StoreId == BranchId).OrderBy(j => j.Type).Select(j => j.Reference));
            foreach (var sort in new[] { "priority:desc", "since:desc", "client", "city", "city:desc" })
            {
                var pages = new List<(string, int)>();
                for (var page = 1; page <= 4; page++)
                {
                    pages.AddRange((await calendar.ListUnscheduledAsync(new UnscheduledJobQuery { Sort = sort, Size = 10, Page = page })).Items.Select(j => (j.Type, j.JobId)));
                }
                Assert.Equal(toPlan.Total, pages.Distinct().Count());
            }
            Assert.Equal(["1/1"], (await calendar.ListUnscheduledAsync(new UnscheduledJobQuery { Type = "Installation", Search = "1" })).Items.Select(j => j.Reference));

            var gas = new FGasRecordService(both, new FakeCurrentUser(), TimeProvider.System);
            Assert.Equal(Store.DefaultId, (await gas.ListRegisterAsync(new FGasRegisterQuery { Sort = "store:desc" })).Items[0].StoreId);
            Assert.Equal(0, (await gas.ListRegisterAsync(new FGasRegisterQuery { StoreId = BranchId })).Total);
            Assert.Empty(await gas.GetRegisterTotalsAsync(new FGasRegisterQuery { StoreId = OtherStoreId }));

            var statistics = new StatisticsService(both, TimeProvider.System);
            var from = DateOnly.FromDateTime(Start);
            var to = from.AddDays(3);
            var sales = await statistics.GetAsync(from, to);
            Assert.Equal(Rows + 1, sales.IssuedCount);
            Assert.Equal(Rows / 4 + 1, sales.CohortConfirmedCount);
            Assert.Equal(Rows / 4 + 1, sales.PurchaseCount);
            Assert.Equal((Rows + 1, Rows / 4 + 1), (sales.Weeks.Sum(w => w.IssuedCount), sales.Weeks.Sum(w => w.PurchaseCount)));
            Assert.Equal((Rows / 4 + 1, 0), (sales.Cycle.ClosedCount, sales.Cycle.RecalledCount));
            Assert.NotNull(sales.Cycle.MedianDays);
            var facts = await statistics.GetFunFactsAsync(from, to);
            Assert.Equal(Rows / 4 + 1, facts.FavouriteWeekday?.Total);
            Assert.NotNull(facts.RecordDay);
            foreach (var by in Enum.GetValues<SalesDimension>())
            {
                var breakdown = await statistics.GetBreakdownAsync(by, from, to);
                // Units are not quotes, and a quote with two incentives is under both.
                if (breakdown.CountsUnits || by == SalesDimension.Incentive) continue;
                Assert.Equal((sales.IssuedCount, sales.IssuedValue, sales.CohortConfirmedCount, sales.CohortConfirmedValue),
                    (breakdown.Rows.Sum(r => r.IssuedCount), breakdown.Rows.Sum(r => r.IssuedValue),
                        breakdown.Rows.Sum(r => r.ConfirmedCount), breakdown.Rows.Sum(r => r.ConfirmedValue)));
            }
            Assert.Equal(["Branch", "Main store"], (await statistics.GetBreakdownAsync(SalesDimension.Store, from, to)).Rows.Select(r => r.Name).Order());
            Assert.Equal(1m, (await statistics.GetAsync(from, to, storeId: BranchId)).PurchaseValue);
            Assert.Equal(0, (await statistics.GetAsync(from, to, storeId: OtherStoreId)).PurchaseCount);
            Assert.Equal(0, (await new StatisticsService(db, TimeProvider.System).GetAsync(from, to, storeId: BranchId)).IssuedCount);

            // Another company's store: the filter narrows, it never widens.
            Assert.Equal(0, (await quotes.ListAsync(new QuoteListQuery { StoreId = OtherStoreId })).Total);
            Assert.Equal(0, (await repairs.ListAsync(new RepairListQuery { StoreId = OtherStoreId })).Total);
            Assert.Equal(0, (await installations.ListAsync(new InstallationListQuery { StoreId = OtherStoreId })).Total);

            // A member of the main store only does not see the branch even when asking for it.
            Assert.Equal(0, (await new RepairService(db, new FakeCurrentUser()).ListAsync(new RepairListQuery { StoreId = BranchId })).Total);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task An_incentive_scheme_counts_its_quotes_in_every_store_of_its_company_only()
    {
        if (Server is null) return;

        var database = $"hvac_erp_list_schemes_{Guid.NewGuid():N}";
        await using var db = Open(database);
        try
        {
            await db.Database.MigrateAsync();
            await db.Database.ExecuteSqlRawAsync($"""
                INSERT INTO stores (id, tenant_id, name, is_active, created_at) VALUES ({BranchId}, {Tenant.DefaultId}, 'Branch', true, now());
                INSERT INTO tenants (id, name, is_active, created_at) VALUES ({OtherTenantId}, 'Other company', true, now());
                INSERT INTO stores (id, tenant_id, name, is_active, created_at) VALUES ({OtherStoreId}, {OtherTenantId}, 'Elsewhere', true, now());
                """);
            var discount = new UpsertIncentiveSchemeRequest("DISCOUNT", "Invoice discount", IncentiveKinds.InvoiceDiscount, 1, Percent: 50m,
                Threshold: 0m, RateBelowThreshold: 1.3m, RateAboveThreshold: 1.25m, RoundingStep: 0.01m);

            static async Task CarryAsync(AppDbContext store, string client, int schemeId)
            {
                var quote = new Quote { Client = new Client { Code = client, FullName = client }, Number = 1, Version = 1 };
                quote.Incentives.Add(new QuoteIncentive { IncentiveSchemeId = schemeId, Amount = 100m });
                store.Add(quote);
                await store.SaveChangesAsync();
            }

            // Working in the main store, the Admin still sees the branch's quote in the count.
            var sut = new CatalogueService(db);
            var scheme = await sut.CreateIncentiveSchemeAsync(discount);
            await sut.CreateIncentiveSchemeAsync(new UpsertIncentiveSchemeRequest("FEE", "Fee", IncentiveKinds.QuoteAmount, 2));
            await CarryAsync(db, "MAIN", scheme.Id);
            await using (var branch = Open(database, FixedTenantContext.For(Tenant.DefaultId, BranchId)))
            {
                await CarryAsync(branch, "BRANCH", scheme.Id);
            }
            await using (var other = Open(database, FixedTenantContext.For(OtherTenantId, OtherStoreId)))
            {
                await CarryAsync(other, "OTHER", (await new CatalogueService(other).CreateIncentiveSchemeAsync(discount)).Id);
            }

            foreach (var sort in new[] { "sortOrder", "label:desc", "code", "kind" })
            {
                var page = await sut.ListIncentiveSchemesAsync(new ReferenceListQuery { Sort = sort });
                // Next to the default schemes the migrations give the first company.
                Assert.Equal([("DISCOUNT", 2), ("FEE", 0)],
                    page.Items.Where(s => s.Code is "DISCOUNT" or "FEE").Select(s => (s.Code, s.Quotes)));
            }
            await Assert.ThrowsAsync<ConflictException>(() => sut.UpdateIncentiveSchemeAsync(scheme.Id, discount with { Percent = 40m }));
            await Assert.ThrowsAsync<ConflictException>(() => sut.DeleteIncentiveSchemeAsync(scheme.Id));

            await InstallersAsync(new ReferenceListService(db));
            await ProductsAsync(new CatalogueService(db), new ProductAdminService(db, new FakeStorage()));
            await using (var other = Open(database, FixedTenantContext.For(OtherTenantId, OtherStoreId)))
            {
                Assert.Equal(0, (await new ProductAdminService(other, new FakeStorage()).ListAsync(new ProductListQuery())).Total);
            }
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    private static async Task ProductsAsync(CatalogueService catalogue, ProductAdminService sut)
    {
        var list = await catalogue.CreatePriceListAsync(new UpsertPriceListRequest("Lab", 22m, 0m, 0m, 0m, 0m, 0m, false, null));
        await sut.CreateAsync(new UpsertProductRequest(list.Id, "Zephyr", "Z-35", ProductCategories.Outdoor, 900m, Power: 3.5m, Stock: 2));
        await sut.CreateAsync(new UpsertProductRequest(list.Id, "Zephyr", "Z-25", ProductCategories.Indoor, 400m, Ean: "4548848000000", Stock: 9));

        foreach (var sort in new[] { null, "brand", "model", "price", "stock:desc" })
        {
            var page = await sut.ListAsync(new ProductListQuery { Sort = sort, PriceListId = list.Id });
            Assert.Equal(["Z-25", "Z-35"], page.Items.Select(p => p.Model));
        }
        Assert.Equal(3.5m, Assert.Single((await sut.ListAsync(new ProductListQuery { Search = "35 zephyr", Active = true })).Items).Power);
        Assert.Equal("Z-25", Assert.Single((await sut.ListAsync(new ProductListQuery { Search = "4548848", Category = "Indoor" })).Items).Model);
        await Assert.ThrowsAsync<ConflictException>(() =>
            sut.CreateAsync(new UpsertProductRequest(list.Id, "ZEPHYR", "z-25", ProductCategories.Indoor, 1m)));
    }

    private static async Task QuotesAsync(QuoteService sut)
    {
        var newest = await sut.ListAsync(new QuoteListQuery());
        Assert.Equal((Rows, 25, Rows), (newest.Total, newest.Items.Count, newest.Items[0].Number));
        Assert.Equal(("Client 1", "CL1"), (newest.Items[0].ClientName, newest.Items[0].ClientCode));

        foreach (var sort in new[] { "number", "client:desc", "department", "finalPrice:desc", "createdAt" })
        {
            Assert.Equal(25, (await sut.ListAsync(new QuoteListQuery { Sort = sort })).Items.Count);
        }

        // The lookup's order (Draft … Confirmed), not the codes' alphabetical one.
        Assert.Equal(QuoteStatusCodes.Draft, (await sut.ListAsync(new QuoteListQuery { Sort = "status" })).Items[0].CurrentStatus);
        Assert.Equal(QuoteStatusCodes.Confirmed, (await sut.ListAsync(new QuoteListQuery { Sort = "status:desc" })).Items[0].CurrentStatus);

        Assert.Equal(42, Assert.Single((await sut.ListAsync(new QuoteListQuery { Search = "42" })).Items).Number);
        Assert.Equal(Rows / 3, (await sut.ListAsync(new QuoteListQuery { Search = "client 2" })).Total);
        Assert.Equal(Rows / 4, (await sut.ListAsync(new QuoteListQuery { Status = QuoteStatusCodes.Confirmed })).Total);
        Assert.Equal(Rows / 4, (await sut.ListAsync(new QuoteListQuery { Status = QuoteStatusCodes.Draft, Department = QuoteDepartmentCodes.Field })).Total);
    }

    private static async Task RepairsAsync(RepairService sut)
    {
        var newest = await sut.ListAsync(new RepairListQuery { Size = 4 });
        Assert.Equal(Rows, newest.Total);
        // Repair 60 has no lines (only the rounding), 59 has 2 × 59 + 10.
        Assert.Equal([(60, -1m), (59, 127m)], newest.Items.Take(2).Select(r => (int.Parse(r.Description[7..]), r.Total)));

        var dearest = (await sut.ListAsync(new RepairListQuery { Sort = "total:desc" })).Items[0];
        Assert.Equal(("Repair 59", 127m), (dearest.Description, dearest.Total));

        foreach (var sort in new[] { "brand", "brand:desc" })
        {
            var byBrand = await sut.ListAsync(new RepairListQuery { Sort = sort, Size = Rows });
            Assert.All(byBrand.Items.Take(Rows - Rows / 5), r => Assert.NotNull(r.Brand));
            Assert.All(byBrand.Items.Skip(Rows - Rows / 5), r => Assert.Null(r.Brand));
        }

        Assert.Equal(RepairStatusCodes.New, (await sut.ListAsync(new RepairListQuery { Sort = "status" })).Items[0].Status);
        foreach (var sort in new[] { "type", "client" })
        {
            Assert.Equal(25, (await sut.ListAsync(new RepairListQuery { Sort = sort })).Items.Count);
        }

        Assert.Equal(Rows / 3, (await sut.ListAsync(new RepairListQuery { Type = RepairType.Revision })).Total);
        Assert.Equal(Rows / 10, (await sut.ListAsync(new RepairListQuery { Urgent = true, Status = RepairStatusCodes.Closed })).Total);
        Assert.Equal(1, (await sut.ListAsync(new RepairListQuery { Search = "repair 17" })).Total);
    }

    private static async Task InstallationsAsync(InstallationService sut)
    {
        var latest = await sut.ListAsync(new InstallationListQuery());
        Assert.Equal(Rows / 4, latest.Total); // the confirmed quotes: 3, 7, 11 … 59
        var first = latest.Items[0];
        Assert.Equal(("59/1", Start.AddDays(59), "Milano"), (first.QuoteNumber, first.Date, first.City));
        Assert.Equal(["Anna", "Zeno"], first.Installers.Select(i => i.Name));

        Assert.Equal("3/1", (await sut.ListAsync(new InstallationListQuery { Sort = "date" })).Items[0].QuoteNumber);
        Assert.Equal(Rows / 4, (await sut.ListAsync(new InstallationListQuery { Sort = "client:desc" })).Total);

        var window = await sut.ListAsync(new InstallationListQuery
        {
            From = DateOnly.FromDateTime(Start.AddDays(7)), To = DateOnly.FromDateTime(Start.AddDays(15)),
        });
        Assert.Equal(["15/1", "11/1", "7/1"], window.Items.Select(i => i.QuoteNumber));
        Assert.Equal(["59/1", "51/1", "43/1", "35/1", "27/1", "19/1", "11/1", "3/1"],
            (await sut.ListAsync(new InstallationListQuery { HasReportPdf = true })).Items.Select(i => i.QuoteNumber));
        Assert.Equal(1, (await sut.ListAsync(new InstallationListQuery { Search = "23" })).Total);

        var calendar = await sut.GetCalendarAsync(Start.AddDays(7), Start.AddDays(15));
        Assert.Equal(["7/1", "11/1", "15/1"], calendar.Select(i => i.QuoteNumber));
    }

    private static async Task FGasRegisterAsync(FGasRecordService sut)
    {
        var newest = await sut.ListRegisterAsync(new FGasRegisterQuery());
        Assert.Equal((Rows, "Client 1", "TopUp"), (newest.Total, newest.Items[0].ClientName, newest.Items[0].Type));
        Assert.Equal(($"#{newest.Items[0].RepairId}", "59/1"), (newest.Items[0].Reference, newest.Items[1].Reference));

        foreach (var sort in new[] { "recordedAt", "client", "client:desc", "gas", "kilograms:desc", "co2:desc", "store" })
        {
            Assert.Equal(25, (await sut.ListRegisterAsync(new FGasRegisterQuery { Sort = sort })).Items.Count);
        }

        Assert.Equal(Rows, (await sut.ListRegisterAsync(new FGasRegisterQuery { GasType = "r32" })).Total);
        Assert.Equal(Rows / 3, (await sut.ListRegisterAsync(new FGasRegisterQuery { Search = "cl2" })).Total);
        Assert.Equal(12, (await sut.ListRegisterAsync(new FGasRegisterQuery { From = Start.AddHours(13), To = Start.AddHours(25) })).Total);
        Assert.Equal(Rows / 2, (await sut.ListRegisterAsync(new FGasRegisterQuery { Type = "InitialCharge" })).Total);
        Assert.Equal(0, (await sut.ListRegisterAsync(new FGasRegisterQuery { TechnicianId = 1 })).Total);
        Assert.Equal([new FGasTotalDto("R32", Rows, Rows * 1.5m, Rows / 2 * 1.5m, 0m, null)], await sut.GetRegisterTotalsAsync(new FGasRegisterQuery()));
    }
}
