using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Domain.Entities;
using static HvacErp.Application.Services.AdminInput;

namespace HvacErp.Application.Services;

/// <summary>Default <see cref="IReferenceListService"/> over EF Core (the tenant filter keeps other companies out).</summary>
public class ReferenceListService(IAppDbContext context) : IReferenceListService
{
    /// <summary>The highest crew number accepted.</summary>
    public const int MaxCrew = 99;

    private static readonly ListSort<Installer> InstallerSort = new ListSort<Installer>(i => i.Id, "name")
        .Add("name", i => i.Name)
        .AddOptional("crew", i => i.Crew)
        .AddOptional("department", i => i.Department)
        .AddOptional("store", i => i.Store == null ? null : i.Store.Name);

    private static readonly ListSort<Operator> OperatorSort = new ListSort<Operator>(o => o.Id, "name")
        .Add("name", o => o.Name)
        .Add("code", o => o.Code);

    private static readonly ListSort<ClientSource> SourceSort = new ListSort<ClientSource>(s => s.Id, "description")
        .Add("description", s => s.Description);

    // ---- installers ----------------------------------------------------------------------------

    /// <inheritdoc />
    public async Task<PagedResult<InstallerDto>> ListInstallersAsync(InstallerListQuery query, CancellationToken cancellationToken = default)
    {
        var installers = context.Installers.AsQueryable();
        if (query.Active is { } active)
        {
            installers = installers.Where(i => i.Active == active);
        }
        if (query.StoreId is { } storeId)
        {
            installers = installers.Where(i => i.StoreId == null || i.StoreId == storeId);
        }
        if (query.SearchTerm is { } search)
        {
            var term = search.ToLower();
            installers = installers.Where(i => i.Name.ToLower().Contains(term)
                || (i.Email != null && i.Email.ToLower().Contains(term))
                || (i.Mobile != null && i.Mobile.Contains(term)));
        }
        return await installers.ToPageAsync(query, InstallerSort,
            i => new InstallerDto(
                i.Id, i.Name, i.Mobile, i.Email, i.Department, i.Crew, i.Active, i.FGasCertificateNumber, i.FGasCertificateExpiresOn,
                i.StoreId, i.Store == null ? null : i.Store.Name), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<InstallerDto> CreateInstallerAsync(UpsertInstallerRequest request, CancellationToken cancellationToken = default)
    {
        var installer = new Installer();
        await ApplyAsync(installer, request, cancellationToken);
        context.Installers.Add(installer);
        await context.SaveChangesAsync(cancellationToken);
        return ToDto(installer);
    }

    /// <inheritdoc />
    public async Task<InstallerDto> UpdateInstallerAsync(int id, UpsertInstallerRequest request, CancellationToken cancellationToken = default)
    {
        var installer = await FindInstallerAsync(id, cancellationToken);
        await ApplyAsync(installer, request, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
        return ToDto(installer);
    }

    /// <inheritdoc />
    public async Task<InstallerDto> SetInstallerCrewAsync(int id, int? crew, CancellationToken cancellationToken = default)
    {
        var installer = await FindInstallerAsync(id, cancellationToken);
        installer.Crew = ValidCrew(crew);
        await context.SaveChangesAsync(cancellationToken);
        return ToDto(installer);
    }

    private static int? ValidCrew(int? crew) => crew is < 1 or > MaxCrew
        ? throw new BusinessRuleException($"A crew is a number from 1 to {MaxCrew}.")
        : crew;

    /// <inheritdoc />
    public async Task DeleteInstallerAsync(int id, CancellationToken cancellationToken = default)
    {
        var installer = await FindInstallerAsync(id, cancellationToken);
        // F-Gas records are store-owned: count them only over a view of every store. The other tables
        // naming an installer belong to the company.
        await EnsureEveryStoreAsync(cancellationToken);
        var uses = await context.RepairScheduleEntries.CountAsync(e => e.InstallerId == id, cancellationToken)
            + await context.InstallationInstallers.CountAsync(a => a.InstallerId == id, cancellationToken)
            + await context.TenantMemberships.CountAsync(m => m.InstallerId == id, cancellationToken)
            + await context.FGasRecords.CountAsync(f => f.TechnicianId == id, cancellationToken);
        EnsureUnused(installer.Name, uses);

        context.Installers.Remove(installer);
        await context.SaveChangesAsync(cancellationToken);
    }

    private async Task<Installer> FindInstallerAsync(int id, CancellationToken cancellationToken) =>
        await context.Installers.Include(i => i.Store).FirstOrDefaultAsync(i => i.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Installer), id);

    private async Task ApplyAsync(Installer installer, UpsertInstallerRequest request, CancellationToken cancellationToken)
    {
        var name = Required(request.Name, 100, "An installer needs a name.");
        var certificate = Optional(request.FGasCertificateNumber, Tenant.FGasCertificateMaxLength, "F-Gas certificate");
        if (await context.Installers.AnyAsync(i => i.Id != installer.Id && i.Name.ToLower() == name.ToLower(), cancellationToken))
        {
            throw new ConflictException($"There is already an installer called '{name}'.");
        }
        var store = await StoreAsync(request.StoreId, installer.StoreId, cancellationToken);

        installer.Name = name;
        installer.Mobile = Optional(request.Mobile, 30, "mobile");
        installer.Email = Email(request.Email);
        installer.Department = Optional(request.Department, 100, "department");
        installer.Crew = ValidCrew(request.Crew);
        installer.StoreId = store?.Id;
        installer.Store = store;
        installer.FGasCertificateNumber = certificate;
        installer.FGasCertificateExpiresOn = CompanyIdentity.CertificateExpiry(certificate, request.FGasCertificateExpiresOn);
        installer.Active = request.Active;
    }

    /// <summary>The store an installer works for; one newly given must be in use, <paramref name="current"/> may stay.</summary>
    private async Task<Store?> StoreAsync(int? id, int? current, CancellationToken cancellationToken)
    {
        if (id is not { } storeId)
        {
            return null;
        }

        var store = await context.Stores.FirstOrDefaultAsync(s => s.Id == storeId, cancellationToken)
            ?? throw new NotFoundException(nameof(Store), storeId);
        return store.IsActive || store.Id == current
            ? store
            : throw new BusinessRuleException($"'{store.Name}' is no longer active, so an installer cannot be assigned to it.");
    }

    private static InstallerDto ToDto(Installer i) =>
        new(i.Id, i.Name, i.Mobile, i.Email, i.Department, i.Crew, i.Active, i.FGasCertificateNumber, i.FGasCertificateExpiresOn,
            i.StoreId, i.Store?.Name);

    // ---- operators -----------------------------------------------------------------------------

    /// <inheritdoc />
    public async Task<PagedResult<OperatorDto>> ListOperatorsAsync(ReferenceListQuery query, CancellationToken cancellationToken = default)
    {
        var operators = context.Operators.AsQueryable();
        if (query.Active is { } active)
        {
            operators = operators.Where(o => o.Active == active);
        }
        if (query.SearchTerm is { } search)
        {
            var term = search.ToLower();
            operators = operators.Where(o => o.Name.ToLower().Contains(term)
                || o.Code.ToLower().Contains(term)
                || (o.Email != null && o.Email.ToLower().Contains(term)));
        }
        return await operators.ToPageAsync(query, OperatorSort,
            o => new OperatorDto(o.Id, o.Code, o.Name, o.Extension, o.Email, o.Active), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperatorDto> CreateOperatorAsync(UpsertOperatorRequest request, CancellationToken cancellationToken = default)
    {
        var @operator = new Operator();
        await ApplyAsync(@operator, request, cancellationToken);
        context.Operators.Add(@operator);
        await context.SaveChangesAsync(cancellationToken);
        return ToDto(@operator);
    }

    /// <inheritdoc />
    public async Task<OperatorDto> UpdateOperatorAsync(int id, UpsertOperatorRequest request, CancellationToken cancellationToken = default)
    {
        var @operator = await FindOperatorAsync(id, cancellationToken);
        await ApplyAsync(@operator, request, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
        return ToDto(@operator);
    }

    /// <inheritdoc />
    public async Task DeleteOperatorAsync(int id, CancellationToken cancellationToken = default)
    {
        var @operator = await FindOperatorAsync(id, cancellationToken);
        // Quotes are store-owned: count them only over a view of every store.
        await EnsureEveryStoreAsync(cancellationToken);
        EnsureUnused(@operator.Name, await context.Quotes.CountAsync(q => q.OperatorId == id, cancellationToken));

        context.Operators.Remove(@operator);
        await context.SaveChangesAsync(cancellationToken);
    }

    private async Task<Operator> FindOperatorAsync(int id, CancellationToken cancellationToken) =>
        await context.Operators.FirstOrDefaultAsync(o => o.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Operator), id);

    private async Task ApplyAsync(Operator @operator, UpsertOperatorRequest request, CancellationToken cancellationToken)
    {
        var code = Required(request.Code, 50, "An operator needs a code.");
        var name = Required(request.Name, 100, "An operator needs a name.");
        if (request.Extension is < 0)
        {
            throw new BusinessRuleException("An extension cannot be negative.");
        }
        if (await context.Operators.AnyAsync(o => o.Id != @operator.Id && o.Code.ToLower() == code.ToLower(), cancellationToken))
        {
            throw new ConflictException($"There is already an operator with the code '{code}'.");
        }

        @operator.Code = code;
        @operator.Name = name;
        @operator.Extension = request.Extension;
        @operator.Email = Email(request.Email);
        @operator.Active = request.Active;
    }

    private static OperatorDto ToDto(Operator o) => new(o.Id, o.Code, o.Name, o.Extension, o.Email, o.Active);

    // ---- client sources ------------------------------------------------------------------------

    /// <inheritdoc />
    public async Task<PagedResult<ClientSourceDto>> ListClientSourcesAsync(ReferenceListQuery query, CancellationToken cancellationToken = default)
    {
        var sources = context.ClientSources.AsQueryable();
        if (query.Active is { } active)
        {
            sources = sources.Where(s => s.Active == active);
        }
        if (query.SearchTerm is { } search)
        {
            var term = search.ToLower();
            sources = sources.Where(s => s.Description.ToLower().Contains(term));
        }
        return await sources.ToPageAsync(query, SourceSort,
            s => new ClientSourceDto(s.Id, s.Description, s.Active), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ClientSourceDto> CreateClientSourceAsync(UpsertClientSourceRequest request, CancellationToken cancellationToken = default)
    {
        var source = new ClientSource();
        await ApplyAsync(source, request, cancellationToken);
        context.ClientSources.Add(source);
        await context.SaveChangesAsync(cancellationToken);
        return ToDto(source);
    }

    /// <inheritdoc />
    public async Task<ClientSourceDto> UpdateClientSourceAsync(int id, UpsertClientSourceRequest request, CancellationToken cancellationToken = default)
    {
        var source = await FindClientSourceAsync(id, cancellationToken);
        await ApplyAsync(source, request, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
        return ToDto(source);
    }

    /// <inheritdoc />
    public async Task DeleteClientSourceAsync(int id, CancellationToken cancellationToken = default)
    {
        var source = await FindClientSourceAsync(id, cancellationToken);
        EnsureUnused(source.Description, await context.Clients.CountAsync(c => c.SourceId == id, cancellationToken));

        context.ClientSources.Remove(source);
        await context.SaveChangesAsync(cancellationToken);
    }

    private async Task<ClientSource> FindClientSourceAsync(int id, CancellationToken cancellationToken) =>
        await context.ClientSources.FirstOrDefaultAsync(s => s.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(ClientSource), id);

    private async Task ApplyAsync(ClientSource source, UpsertClientSourceRequest request, CancellationToken cancellationToken)
    {
        var description = Required(request.Description, 150, "A client source needs a description.");
        if (await context.ClientSources.AnyAsync(s => s.Id != source.Id && s.Description.ToLower() == description.ToLower(), cancellationToken))
        {
            throw new ConflictException($"There is already a client source called '{description}'.");
        }

        source.Description = description;
        source.Active = request.Active;
    }

    private static ClientSourceDto ToDto(ClientSource s) => new(s.Id, s.Description, s.Active);

    // ---- shared --------------------------------------------------------------------------------

    // A delete must see every record that could name the entry. Store-owned records are filtered to
    // the caller's stores, so a narrower view could miss one and the delete would blank it there.
    private async Task EnsureEveryStoreAsync(CancellationToken cancellationToken)
    {
        var stores = await context.Stores.Select(s => s.Id).ToListAsync(cancellationToken);
        var missing = stores.Except(context.Tenant.StoreIds).Count();
        if (missing > 0)
        {
            throw new BusinessRuleException(
                $"Deleting checks every store, and {missing} of the company's {stores.Count} stores are outside your current view. Work across all stores, with access to each, or retire the entry instead.");
        }
    }
}
