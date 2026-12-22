using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>Quote follow-ups: who can own one, done and back, the recall that adds one, the list filter and the dashboard's "mine, due".</summary>
public class QuoteFollowUpTests
{
    private const int BranchId = 2;
    private static readonly Guid Anna = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Bruno = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
    private static readonly DateTime Today = new(2026, 11, 5, 0, 0, 0, DateTimeKind.Utc);

    private readonly string _database = $"follow-ups-{Guid.NewGuid():N}";
    private readonly AppDbContext _db;
    private readonly FakeCurrentUser _anna = new("anna@example.com", Anna.ToString());
    private readonly QuoteFollowUpService _sut;
    private readonly int _quoteId;
    private readonly int _branchQuoteId;

    public QuoteFollowUpTests()
    {
        using (var seed = TestDb.Create(FixedTenantContext.For(Tenant.DefaultId, [Store.DefaultId, BranchId]), _database))
        {
            TestDb.EnsureTenant(seed);
            seed.Stores.AddRange(new Store { Id = Store.DefaultId, Name = "Main" }, new Store { Id = BranchId, Name = "Branch" });
            Member(seed, Anna, "Anna", UserRole.Sales, BranchId, Store.DefaultId);
            Member(seed, Bruno, "", UserRole.Admin);
            Member(seed, Guid.NewGuid(), "Warehouse", UserRole.Warehouse);
            Member(seed, Guid.NewGuid(), "Left", UserRole.Sales, active: false);
            Member(seed, Guid.NewGuid(), "Branch only", UserRole.Sales, stores: BranchId);
            var client = TestDb.AddClient(seed);
            client.Phone = "02 1234";
            client.Mobile = "333 1234";
            var quote = new Quote { StoreId = Store.DefaultId, Client = client, Number = 1 };
            var branch = new Quote { StoreId = BranchId, Client = client, Number = 1 };
            seed.Quotes.AddRange(quote, branch);
            seed.SaveChanges();
            (_quoteId, _branchQuoteId) = (quote.Id, branch.Id);
        }
        _db = TestDb.Create(databaseName: _database);
        _sut = new QuoteFollowUpService(_db, _anna);
    }

    private static void Member(AppDbContext db, Guid id, string name, UserRole role, params int[] stores) => Member(db, id, name, role, true, stores);

    private static void Member(AppDbContext db, Guid id, string name, UserRole role, bool active, params int[] stores) =>
        db.TenantMemberships.Add(new TenantMembership
        {
            User = new AppUser { Id = id, Email = $"{id:N}@example.com", DisplayName = name, IsActive = active },
            Role = role, AllStores = stores.Length == 0,
            Stores = stores.Select(s => new StoreAccess { StoreId = s }).ToList(),
        });

    private QuoteService Quotes(AppDbContext? db = null) =>
        new(db ?? _db, new QuoteNumberingService(db ?? _db), new QuotePricingService(db ?? _db), _anna);

    [Fact]
    public async Task A_follow_up_is_the_callers_unless_given_to_someone_who_works_in_the_store()
    {
        var owners = await _sut.GetOwnersAsync(_quoteId);
        // By name, or e-mail address for who has none; not the warehouse, who left, or the branch's.
        Assert.Equal([Bruno, Anna], owners.Select(o => o.Id));
        Assert.Equal([$"{Bruno:N}@example.com", "Anna"], owners.Select(o => o.Name));

        var mine = await _sut.AddAsync(_quoteId, new SaveFollowUpRequest(new DateTime(2026, 11, 9, 15, 30, 0), "  Call about the discount "));
        var his = await _sut.AddAsync(_quoteId, new SaveFollowUpRequest(Today, OwnerId: Bruno));

        Assert.Equal((new DateTime(2026, 11, 9, 0, 0, 0, DateTimeKind.Utc), "Call about the discount", Anna, "Anna", "anna@example.com"),
            (mine.DueDate, mine.Note, mine.OwnerId, mine.OwnerName, mine.CreatedBy));
        Assert.Equal((Bruno, $"{Bruno:N}@example.com"), (his.OwnerId, his.OwnerName));

        var branchOnly = await _db.TenantMemberships.Where(m => m.User.DisplayName == "Branch only").Select(m => m.UserId).SingleAsync();
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.AddAsync(_quoteId, new SaveFollowUpRequest(Today, OwnerId: branchOnly)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.AddAsync(_quoteId, new SaveFollowUpRequest(default)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.AddAsync(_quoteId, new SaveFollowUpRequest(Today, new string('x', 2001))));
    }

    [Fact]
    public async Task A_change_keeps_the_owner_unless_it_names_another()
    {
        var added = await _sut.AddAsync(_quoteId, new SaveFollowUpRequest(Today, "Call", Bruno));

        var moved = await _sut.UpdateAsync(_quoteId, added.Id, new SaveFollowUpRequest(Today.AddDays(7), " "));
        Assert.Equal((Today.AddDays(7), null, Bruno), (moved.DueDate, moved.Note, moved.OwnerId));

        var given = await _sut.UpdateAsync(_quoteId, added.Id, new SaveFollowUpRequest(Today, null, Anna));
        Assert.Equal((Anna, "Anna"), (given.OwnerId, given.OwnerName));
    }

    [Fact]
    public async Task Doing_it_twice_keeps_who_did_it_first_and_it_can_go_back()
    {
        var added = await _sut.AddAsync(_quoteId, new SaveFollowUpRequest(Today));
        var done = await _sut.SetDoneAsync(_quoteId, added.Id, done: true);
        var again = await new QuoteFollowUpService(_db, new FakeCurrentUser("bruno@example.com", Bruno.ToString(), UserRole.Admin))
            .SetDoneAsync(_quoteId, added.Id, done: true);

        Assert.NotNull(done.DoneAt);
        Assert.Equal((done.DoneAt, "anna@example.com"), (again.DoneAt, again.DoneBy));

        var reopened = await _sut.SetDoneAsync(_quoteId, added.Id, done: false);
        Assert.Equal((null, null), (reopened.DoneAt, reopened.DoneBy));

        await _sut.DeleteAsync(_quoteId, added.Id);
        Assert.Equal(0, await _db.QuoteFollowUps.CountAsync());
    }

    [Fact]
    public async Task Another_stores_quote_and_another_quotes_follow_up_are_not_found()
    {
        var added = await _sut.AddAsync(_quoteId, new SaveFollowUpRequest(Today));

        await Assert.ThrowsAsync<NotFoundException>(() => _sut.GetOwnersAsync(_branchQuoteId));
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.AddAsync(_branchQuoteId, new SaveFollowUpRequest(Today)));
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.SetDoneAsync(_branchQuoteId, added.Id, true));
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.DeleteAsync(_branchQuoteId, added.Id));
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            new QuoteFollowUpService(_db, new FakeCurrentUser(role: UserRole.Warehouse)).DeleteAsync(_quoteId, added.Id));
    }

    [Fact]
    public async Task A_recall_with_a_date_adds_a_follow_up_with_its_notes()
    {
        await Quotes().RecallAsync(_quoteId, new RecallQuoteRequest("Thinking it over"));
        Assert.Equal(0, await _db.QuoteFollowUps.CountAsync());

        await Quotes().RecallAsync(_quoteId, new RecallQuoteRequest("Call after the holidays", new DateTime(2027, 1, 8)));

        var quote = await Quotes().GetByIdAsync(_quoteId);
        var followUp = Assert.Single(quote.FollowUps);
        Assert.Equal((new DateTime(2027, 1, 8), "Call after the holidays", "Anna"), (followUp.DueDate, followUp.Note, followUp.OwnerName));
        Assert.Equal("Call after the holidays", quote.RecallNotes);
    }

    [Fact]
    public async Task A_quote_lists_what_is_to_do_first_then_what_was_done()
    {
        var late = await _sut.AddAsync(_quoteId, new SaveFollowUpRequest(Today.AddDays(3)));
        var first = await _sut.AddAsync(_quoteId, new SaveFollowUpRequest(Today.AddDays(-20)));
        var soon = await _sut.AddAsync(_quoteId, new SaveFollowUpRequest(Today.AddDays(1)));
        var second = await _sut.AddAsync(_quoteId, new SaveFollowUpRequest(Today.AddDays(-30)));
        await _sut.SetDoneAsync(_quoteId, first.Id, true);
        await _sut.SetDoneAsync(_quoteId, second.Id, true);

        var quote = await Quotes().GetByIdAsync(_quoteId);

        Assert.Equal([soon.Id, late.Id, second.Id, first.Id], quote.FollowUps.Select(f => f.Id));
    }

    [Fact]
    public async Task The_list_filters_on_follow_ups_still_to_do_by_a_day()
    {
        var his = await _sut.AddAsync(_quoteId, new SaveFollowUpRequest(Today, OwnerId: Bruno));

        async Task<int> Count(DateTime by, bool? mine = null) =>
            (await Quotes().ListAsync(new QuoteListQuery { FollowUpBy = by, FollowUpMine = mine })).Total;

        Assert.Equal((1, 0, 0), (await Count(Today.AddHours(18)), await Count(Today.AddDays(-1)), await Count(Today, mine: true)));
        await _sut.AddAsync(_quoteId, new SaveFollowUpRequest(Today));
        Assert.Equal((1, 1), (await Count(Today), await Count(Today, mine: true)));

        await _sut.SetDoneAsync(_quoteId, his.Id, true);
        Assert.Equal(1, await Count(Today)); // hers is still to do
    }

    [Fact]
    public async Task The_dashboard_has_the_callers_own_due_by_their_day_in_their_stores()
    {
        await _sut.AddAsync(_quoteId, new SaveFollowUpRequest(Today, "today"));
        await _sut.AddAsync(_quoteId, new SaveFollowUpRequest(Today.AddDays(-2), "late"));
        await _sut.AddAsync(_quoteId, new SaveFollowUpRequest(Today.AddDays(1), "tomorrow"));
        await _sut.AddAsync(_quoteId, new SaveFollowUpRequest(Today, "his", Bruno));
        await _sut.SetDoneAsync(_quoteId, (await _sut.AddAsync(_quoteId, new SaveFollowUpRequest(Today, "done"))).Id, true);
        await using var both = TestDb.Create(FixedTenantContext.For(Tenant.DefaultId, [Store.DefaultId, BranchId]), _database);
        await new QuoteFollowUpService(both, _anna).AddAsync(_branchQuoteId, new SaveFollowUpRequest(Today, "branch"));

        async Task<DashboardFollowUpsDto> Read(AppDbContext db, ICurrentUser? user) =>
            (await new DashboardService(db, TimeProvider.System, currentUser: user).GetAsync(null, Today)).FollowUps;

        var mine = await Read(_db, _anna);
        Assert.Equal((1, 1), (mine.Overdue, mine.Today));
        Assert.Equal([("late", "1/1", "333 1234"), ("today", "1/1", "333 1234")], mine.Items.Select(i => (i.Note!, i.QuoteNumber, i.ClientPhone!)));
        Assert.Equal((1, 2), ((await Read(both, _anna)).Overdue, (await Read(both, _anna)).Today));
        Assert.Empty((await Read(_db, null)).Items);
    }

    [Fact]
    public async Task The_dashboard_counts_beyond_the_first_it_shows()
    {
        for (var i = 0; i < 10; i++)
        {
            await _sut.AddAsync(_quoteId, new SaveFollowUpRequest(Today.AddDays(i < 9 ? -1 - i : 0)));
        }

        var mine = (await new DashboardService(_db, TimeProvider.System, currentUser: _anna).GetAsync(null, Today)).FollowUps;

        Assert.Equal((9, 1, 8), (mine.Overdue, mine.Today, mine.Items.Count));
        Assert.Equal(Today.AddDays(-9), mine.Items[0].DueDate);
    }
}
