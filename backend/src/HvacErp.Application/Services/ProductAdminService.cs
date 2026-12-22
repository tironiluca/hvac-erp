using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Domain.Entities;
using static HvacErp.Application.Services.AdminInput;

namespace HvacErp.Application.Services;

/// <summary>
/// Default <see cref="IProductAdminService"/> over EF Core (the tenant filter keeps other companies out)
/// and the private document storage, which holds the photos.
/// </summary>
public class ProductAdminService(IAppDbContext context, IFileStorageService storage) : IProductAdminService
{
    /// <summary>The largest photo accepted, in bytes.</summary>
    public const int MaxPhotoBytes = 5_000_000;

    private const int ShortText = 100;
    private const int LongText = 500;

    private static readonly string[] Categories = [ProductCategories.Outdoor, ProductCategories.Indoor];

    private static readonly ListSort<Product> Sort = new ListSort<Product>(p => p.Id, "brand")
        .Add("brand", p => p.Brand, p => p.Model)
        .Add("model", p => p.Model)
        .Add("price", p => p.Price)
        .Add("stock", p => p.Stock);

    private static readonly Expression<Func<Product, ProductAdminDto>> ToDto = p => new ProductAdminDto(
        p.Id, p.PriceListId, p.PriceList.Description, p.Brand, p.Model, p.Category, p.Ean,
        p.Price, p.PricePrepared, p.PriceNotPrepared, p.IsHydronic, p.HydronicPrice, p.ExtraPrice,
        p.MaxBtu, p.Power, p.MaxLiters, p.RefrigerantGas, p.CoolingClass, p.HeatingClass, p.NoiseLevel, p.Wifi,
        p.Color, p.Dimensions, p.Filters, p.Accessories, p.RefWarranty, p.CoverCode,
        p.Stock, p.StockNotes, p.Location, p.PhotoId != null, p.Active);

    /// <inheritdoc />
    public async Task<PagedResult<ProductAdminDto>> ListAsync(ProductListQuery query, CancellationToken cancellationToken = default)
    {
        var products = context.Products.AsQueryable();
        if (query.Active is { } active)
        {
            products = products.Where(p => p.Active == active);
        }
        if (!string.IsNullOrWhiteSpace(query.Category))
        {
            var category = Category(query.Category);
            products = products.Where(p => p.Category == category);
        }
        if (query.PriceListId is { } priceListId)
        {
            products = products.Where(p => p.PriceListId == priceListId);
        }
        // Word by word, as the wizard's picker searches: "daikin 35" finds the 35 of that brand.
        foreach (var word in (query.SearchTerm ?? string.Empty).ToLowerInvariant()
                     .Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct().Take(5))
        {
            products = products.Where(p => p.Brand.ToLower().Contains(word)
                || p.Model.ToLower().Contains(word)
                || (p.Ean != null && p.Ean.Contains(word)));
        }
        return await products.ToPageAsync(query, Sort, ToDto, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<List<ProductPriceDto>> GetPricesAsync(int id, CancellationToken cancellationToken = default)
    {
        await FindAsync(id, cancellationToken);
        return await context.ProductPrices.Where(p => p.ProductId == id)
            .OrderByDescending(p => p.ValidFrom).ThenByDescending(p => p.Id)
            .Select(p => new ProductPriceDto(
                p.ValidFrom, p.Price, p.PricePrepared, p.PriceNotPrepared, p.HydronicPrice, p.ExtraPrice, p.ChangedBy))
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ProductAdminDto> CreateAsync(UpsertProductRequest request, CancellationToken cancellationToken = default)
    {
        var product = new Product();
        await ApplyAsync(product, request, cancellationToken);
        context.Products.Add(product);
        await context.SaveChangesAsync(cancellationToken);
        return await ReadAsync(product.Id, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ProductAdminDto> UpdateAsync(int id, UpsertProductRequest request, CancellationToken cancellationToken = default)
    {
        var product = await FindAsync(id, cancellationToken);
        await ApplyAsync(product, request, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
        return await ReadAsync(id, cancellationToken);
    }

    /// <inheritdoc />
    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var product = await FindAsync(id, cancellationToken);
        EnsureUnused($"{product.Brand} {product.Model}",
            await context.QuoteProducts.Where(l => l.ProductId == id).Select(l => l.QuoteId).Distinct().CountAsync(cancellationToken));

        var photo = product.PhotoId;
        context.Products.Remove(product);
        await context.SaveChangesAsync(cancellationToken);
        await DeleteFileAsync(photo, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ProductAdminDto> SetPhotoAsync(int id, Stream content, CancellationToken cancellationToken = default)
    {
        var product = await FindAsync(id, cancellationToken);

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        if (buffer.Length > MaxPhotoBytes)
        {
            throw new BusinessRuleException("The photo must be at most 5 MB.");
        }

        // What the file is comes from its bytes, not from the type or name the browser sent.
        var (contentType, extension) = UploadedFileInspector.DetectPhotoType(
                buffer.GetBuffer().AsSpan(0, (int)Math.Min(buffer.Length, UploadedFileInspector.HeaderLength)))
            ?? throw new BusinessRuleException("Unsupported image type. Use JPEG, PNG or WebP.");

        buffer.Position = 0;
        var replaced = product.PhotoId;
        // A new name each time: a link issued for the old photo never shows the new one.
        product.PhotoId = await storage.UploadAsync(
            $"products/{id}/{Guid.NewGuid():N}{extension}", buffer, contentType, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
        await DeleteFileAsync(replaced, cancellationToken);
        return await ReadAsync(id, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ProductAdminDto> RemovePhotoAsync(int id, CancellationToken cancellationToken = default)
    {
        var product = await FindAsync(id, cancellationToken);
        var removed = product.PhotoId;
        product.PhotoId = null;
        await context.SaveChangesAsync(cancellationToken);
        await DeleteFileAsync(removed, cancellationToken);
        return await ReadAsync(id, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<string> GetPhotoUrlAsync(int id, CancellationToken cancellationToken = default)
    {
        var product = await FindAsync(id, cancellationToken);
        return product.PhotoId is { } path
            ? await storage.CreateSignedUrlAsync(path, DocumentLinks.Lifetime, cancellationToken)
            : throw new NotFoundException("Product photo", id);
    }

    private async Task ApplyAsync(Product product, UpsertProductRequest request, CancellationToken cancellationToken)
    {
        var brand = Required(request.Brand, ShortText, "A product needs a brand.");
        var model = Required(request.Model, ShortText, "A product needs a model.");
        if (!await context.ProductPriceLists.AnyAsync(l => l.Id == request.PriceListId, cancellationToken))
        {
            throw new BusinessRuleException($"Price list {request.PriceListId} does not exist.");
        }

        // The same key the CSV import knows a product by.
        if (await context.Products.AnyAsync(p => p.Id != product.Id && p.PriceListId == request.PriceListId
                && p.Brand.ToLower() == brand.ToLower() && p.Model.ToLower() == model.ToLower(), cancellationToken))
        {
            throw new ConflictException($"The price list already has a '{brand} {model}'.");
        }

        product.PriceListId = request.PriceListId;
        product.Brand = brand;
        product.Model = model;
        product.Category = Category(request.Category);
        product.Ean = Optional(request.Ean, 13, "EAN");
        product.Price = Amount(request.Price, "price");
        product.PricePrepared = Amount(request.PricePrepared, "price for a prepared site");
        product.PriceNotPrepared = Amount(request.PriceNotPrepared, "price for a site not prepared");
        product.IsHydronic = request.IsHydronic;
        product.HydronicPrice = Amount(request.HydronicPrice, "hydronic price");
        product.ExtraPrice = Amount(request.ExtraPrice, "extra price");
        product.MaxBtu = Amount(request.MaxBtu, "maximum BTU");
        product.Power = Amount(request.Power, "power");
        product.MaxLiters = Amount(request.MaxLiters, "maximum litres");
        product.RefrigerantGas = Optional(request.RefrigerantGas, 20, "refrigerant gas");
        product.CoolingClass = Optional(request.CoolingClass, ShortText, "cooling class");
        product.HeatingClass = Optional(request.HeatingClass, ShortText, "heating class");
        product.NoiseLevel = Optional(request.NoiseLevel, ShortText, "noise level");
        product.Wifi = request.Wifi;
        product.Color = Optional(request.Color, ShortText, "colour");
        product.Dimensions = Optional(request.Dimensions, ShortText, "dimensions");
        product.Filters = Optional(request.Filters, LongText, "filters");
        product.Accessories = Optional(request.Accessories, LongText, "accessories");
        product.RefWarranty = Optional(request.RefWarranty, LongText, "warranty");
        product.CoverCode = Optional(request.CoverCode, ShortText, "cover code");
        product.Stock = request.Stock < 0 ? throw new BusinessRuleException("The stock cannot be negative.") : request.Stock;
        product.StockNotes = Optional(request.StockNotes, LongText, "stock notes");
        product.Location = Optional(request.Location, ShortText, "location");
        product.Active = request.Active;
    }

    private static string Category(string? value) =>
        Categories.FirstOrDefault(c => string.Equals(c, value?.Trim(), StringComparison.OrdinalIgnoreCase))
        ?? throw new BusinessRuleException($"The category is one of: {string.Join(", ", Categories)}.");

    private static decimal Amount(decimal value, string what) => Figure(NotNegative(value, what), what);

    private static decimal? Amount(decimal? value, string what) => value is { } given ? Amount(given, what) : null;

    private async Task<Product> FindAsync(int id, CancellationToken cancellationToken) =>
        await context.Products.FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
        ?? throw new NotFoundException(nameof(Product), id);

    private async Task<ProductAdminDto> ReadAsync(int id, CancellationToken cancellationToken) =>
        await context.Products.Where(p => p.Id == id).Select(ToDto).FirstAsync(cancellationToken);

    // The row is saved first: a file left behind is clutter, a row naming a deleted file is a broken
    // link. Best effort, so a storage hiccup does not fail the request.
    private async Task DeleteFileAsync(string? path, CancellationToken cancellationToken)
    {
        if (path is not null)
        {
            await storage.TryDeleteAsync(path, cancellationToken);
        }
    }
}
