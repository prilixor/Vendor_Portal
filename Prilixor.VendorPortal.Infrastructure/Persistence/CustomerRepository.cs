using Prilixor.VendorPortal.Application.Abstractions;
using Prilixor.VendorPortal.Application.Common;
using Prilixor.VendorPortal.Application.Customers;
using Prilixor.VendorPortal.Application.Onboarding;
using Prilixor.VendorPortal.Domain.Customers;
using Prilixor.VendorPortal.Domain.Options;
using Prilixor.VendorPortal.Domain.Vendors;
using Prilixor.Shared.Abstractions.DI;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;



namespace Prilixor.VendorPortal.Infrastructure.Persistence;



public sealed class CustomerRepository(
    ApplicationDbContext vendorDb,
    CustomerPortalDbContext customerDb,
    CommonPortalDbContext commonDb,
    IVendorFileUrlResolver fileUrlResolver,
    IOptions<RentalPricingOptions> rentalPricingOptions)
    : ICustomerRepository, IScopedService

{

    public Task<Customer?> GetCustomerByIdAsync(Guid customerId, CancellationToken cancellationToken) =>

        customerDb.Customers.FirstOrDefaultAsync(c => c.Id == customerId && !c.IsDeleted, cancellationToken);



    public Task<Customer?> GetCustomerByEmailAsync(string email, CancellationToken cancellationToken)
    {
        var normalized = CustomerEmail.Normalize(email);
        if (string.IsNullOrEmpty(normalized))
            return Task.FromResult<Customer?>(null);

        // Case/trim-insensitive match so legacy mixed-case / padded rows still collide.
        return customerDb.Customers.FirstOrDefaultAsync(
            c => c.Email != null
                 && !c.IsDeleted
                 && c.Email.Trim().ToLower() == normalized,
            cancellationToken);
    }

    public Task<Customer?> GetCustomerByPhoneAsync(string phoneNationalDigits, CancellationToken cancellationToken)
    {
        var phone = IndianMobilePhone.NormalizeDigits(phoneNationalDigits);
        if (string.IsNullOrEmpty(phone))
            return Task.FromResult<Customer?>(null);

        return customerDb.Customers.FirstOrDefaultAsync(
            c => c.Phone == phone && !c.IsDeleted,
            cancellationToken);
    }

    public Task<Customer?> GetCustomerByEmailVerificationTokenAsync(string token, CancellationToken cancellationToken)
    {
        var normalized = (token ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(normalized))
            return Task.FromResult<Customer?>(null);

        return customerDb.Customers.FirstOrDefaultAsync(
            c => c.EmailVerificationToken == normalized && !c.IsDeleted,
            cancellationToken);
    }



    public async Task AddCustomerAsync(Customer customer, CancellationToken cancellationToken) =>

        await customerDb.Customers.AddAsync(customer, cancellationToken);



    public Task UpdateCustomerAsync(Customer customer, CancellationToken cancellationToken)

    {

        customerDb.Customers.Update(customer);

        return Task.CompletedTask;

    }

    public Task<int> CountOpenOrdersForCustomerAsync(Guid customerId, CancellationToken cancellationToken) =>
        customerDb.CustomerRentalOrders.CountAsync(
            o => o.CustomerId == customerId && !o.IsDeleted &&
                 o.Status.ToLower() != "cancelled" &&
                 o.Status.ToLower() != "canceled" &&
                 o.Status.ToLower() != "returned" &&
                 o.Status.ToLower() != "bought_out" &&
                 o.Status.ToLower() != "completed",
            cancellationToken);

    public async Task<int> CountOpenOrdersForVendorAsync(Guid vendorId, CancellationToken cancellationToken)
    {
        var listingIds = await vendorDb.VendorProductListings
            .AsNoTracking()
            .Where(l => l.VendorId == vendorId && !l.IsDeleted)
            .Select(l => l.Id)
            .ToListAsync(cancellationToken);

        var openOrders = listingIds.Count == 0
            ? 0
            : await customerDb.CustomerRentalOrders.CountAsync(
                o => !o.IsDeleted &&
                     listingIds.Contains(o.VendorProductListingId) &&
                     o.Status.ToLower() != "cancelled" &&
                     o.Status.ToLower() != "canceled" &&
                     o.Status.ToLower() != "returned" &&
                     o.Status.ToLower() != "bought_out" &&
                     o.Status.ToLower() != "completed",
                cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var pendingOffers = await customerDb.CustomerOrderVendorOffers.CountAsync(
            x => x.VendorId == vendorId &&
                 !x.IsDeleted &&
                 (x.Status == "pending" || x.Status == "queued") &&
                 x.ExpiresAt > now,
            cancellationToken);

        return openOrders + pendingOffers;
    }



    public Task<List<CustomerAddress>> GetCustomerAddressesAsync(Guid customerId, CancellationToken cancellationToken) =>

        customerDb.CustomerAddresses

            .Where(a => a.CustomerId == customerId && !a.IsDeleted)

            .OrderByDescending(a => a.IsDefault)

            .ThenByDescending(a => a.CreatedOnUtc)

            .ToListAsync(cancellationToken);



    public Task<CustomerAddress?> GetCustomerAddressByIdAsync(Guid customerId, Guid addressId, CancellationToken cancellationToken) =>

        customerDb.CustomerAddresses.FirstOrDefaultAsync(

            a => a.Id == addressId && a.CustomerId == customerId && !a.IsDeleted,

            cancellationToken);



    public async Task AddCustomerAddressAsync(CustomerAddress address, CancellationToken cancellationToken) =>

        await customerDb.CustomerAddresses.AddAsync(address, cancellationToken);



    public Task UpdateCustomerAddressAsync(CustomerAddress address, CancellationToken cancellationToken)

    {

        customerDb.CustomerAddresses.Update(address);

        return Task.CompletedTask;

    }



    public async Task<List<CustomerCatalogListingDto>> GetPublicCatalogListingsAsync(

        string? categoryFilter,

        string? search,
        Guid? customerId,

        CancellationToken cancellationToken)

    {

        var q = vendorDb.VendorProductListings

            .AsNoTracking()

            .Include(l => l.Vendor)

            .ThenInclude(v => v.Profile)

            .Include(l => l.Images)

            .Include(l => l.Inventory)

            .Where(l =>

                !l.IsDeleted &&

                (EF.Functions.ILike(l.ListingStatus, "active") ||

                 EF.Functions.ILike(l.ListingStatus, "approved")) &&

                !l.Vendor.IsDeleted &&

                EF.Functions.ILike(l.Vendor.AccountStatus, "active"));



        if (!string.IsNullOrWhiteSpace(search))

        {

            var s = search.Trim();

            q = q.Where(l =>

                EF.Functions.ILike(l.ListingTitle, $"%{s}%") ||

                (l.Vendor.Profile != null && EF.Functions.ILike(l.Vendor.Profile.BusinessName, $"%{s}%")));

        }



        var rows = await q

            .OrderByDescending(l => l.CreatedOnUtc)

            .Take(1000)

            .ToListAsync(cancellationToken);

        var productQuery = commonDb.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.ProductImages)
            .Include(p => p.ChemicalProperty)
            .Include(p => p.Variants)
            .Include(p => p.RentalPricingPlans)
            .Where(p =>
                !p.IsDeleted &&
                p.IsActive &&
                p.Category != null &&
                !p.Category.IsDeleted &&
                p.Category.IsActive);

        if (!string.IsNullOrWhiteSpace(categoryFilter))
        {
            var cf = categoryFilter.Trim();
            productQuery = productQuery.Where(p =>
                p.Category != null &&
                p.Category.CategoryName == cf);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            productQuery = productQuery.Where(p =>
                EF.Functions.ILike(p.ProductName, $"%{s}%") ||
                (p.BrandName != null && EF.Functions.ILike(p.BrandName, $"%{s}%")) ||
                (p.ModelName != null && EF.Functions.ILike(p.ModelName, $"%{s}%")) ||
                (p.Category != null && EF.Functions.ILike(p.Category.CategoryName, $"%{s}%")));
        }

        var products = await productQuery.ToListAsync(cancellationToken);

        var productMap = products.ToDictionary(p => p.Id);

        IEnumerable<VendorProductListing> filtered = rows;
        if (!string.IsNullOrWhiteSpace(categoryFilter))
        {
            var cf = categoryFilter.Trim();
            filtered = filtered.Where(r =>
            {
                var categoryName = productMap.GetValueOrDefault(r.ProductId)?.Category?.CategoryName;
                return !string.IsNullOrWhiteSpace(categoryName) &&
                       string.Equals(categoryName, cf, StringComparison.OrdinalIgnoreCase);
            });
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            filtered = filtered.Where(r =>
            {
                var productName = productMap.GetValueOrDefault(r.ProductId)?.ProductName ?? string.Empty;
                return productName.Contains(s, StringComparison.OrdinalIgnoreCase) ||
                       r.ListingTitle.Contains(s, StringComparison.OrdinalIgnoreCase) ||
                       (r.Vendor.Profile?.BusinessName?.Contains(s, StringComparison.OrdinalIgnoreCase) ?? false);
            });
        }

        var filteredRows = filtered
            .Where(r => productMap.ContainsKey(r.ProductId))
            .OrderByDescending(r => r.CreatedOnUtc)
            .Take(500)
            .ToList();

        var variantAvailableSums = await GetVariantAvailableSumsAsync(
            filteredRows.Select(r => r.Id).Distinct().ToList(),
            cancellationToken);

        int Qty(VendorProductListing listing) =>
            ResolvePublicAvailableQuantity(
                listing,
                productMap.GetValueOrDefault(listing.ProductId),
                variantAvailableSums);

        CustomerAddress? sortingAddress = null;
        if (customerId.HasValue)
        {
            sortingAddress = await customerDb.CustomerAddresses
                .AsNoTracking()
                .Where(a =>
                    a.CustomerId == customerId.Value &&
                    !a.IsDeleted &&
                    a.Latitude.HasValue &&
                    a.Longitude.HasValue)
                .OrderByDescending(a => a.IsDefault)
                .ThenByDescending(a => a.CreatedOnUtc)
                .FirstOrDefaultAsync(cancellationToken);
        }

        var productAvailability = filteredRows
            .GroupBy(r => r.ProductId)
            .ToDictionary(
                g => g.Key,
                g => g.Sum(Qty));

        var representativeRows = filteredRows
            .GroupBy(r => r.ProductId)
            .Select(g =>
            {
                IOrderedEnumerable<VendorProductListing> ordered;
                if (sortingAddress is not null)
                {
                    ordered = g
                        .OrderBy(r =>
                        {
                            if (r.Vendor?.Profile?.Latitude is not decimal vendorLat || r.Vendor.Profile?.Longitude is not decimal vendorLng)
                                return decimal.MaxValue;
                            return CalculateDistanceKm(
                                sortingAddress.Latitude!.Value,
                                sortingAddress.Longitude!.Value,
                                vendorLat,
                                vendorLng);
                        })
                        .ThenByDescending(Qty)
                        .ThenByDescending(r => r.CreatedOnUtc);
                }
                else
                {
                    ordered = g
                        .OrderByDescending(Qty)
                        .ThenByDescending(r => r.CreatedOnUtc);
                }

                return ordered.First();
            })
            .ToList();

        var listingDtos = representativeRows.Select(l =>

        {

            var cat = productMap.GetValueOrDefault(l.ProductId)?.Category;

            var vendorName = l.Vendor.Profile?.BusinessName;

            if (string.IsNullOrWhiteSpace(vendorName))

                vendorName = l.Vendor.Email;

            var area = l.Vendor.Profile?.City is { Length: > 0 } c ? $"{c} region" : "Service area on request";

            var productPrimaryUrl = ResolvePrimaryProductImageUrl(productMap.GetValueOrDefault(l.ProductId)?.ProductImages ?? []);
            var primaryUrl = ResolvePrimaryListingImageUrl(l.Images) ?? productPrimaryUrl;
            var availableQuantity = Qty(l);
            var productTotalAvailableQuantity = productAvailability.GetValueOrDefault(l.ProductId, availableQuantity);
            var availabilityStatus = CatalogListingAvailability.ToStatus(productTotalAvailableQuantity);

            var product = productMap.GetValueOrDefault(l.ProductId);
            var (buyPrice, maxBuyPrice) = ResolveCatalogBuyPrices(product);

            return new CustomerCatalogListingDto(

                l.Id,

                string.IsNullOrWhiteSpace(product?.ProductName) ? l.ListingTitle : product.ProductName,

                vendorName ?? "Vendor",

                4.8m,

                area,

                cat?.CategoryName ?? "General",

                product?.DailyRent ?? l.DailyRent,

                product?.WeeklyRent ?? l.WeeklyRent,

                product?.MonthlyRent ?? l.MonthlyRent,

                product?.SecurityDeposit ?? l.SecurityDeposit,

                cat?.PrescriptionRequired ?? false,
                cat?.DepositRequired ?? false,
                l.ListingStatus,
                availableQuantity,
                productTotalAvailableQuantity,
                availabilityStatus,
                primaryUrl,
                buyPrice,
                product?.IsRentEnabled ?? true,
                product?.IsBuyEnabled ?? false,
                product?.ChemicalProperty?.CasNumber,
                product?.ChemicalProperty?.ChemicalFormula,
                product?.ChemicalProperty?.PurityPercentage,
                product?.ChemicalProperty?.MolecularWeight,
                product?.ChemicalProperty?.BaseUnit,
                cat?.IsChemical ?? false,
                maxBuyPrice);

        }).ToList();

        var listingDistanceMap = new Dictionary<Guid, decimal>();
        if (sortingAddress is not null)
        {
            foreach (var row in filteredRows)
            {
                if (row.Vendor?.Profile?.Latitude is not decimal vendorLat ||
                    row.Vendor.Profile?.Longitude is not decimal vendorLng)
                {
                    continue;
                }

                listingDistanceMap[row.Id] = CalculateDistanceKm(
                    sortingAddress.Latitude!.Value,
                    sortingAddress.Longitude!.Value,
                    vendorLat,
                    vendorLng);
            }
        }

        var combined = listingDtos
            .OrderBy(x => x.CategoryName)
            .ThenBy(x => x.Title)
            .ToList();

        if (sortingAddress is not null)
        {
            combined = combined
                .OrderBy(x => x.AvailableQuantity > 0 ? 0 : 1)
                .ThenBy(x => listingDistanceMap.TryGetValue(x.Id, out var d) ? d : decimal.MaxValue)
                .ThenBy(x => x.CategoryName)
                .ThenBy(x => x.Title)
                .ToList();
        }

        return combined.Take(500).ToList();

    }

    public async Task<CustomerCatalogListingSummariesResult> SearchPublicCatalogListingSummariesAsync(
        CustomerCatalogListingSummaryQuerySpec spec,
        CancellationToken cancellationToken)
    {
        var page = Math.Max(1, spec.Page);
        var pageSize = Math.Clamp(spec.PageSize, 1, 50);
        var empty = new CustomerCatalogListingSummariesResult
        {
            Items = [],
            TotalCount = 0,
            Page = page,
            PageSize = pageSize,
            AllCount = 0,
            CategoryCounts = [],
        };

        HashSet<Guid>? favoriteListingIds = null;
        CustomerAddress? sortingAddress = null;
        if (spec.CustomerId.HasValue)
        {
            if (spec.FavoritesOnly)
            {
                var favoriteIds = await customerDb.CustomerFavorites
                    .AsNoTracking()
                    .Where(f => f.CustomerId == spec.CustomerId.Value)
                    .Select(f => f.VendorProductListingId)
                    .ToListAsync(cancellationToken);
                favoriteListingIds = favoriteIds.ToHashSet();
                if (favoriteListingIds.Count == 0)
                    return empty;
            }

            sortingAddress = await customerDb.CustomerAddresses
                .AsNoTracking()
                .Where(a =>
                    a.CustomerId == spec.CustomerId.Value &&
                    !a.IsDeleted &&
                    a.Latitude.HasValue &&
                    a.Longitude.HasValue)
                .OrderByDescending(a => a.IsDefault)
                .ThenByDescending(a => a.CreatedOnUtc)
                .FirstOrDefaultAsync(cancellationToken);
        }
        else if (spec.FavoritesOnly)
        {
            return empty;
        }

        var productQuery = commonDb.Products
            .AsNoTracking()
            .Where(p =>
                !p.IsDeleted &&
                p.IsActive &&
                p.Category != null &&
                !p.Category.IsDeleted &&
                p.Category.IsActive);

        if (spec.IsChemical.HasValue)
        {
            var isChemical = spec.IsChemical.Value;
            productQuery = productQuery.Where(p => p.Category!.IsChemical == isChemical);
        }

        if (!string.IsNullOrWhiteSpace(spec.Search))
        {
            var s = spec.Search.Trim();
            productQuery = productQuery.Where(p =>
                EF.Functions.ILike(p.ProductName, $"%{s}%") ||
                (p.BrandName != null && EF.Functions.ILike(p.BrandName, $"%{s}%")) ||
                (p.ModelName != null && EF.Functions.ILike(p.ModelName, $"%{s}%")) ||
                (p.Category != null && EF.Functions.ILike(p.Category.CategoryName, $"%{s}%")));
        }

        var products = await productQuery
            .Select(p => new CatalogProductSummaryRow(
                p.Id,
                p.ProductName,
                p.DailyRent,
                p.WeeklyRent,
                p.MonthlyRent,
                p.SecurityDeposit,
                p.BuyPrice,
                p.IsRentEnabled,
                p.IsBuyEnabled,
                p.Category!.CategoryName,
                p.Category.IsChemical,
                p.Category.DepositRequired,
                p.ChemicalProperty != null ? p.ChemicalProperty.BaseUnit : null))
            .ToListAsync(cancellationToken);

        if (products.Count == 0)
            return empty;

        var productMap = products.ToDictionary(p => p.Id);
        var productIds = productMap.Keys.ToList();

        var listingQuery = vendorDb.VendorProductListings
            .AsNoTracking()
            .Where(l =>
                !l.IsDeleted &&
                productIds.Contains(l.ProductId) &&
                (EF.Functions.ILike(l.ListingStatus, "active") ||
                 EF.Functions.ILike(l.ListingStatus, "approved")) &&
                !l.Vendor.IsDeleted &&
                EF.Functions.ILike(l.Vendor.AccountStatus, "active"));

        if (favoriteListingIds is not null)
        {
            listingQuery = listingQuery.Where(l => favoriteListingIds.Contains(l.Id));
        }

        var listingRows = await listingQuery
            .Select(l => new CatalogListingSummaryRow(
                l.Id,
                l.ProductId,
                l.ListingTitle,
                l.ListingStatus,
                l.CreatedOnUtc,
                l.Inventory != null ? l.Inventory.AvailableQuantity : l.AvailableQuantity,
                l.Vendor.Profile != null ? l.Vendor.Profile.Latitude : null,
                l.Vendor.Profile != null ? l.Vendor.Profile.Longitude : null))
            .ToListAsync(cancellationToken);

        if (listingRows.Count == 0)
            return empty;

        var variantAvailableSums = await GetVariantAvailableSumsAsync(
            listingRows.Select(r => r.Id).Distinct().ToList(),
            cancellationToken);

        int Qty(CatalogListingSummaryRow listing)
        {
            var product = productMap.GetValueOrDefault(listing.ProductId);
            var isChemical = product?.IsChemical == true || !string.IsNullOrWhiteSpace(product?.BaseUnit);
            int? variantSum = variantAvailableSums.TryGetValue(listing.Id, out var sum) ? sum : null;
            return CatalogListingAvailability.ResolveAvailableQuantity(isChemical, listing.AvailableQuantity, variantSum);
        }

        var productAvailability = listingRows
            .GroupBy(r => r.ProductId)
            .ToDictionary(g => g.Key, g => g.Sum(Qty));

        var representatives = listingRows
            .GroupBy(r => r.ProductId)
            .Select(g =>
            {
                IOrderedEnumerable<CatalogListingSummaryRow> ordered = sortingAddress is not null
                    ? g
                        .OrderBy(r =>
                        {
                            if (r.VendorLatitude is not decimal vendorLat || r.VendorLongitude is not decimal vendorLng)
                                return decimal.MaxValue;
                            return CalculateDistanceKm(
                                sortingAddress.Latitude!.Value,
                                sortingAddress.Longitude!.Value,
                                vendorLat,
                                vendorLng);
                        })
                        .ThenByDescending(Qty)
                        .ThenByDescending(r => r.CreatedOnUtc)
                    : g
                        .OrderByDescending(Qty)
                        .ThenByDescending(r => r.CreatedOnUtc);

                return ordered.First();
            })
            .ToList();

        var stock = spec.Stock?.Trim().ToLowerInvariant();
        if (stock is "low_stock" or "out_of_stock")
        {
            representatives = representatives
                .Where(r => CatalogListingAvailability.ToStatus(productAvailability.GetValueOrDefault(r.ProductId)) == stock)
                .ToList();
        }

        var categoryCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in representatives)
        {
            var name = productMap.GetValueOrDefault(row.ProductId)?.CategoryName?.Trim();
            if (string.IsNullOrWhiteSpace(name))
                continue;
            categoryCounts[name] = categoryCounts.GetValueOrDefault(name) + 1;
        }

        var allCount = representatives.Count;
        if (!string.IsNullOrWhiteSpace(spec.Category))
        {
            var categoryName = spec.Category.Trim();
            representatives = representatives
                .Where(r =>
                {
                    var name = productMap.GetValueOrDefault(r.ProductId)?.CategoryName;
                    return !string.IsNullOrWhiteSpace(name) &&
                           string.Equals(name, categoryName, StringComparison.OrdinalIgnoreCase);
                })
                .ToList();
        }

        IEnumerable<CatalogListingSummaryRow> sorted = representatives;
        if (sortingAddress is not null)
        {
            sorted = representatives
                .OrderBy(r => Qty(r) > 0 ? 0 : 1)
                .ThenBy(r =>
                {
                    if (r.VendorLatitude is not decimal vendorLat || r.VendorLongitude is not decimal vendorLng)
                        return decimal.MaxValue;
                    return CalculateDistanceKm(
                        sortingAddress.Latitude!.Value,
                        sortingAddress.Longitude!.Value,
                        vendorLat,
                        vendorLng);
                })
                .ThenBy(r => productMap.GetValueOrDefault(r.ProductId)?.CategoryName ?? "")
                .ThenBy(r => productMap.GetValueOrDefault(r.ProductId)?.ProductName ?? r.ListingTitle);
        }
        else
        {
            sorted = representatives
                .OrderBy(r => productMap.GetValueOrDefault(r.ProductId)?.CategoryName ?? "")
                .ThenBy(r => productMap.GetValueOrDefault(r.ProductId)?.ProductName ?? r.ListingTitle);
        }

        var orderedRows = sorted.ToList();
        var totalCount = orderedRows.Count;
        var pageRows = orderedRows.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        if (pageRows.Count == 0)
        {
            return new CustomerCatalogListingSummariesResult
            {
                Items = [],
                TotalCount = totalCount,
                Page = page,
                PageSize = pageSize,
                AllCount = allCount,
                CategoryCounts = categoryCounts,
            };
        }

        var pageProductIds = pageRows.Select(r => r.ProductId).Distinct().ToList();
        var pageListingIds = pageRows.Select(r => r.Id).ToList();

        var variantPrices = await commonDb.Set<ProductVariant>()
            .AsNoTracking()
            .Where(v => pageProductIds.Contains(v.ProductId) && v.IsActive && v.BuyPrice > 0)
            .Select(v => new { v.ProductId, v.BuyPrice })
            .ToListAsync(cancellationToken);
        var variantPriceLookup = variantPrices
            .GroupBy(v => v.ProductId)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var min = g.Min(x => x.BuyPrice);
                    var max = g.Max(x => x.BuyPrice);
                    return (Min: min, Max: max > min ? max : (decimal?)null);
                });

        var listingImages = await vendorDb.VendorProductImages
            .AsNoTracking()
            .Where(i => pageListingIds.Contains(i.VendorProductListingId) && !i.IsDeleted)
            .Select(i => new CatalogImageRow(i.VendorProductListingId, i.ImageUrl, i.ThumbnailUrl, i.IsPrimary, i.DisplayOrder))
            .ToListAsync(cancellationToken);
        var listingImageLookup = listingImages
            .GroupBy(i => i.OwnerId)
            .ToDictionary(g => g.Key, g => PickPrimaryImageUrl(g));

        var productImages = await commonDb.ProductImages
            .AsNoTracking()
            .Where(i => pageProductIds.Contains(i.ProductId) && !i.IsDeleted)
            .Select(i => new CatalogImageRow(i.ProductId, i.ImageUrl, i.ThumbnailUrl, i.IsPrimary, i.DisplayOrder))
            .ToListAsync(cancellationToken);
        var productImageLookup = productImages
            .GroupBy(i => i.OwnerId)
            .ToDictionary(g => g.Key, g => PickPrimaryImageUrl(g));

        var items = pageRows.Select(row =>
        {
            var product = productMap[row.ProductId];
            var availableQuantity = Qty(row);
            var productTotal = productAvailability.GetValueOrDefault(row.ProductId, availableQuantity);
            decimal? buyPrice = product.BuyPrice;
            decimal? maxBuyPrice = null;
            if (variantPriceLookup.TryGetValue(row.ProductId, out var prices))
            {
                buyPrice = prices.Min;
                maxBuyPrice = prices.Max;
            }

            return new CustomerCatalogListingDto(
                row.Id,
                string.IsNullOrWhiteSpace(product.ProductName) ? row.ListingTitle : product.ProductName,
                "Vendor",
                0m,
                string.Empty,
                product.CategoryName,
                product.DailyRent,
                product.WeeklyRent,
                product.MonthlyRent,
                product.SecurityDeposit,
                false,
                product.DepositRequired,
                row.ListingStatus,
                availableQuantity,
                productTotal,
                CatalogListingAvailability.ToStatus(productTotal),
                listingImageLookup.GetValueOrDefault(row.Id) ?? productImageLookup.GetValueOrDefault(row.ProductId),
                buyPrice,
                product.IsRentEnabled,
                product.IsBuyEnabled,
                null,
                null,
                null,
                null,
                product.BaseUnit,
                product.IsChemical,
                maxBuyPrice);
        }).ToList();

        return new CustomerCatalogListingSummariesResult
        {
            Items = items,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize,
            AllCount = allCount,
            CategoryCounts = categoryCounts,
        };
    }

    private sealed record CatalogProductSummaryRow(
        Guid Id,
        string ProductName,
        decimal DailyRent,
        decimal WeeklyRent,
        decimal MonthlyRent,
        decimal SecurityDeposit,
        decimal? BuyPrice,
        bool IsRentEnabled,
        bool IsBuyEnabled,
        string CategoryName,
        bool IsChemical,
        bool DepositRequired,
        string? BaseUnit);

    private sealed record CatalogListingSummaryRow(
        Guid Id,
        Guid ProductId,
        string ListingTitle,
        string ListingStatus,
        DateTimeOffset CreatedOnUtc,
        int AvailableQuantity,
        decimal? VendorLatitude,
        decimal? VendorLongitude);

    private sealed record CatalogImageRow(
        Guid OwnerId,
        string ImageUrl,
        string? ThumbnailUrl,
        bool IsPrimary,
        int DisplayOrder);

    private string? PickPrimaryImageUrl(IEnumerable<CatalogImageRow> images)
    {
        var primary = images
            .OrderByDescending(i => i.IsPrimary)
            .ThenBy(i => i.DisplayOrder)
            .FirstOrDefault();
        return primary is null ? null : ResolveStoredImageUrl(primary.ImageUrl, primary.ThumbnailUrl);
    }

    public async Task<List<CustomerCatalogListingDto>> GetRelatedCatalogListingsAsync(
        Guid listingId,
        int limit,
        Guid? customerId,
        CancellationToken cancellationToken)
    {
        var fullCatalog = await GetPublicCatalogListingsAsync(null, null, customerId, cancellationToken);
        if (fullCatalog is null || fullCatalog.Count == 0)
            return [];

        var target = fullCatalog.FirstOrDefault(x => x.Id == listingId);
        if (target is null)
            return [];

        var targetCategory = target.CategoryName;
        var targetIsChemical = target.IsChemical;
        var maxLimit = Math.Clamp(limit, 1, 10);

        var sameTypeCandidates = fullCatalog
            .Where(x => x.Id != listingId &&
                        !string.Equals(x.Title, target.Title, StringComparison.OrdinalIgnoreCase) &&
                        x.IsChemical == targetIsChemical)
            .ToList();

        var related = sameTypeCandidates
            .Where(x => !string.IsNullOrWhiteSpace(x.CategoryName) &&
                        string.Equals(x.CategoryName, targetCategory, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(x => x.AvailableQuantity > 0 ? 1 : 0)
            .ThenBy(x => x.Title)
            .Take(maxLimit)
            .ToList();

        if (related.Count < maxLimit)
        {
            var sameCategoryIds = related.Select(x => x.Id).ToHashSet();
            var remainingSlots = maxLimit - related.Count;

            var fallbackSameTypeItems = sameTypeCandidates
                .Where(x => !sameCategoryIds.Contains(x.Id))
                .OrderByDescending(x => x.AvailableQuantity > 0 ? 1 : 0)
                .ThenBy(x => x.Title)
                .Take(remainingSlots);

            related.AddRange(fallbackSameTypeItems);
        }

        return related;
    }

    private static decimal CalculateDistanceKm(decimal lat1, decimal lon1, decimal lat2, decimal lon2)
    {
        const double earthRadiusKm = 6371d;
        static double ToRadians(decimal angle) => (double)angle * Math.PI / 180d;

        var dLat = ToRadians(lat2 - lat1);
        var dLon = ToRadians(lon2 - lon1);
        var a =
            Math.Sin(dLat / 2d) * Math.Sin(dLat / 2d) +
            Math.Cos(ToRadians(lat1)) * Math.Cos(ToRadians(lat2)) *
            Math.Sin(dLon / 2d) * Math.Sin(dLon / 2d);
        a = Math.Max(0d, Math.Min(1d, a));
        var c = 2d * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1d - a));
        return decimal.Round((decimal)(earthRadiusKm * c), 2, MidpointRounding.AwayFromZero);
    }



    public async Task<VendorProductListingAggregate?> GetListingForCustomerAsync(Guid listingId, CancellationToken cancellationToken)

    {

        var l = await vendorDb.VendorProductListings

            .Include(x => x.Vendor).ThenInclude(v => v.Profile)

            .Include(x => x.Images)

            .Include(x => x.Inventory)

            .FirstOrDefaultAsync(x => x.Id == listingId && !x.IsDeleted, cancellationToken);



        if (l is null) return null;



        var product = await commonDb.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.ProductImages)
            .Include(p => p.ProductDocuments)
            .Include(p => p.ChemicalProperty)
            .Include(p => p.Variants)
            .Include(p => p.RentalPricingPlans)
            .FirstOrDefaultAsync(p => p.Id == l.ProductId && !p.IsDeleted, cancellationToken);
        if (product is null)
        {
            return null;
        }

        // Load per-variant (SKU) stock for chemical listings
        var variantInventory = await vendorDb.VendorVariantInventories
            .AsNoTracking()
            .Where(vi => vi.VendorProductListingId == listingId)
            .ToListAsync(cancellationToken);

        var liveIcons = await GetLiveRentalDurationIconsAsync(cancellationToken);
        var durationMasters = await GetActiveRentalDurationMastersAsync(cancellationToken);
        var isChemical = product.Category?.IsChemical == true || product.ChemicalProperty != null;
        var (productTotal, marketplaceVariants) = await LoadMarketplaceAvailabilityAsync(
            l.ProductId,
            isChemical,
            cancellationToken);
        var priceOverrides = await LoadListingPriceOverridesAsync([l.Id], cancellationToken);
        return ToAggregate(
            l,
            product,
            variantInventory,
            liveIcons,
            durationMasters,
            productTotal,
            marketplaceVariants,
            priceOverrides.GetValueOrDefault(l.Id));
    }

    public async Task<List<VendorProductListingAggregate>> GetCandidateListingsByProductIdAsync(Guid productId, CancellationToken cancellationToken)
    {
        var product = await commonDb.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.ProductImages)
            .Include(p => p.ProductDocuments)
            .Include(p => p.ChemicalProperty)
            .Include(p => p.Variants)
            .Include(p => p.RentalPricingPlans)
            .FirstOrDefaultAsync(p => p.Id == productId && !p.IsDeleted, cancellationToken);
        if (product is null)
        {
            return [];
        }

        var listings = await vendorDb.VendorProductListings
            .AsNoTracking()
            .Include(x => x.Vendor).ThenInclude(v => v.Profile)
            .Include(x => x.Images)
            .Include(x => x.Inventory)
            .Where(x =>
                x.ProductId == productId &&
                !x.IsDeleted &&
                !x.Vendor.IsDeleted &&
                (EF.Functions.ILike(x.ListingStatus, "active") || EF.Functions.ILike(x.ListingStatus, "approved")) &&
                EF.Functions.ILike(x.Vendor.AccountStatus, "active"))
            .ToListAsync(cancellationToken);

        var liveIcons = await GetLiveRentalDurationIconsAsync(cancellationToken);
        var durationMasters = await GetActiveRentalDurationMastersAsync(cancellationToken);
        var listingIds = listings.Select(l => l.Id).ToList();
        var variantRows = listingIds.Count == 0
            ? new List<Prilixor.VendorPortal.Domain.Vendors.VendorVariantInventory>()
            : await vendorDb.VendorVariantInventories
                .AsNoTracking()
                .Where(vi => listingIds.Contains(vi.VendorProductListingId))
                .ToListAsync(cancellationToken);
        var variantByListing = variantRows
            .GroupBy(vi => vi.VendorProductListingId)
            .ToDictionary(g => g.Key, g => g.ToList());
        var priceOverrides = await LoadListingPriceOverridesAsync(listingIds, cancellationToken);
        return listings.Select(l => ToAggregate(
            l,
            product,
            variantByListing.GetValueOrDefault(l.Id) ?? [],
            liveIcons,
            durationMasters,
            priceOverride: priceOverrides.GetValueOrDefault(l.Id))).ToList();
    }



    public async Task AddCustomerRentalOrderAsync(CustomerRentalOrder order, CancellationToken cancellationToken) =>

        await customerDb.CustomerRentalOrders.AddAsync(order, cancellationToken);



    /// <summary>
    /// A dispatch failure that was later renamed to cancelled, with no vendor ever accepting,
    /// is put back to dispatch_failed so the pages keep one status.
    /// </summary>
    private async Task RestoreDispatchFailedLabelsAsync(CancellationToken cancellationToken)
    {
        var ids = await customerDb.CustomerRentalOrders
            .Where(o => !o.IsDeleted && (o.Status == "cancelled" || o.Status == "canceled"))
            .Where(o => customerDb.CustomerOrderCancellationRefunds.Any(r =>
                r.CustomerRentalOrderId == o.Id
                && !r.IsDeleted
                && r.Outcome == CancellationOutcomes.DispatchFailed))
            .Where(o => !customerDb.CustomerOrderVendorOffers.Any(f =>
                f.CustomerRentalOrderId == o.Id
                && !f.IsDeleted
                && f.Status == SequentialDispatchRules.Accepted))
            .Select(o => o.Id)
            .ToListAsync(cancellationToken);

        if (ids.Count == 0)
            return;

        var now = DateTime.UtcNow;
        await customerDb.CustomerRentalOrders
            .Where(o => ids.Contains(o.Id))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(o => o.Status, "dispatch_failed")
                    .SetProperty(o => o.ModifiedOnUtc, now),
                cancellationToken);
    }

    public async Task<List<CustomerRentalOrderWithListing>> GetCustomerOrdersAsync(Guid customerId, CancellationToken cancellationToken)

    {
        await RestoreDispatchFailedLabelsAsync(cancellationToken);

        var orders = await customerDb.CustomerRentalOrders

            .AsNoTracking()

            .Where(o => o.CustomerId == customerId && !o.IsDeleted)

            .OrderByDescending(o => o.CreatedOnUtc)

            .ToListAsync(cancellationToken);



        var map = await LoadListingsWithVendorAsync(orders.ConvertAll(o => o.VendorProductListingId), cancellationToken);
        var productMap = await LoadProductsWithImagesAsync(map.Values.Select(l => l.ProductId), cancellationToken);

        var results = orders.ConvertAll(o =>
        {
            var listing = map.GetValueOrDefault(o.VendorProductListingId);
            var img = ResolveOrderPrimaryImageUrl(listing, productMap);
            return new CustomerRentalOrderWithListing(o, listing, img);
        });
        var withMedical = await AttachMedicalReferencesAsync(results, cancellationToken);
        return await AttachVariantDescriptionsAsync(withMedical, cancellationToken);
    }

    public async Task<CustomerOrderListResult> SearchCustomerOrderSummariesAsync(
        CustomerOrderListQuerySpec spec,
        CancellationToken cancellationToken)
    {
        var page = Math.Max(1, spec.Page);
        var pageSize = Math.Clamp(spec.PageSize, 1, 50);
        var search = spec.Search?.Trim() ?? string.Empty;
        var status = string.IsNullOrWhiteSpace(spec.Status) ? "All" : spec.Status.Trim();

        var orders = await customerDb.CustomerRentalOrders
            .AsNoTracking()
            .Where(o => o.CustomerId == spec.CustomerId && !o.IsDeleted)
            .OrderByDescending(o => o.CreatedOnUtc)
            .ToListAsync(cancellationToken);

        var hints = await LoadAdminOrderListingHintsAsync(
            orders.Select(o => o.VendorProductListingId),
            cancellationToken);

        var (fromUtc, toUtc) = NormalizePlacedWindow(spec.FromUtc, spec.ToUtc);
        IEnumerable<CustomerRentalOrder> filtered = orders.Where(o => MatchesPlacedInstant(o.CreatedOnUtc, fromUtc, toUtc));
        if (!string.IsNullOrEmpty(search))
        {
            filtered = filtered.Where(o =>
                o.OrderNumber.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                o.Id.ToString().Contains(search, StringComparison.OrdinalIgnoreCase) ||
                (hints.TryGetValue(o.VendorProductListingId, out var hint) &&
                 hint.ListingTitle.Contains(search, StringComparison.OrdinalIgnoreCase)));
        }

        var searchable = filtered.ToList();
        var statusCounts = BuildCustomerStatusCounts(searchable);
        if (!string.Equals(status, "All", StringComparison.OrdinalIgnoreCase))
        {
            searchable = searchable.Where(o => MatchesCustomerStatusFilter(o.Status, status)).ToList();
        }

        var totalCount = searchable.Count;
        var pageOrders = searchable.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        var items = await MapCustomerOrderSummaryDtosAsync(pageOrders, hints, cancellationToken);

        return new CustomerOrderListResult
        {
            Items = items,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize,
            StatusCounts = statusCounts,
        };
    }

    public async Task<List<CustomerOrderDto>> GetCustomerOrderGroupAsync(
        Guid customerId,
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var current = await customerDb.CustomerRentalOrders
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == orderId && o.CustomerId == customerId && !o.IsDeleted, cancellationToken);
        if (current is null)
            return [];

        var baseNumber = CustomerOrderBaseNumber(current.OrderNumber);
        var orders = await customerDb.CustomerRentalOrders
            .AsNoTracking()
            .Where(o => o.CustomerId == customerId && !o.IsDeleted)
            .OrderByDescending(o => o.CreatedOnUtc)
            .ToListAsync(cancellationToken);
        var siblings = orders.Where(o => CustomerOrderBaseNumber(o.OrderNumber) == baseNumber).ToList();
        var hints = await LoadAdminOrderListingHintsAsync(
            siblings.Select(o => o.VendorProductListingId),
            cancellationToken);
        return await MapCustomerOrderSummaryDtosAsync(siblings, hints, cancellationToken);
    }

    public async Task<CustomerNotificationListResult> SearchCustomerNotificationSummariesAsync(
        Guid customerId,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);
        var query = customerDb.CustomerNotifications
            .AsNoTracking()
            .Where(n => n.CustomerId == customerId && !n.IsDeleted);

        var totalCount = await query.CountAsync(cancellationToken);
        var unreadCount = await query.CountAsync(n => n.ReadAt == null, cancellationToken);
        var rows = await query
            .OrderByDescending(n => n.CreatedOnUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new CustomerNotificationListResult
        {
            Items = rows.ConvertAll(CustomerNotificationMapping.ToDto),
            TotalCount = totalCount,
            UnreadCount = unreadCount,
            Page = page,
            PageSize = pageSize,
        };
    }

    public Task<int> CountUnreadCustomerNotificationsAsync(Guid customerId, CancellationToken cancellationToken) =>
        customerDb.CustomerNotifications
            .AsNoTracking()
            .CountAsync(n => n.CustomerId == customerId && !n.IsDeleted && n.ReadAt == null, cancellationToken);

    public async Task<HashSet<Guid>> GetExistingExpiringNotificationOrderIdsAsync(
        Guid customerId,
        IReadOnlyCollection<Guid> orderIds,
        CancellationToken cancellationToken)
    {
        if (orderIds.Count == 0)
            return [];

        var rows = await customerDb.CustomerNotifications
            .AsNoTracking()
            .Where(n =>
                n.CustomerId == customerId &&
                !n.IsDeleted &&
                n.NotificationType == CustomerNotificationTypes.OrderExpiringSoon &&
                n.RelatedOrderId.HasValue &&
                orderIds.Contains(n.RelatedOrderId.Value))
            .Select(n => n.RelatedOrderId!.Value)
            .ToListAsync(cancellationToken);
        return rows.ToHashSet();
    }

    public async Task<CustomerDashboardSummaryDto> GetCustomerDashboardSummaryAsync(
        Guid customerId,
        CancellationToken cancellationToken)
    {
        var live = customerDb.CustomerRentalOrders
            .AsNoTracking()
            .Where(o => o.CustomerId == customerId && !o.IsDeleted);

        var activeRentals = await live.CountAsync(o => o.Status.ToLower() == "active", cancellationToken);
        var activeTotal = await live
            .Where(o => o.Status.ToLower() == "active")
            .SumAsync(o => (decimal?)o.TotalAmount, cancellationToken) ?? 0;
        var upcomingDeliveries = await live.CountAsync(
            o =>
                o.Status.ToLower() == "pending" ||
                o.Status.ToLower() == "awaiting_vendor_acceptance" ||
                o.Status.ToLower() == "confirmed" ||
                o.Status.ToLower() == "in_transit",
            cancellationToken);

        var recent = await live
            .OrderByDescending(o => o.CreatedOnUtc)
            .Take(5)
            .Select(o => new { o.Status, o.OrderNumber, o.VendorProductListingId })
            .ToListAsync(cancellationToken);
        var hints = await LoadAdminOrderListingHintsAsync(
            recent.Select(o => o.VendorProductListingId),
            cancellationToken);
        var activity = recent.Select(o => new CustomerDashboardActivityDto
        {
            Status = CustomerOrderStatusMapper.ToDisplay(o.Status),
            OrderNumber = o.OrderNumber,
            ListingTitle = hints.TryGetValue(o.VendorProductListingId, out var hint)
                ? hint.ListingTitle
                : "Listing",
        }).ToList();

        var inStock = await SearchPublicCatalogListingSummariesAsync(
            new CustomerCatalogListingSummaryQuerySpec { Page = 1, PageSize = 1, Stock = "all" },
            cancellationToken);
        var outOfStock = await SearchPublicCatalogListingSummariesAsync(
            new CustomerCatalogListingSummaryQuerySpec { Page = 1, PageSize = 1, Stock = "out_of_stock" },
            cancellationToken);

        return new CustomerDashboardSummaryDto
        {
            ActiveRentals = activeRentals,
            ActiveTotal = activeTotal,
            UpcomingDeliveries = upcomingDeliveries,
            InStockListings = Math.Max(0, inStock.AllCount - outOfStock.TotalCount),
            OutOfStockListings = outOfStock.TotalCount,
            RecentActivity = activity,
        };
    }

    public async Task<CustomerExpirationListResult> SearchCustomerExpirationSummariesAsync(
        Guid customerId,
        int withinDays,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);
        var days = Math.Clamp(withinDays, 1, 60);
        var fromDate = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var toDate = fromDate.AddDays(days);
        var rows = await GetExpiringOrdersForCustomerAsync(customerId, fromDate, toDate, cancellationToken);
        var dtos = rows.Select(r => ExpiringOrderMap(r, fromDate)).ToList();

        var groups = new List<CustomerExpirationGroupDto>();
        foreach (var row in dtos)
        {
            var baseNumber = CustomerOrderBaseNumber(row.OrderNumber);
            var group = groups.Find(g => g.BaseOrderNumber == baseNumber);
            if (group is null)
            {
                group = new CustomerExpirationGroupDto { BaseOrderNumber = baseNumber, Items = [] };
                groups.Add(group);
            }

            group.Items.Add(row);
        }

        var totalCount = groups.Count;
        var pageGroups = groups.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return new CustomerExpirationListResult
        {
            Items = pageGroups,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize,
        };
    }

    private static ExpiringOrderDto ExpiringOrderMap(ExpiringOrderAggregate row, DateOnly fromDate) =>
        new(
            row.OrderId,
            row.OrderNumber,
            row.CustomerName,
            row.VendorName,
            row.ListingTitle,
            row.Status,
            row.OrderType,
            row.EndDate,
            Math.Max(0, row.EndDate.DayNumber - fromDate.DayNumber),
            row.ListingPrimaryImageUrl);

    private static string CustomerOrderBaseNumber(string orderNumber)
    {
        var parts = orderNumber.Split('-', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length <= 3 ? orderNumber : string.Join("-", parts.Take(3));
    }

    private static Dictionary<string, int> BuildCustomerStatusCounts(IReadOnlyList<CustomerRentalOrder> orders)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["All"] = orders.Count,
            ["Pending"] = 0,
            ["Confirmed"] = 0,
            ["In transit"] = 0,
            ["Active"] = 0,
            ["Returned"] = 0,
            ["Cancelled"] = 0,
            ["Bought Out"] = 0,
        };
        foreach (var order in orders)
        {
            if (MatchesCustomerStatusFilter(order.Status, "Pending")) counts["Pending"]++;
            if (MatchesCustomerStatusFilter(order.Status, "Confirmed")) counts["Confirmed"]++;
            if (MatchesCustomerStatusFilter(order.Status, "In transit")) counts["In transit"]++;
            if (MatchesCustomerStatusFilter(order.Status, "Active")) counts["Active"]++;
            if (MatchesCustomerStatusFilter(order.Status, "Returned")) counts["Returned"]++;
            if (MatchesCustomerStatusFilter(order.Status, "Cancelled")) counts["Cancelled"]++;
            if (MatchesCustomerStatusFilter(order.Status, "Bought Out")) counts["Bought Out"]++;
        }

        return counts;
    }

    private static bool MatchesCustomerStatusFilter(string storedStatus, string filter)
    {
        var display = CustomerOrderStatusMapper.ToDisplay(storedStatus).Trim().ToLowerInvariant().Replace('_', ' ');
        return filter switch
        {
            "Pending" => display is "pending" or "awaiting vendor acceptance",
            "In transit" => display.Contains("transit"),
            "Cancelled" => display is "cancelled" or "canceled" or "dispatch failed",
            "Bought Out" => display is "bought out",
            _ => display == filter.Trim().ToLowerInvariant(),
        };
    }

    private async Task<List<CustomerOrderDto>> MapCustomerOrderSummaryDtosAsync(
        List<CustomerRentalOrder> orders,
        Dictionary<Guid, (string ListingTitle, string VendorName)> hints,
        CancellationToken cancellationToken)
    {
        if (orders.Count == 0)
            return [];

        var map = await LoadListingsWithVendorAsync(orders.ConvertAll(o => o.VendorProductListingId), cancellationToken);
        var productMap = await LoadProductsWithImagesAsync(map.Values.Select(l => l.ProductId), cancellationToken);
        var items = new List<CustomerOrderDto>(orders.Count);
        foreach (var o in orders)
        {
            hints.TryGetValue(o.VendorProductListingId, out var hint);
            var listing = map.GetValueOrDefault(o.VendorProductListingId);
            var image = ResolveOrderPrimaryImageUrl(listing, productMap);
            var prescriptionRequired = listing is not null
                && productMap.TryGetValue(listing.ProductId, out var product)
                && (product.Category?.PrescriptionRequired ?? false);
            items.Add(new CustomerOrderDto(
                o.Id,
                o.OrderNumber,
                o.VendorProductListingId,
                string.IsNullOrWhiteSpace(hint.ListingTitle) ? "Listing" : hint.ListingTitle,
                string.IsNullOrWhiteSpace(hint.VendorName) ? "Vendor" : hint.VendorName,
                listing?.VendorId ?? Guid.Empty,
                CustomerOrderStatusMapper.ToDisplay(o.Status),
                o.StartDate,
                o.EndDate,
                o.TotalAmount,
                o.DepositAmount,
                o.ServiceFeeAmount,
                o.DistanceFeeAmount,
                o.ExpressFeeAmount,
                o.GstAmount,
                o.OrderType,
                o.Quantity,
                o.RentalDays,
                o.RentalPeriodUnit,
                image,
                ProductVariantId: o.ProductVariantId,
                RentalPricingPlanId: o.RentalPricingPlanId,
                RentalDurationLabel: o.RentalDurationLabel,
                RentalDurationDays: o.RentalDurationDays,
                RentalNormalPrice: o.RentalNormalPrice,
                RentalDiscountType: o.RentalDiscountType,
                RentalDiscountValue: o.RentalDiscountValue,
                RentalFinalPrice: o.RentalFinalPrice,
                IsExtended: o.IsExtended,
                DiscountCode: o.DiscountCode,
                DiscountAmount: o.DiscountAmount,
                PrescriptionRequired: prescriptionRequired));
        }

        var withReturns = await OrderReturnMapper.AttachAsync(this, items, cancellationToken);
        return await OrderCancellationMapper.AttachAsync(this, withReturns, cancellationToken);
    }

    public async Task<CustomerRentalOrderWithListing?> GetCustomerOrderAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken)
    {
        await RestoreDispatchFailedLabelsAsync(cancellationToken);

        var order = await customerDb.CustomerRentalOrders

            .FirstOrDefaultAsync(o => o.Id == orderId && o.CustomerId == customerId && !o.IsDeleted, cancellationToken);

        if (order is null) return null;



        var listing = await LoadListingWithVendorAsync(order.VendorProductListingId, cancellationToken);
        var productMap = listing is null
            ? null
            : await LoadProductsWithImagesAsync([listing.ProductId], cancellationToken);
        var img = ResolveOrderPrimaryImageUrl(listing, productMap);

        var withMedical = await AttachMedicalReferenceAsync(new CustomerRentalOrderWithListing(order, listing, img), cancellationToken);
        return await AttachVariantDescriptionAsync(withMedical, cancellationToken);
    }



    public async Task<CustomerRentalOrderWithListing?> GetCustomerOrderByNumberAsync(Guid customerId, string orderNumber, CancellationToken cancellationToken)

    {
        await RestoreDispatchFailedLabelsAsync(cancellationToken);

        var n = orderNumber.Trim();

        var order = await customerDb.CustomerRentalOrders

            .FirstOrDefaultAsync(o => o.CustomerId == customerId && o.OrderNumber == n && !o.IsDeleted, cancellationToken);

        if (order is null) return null;



        var listing = await LoadListingWithVendorAsync(order.VendorProductListingId, cancellationToken);
        var productMap = listing is null
            ? null
            : await LoadProductsWithImagesAsync([listing.ProductId], cancellationToken);
        var img = ResolveOrderPrimaryImageUrl(listing, productMap);

        var withMedical = await AttachMedicalReferenceAsync(new CustomerRentalOrderWithListing(order, listing, img), cancellationToken);
        return await AttachVariantDescriptionAsync(withMedical, cancellationToken);
    }



    public async Task<List<CustomerRentalOrderWithListing>> GetVendorOrdersAsync(Guid vendorId, string? status, CancellationToken cancellationToken)
    {
        await RestoreDispatchFailedLabelsAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var query = customerDb.CustomerRentalOrders
            .AsNoTracking()
            .Include(o => o.Customer)
            .Include(o => o.CustomerAddress)
            // Vendors never see unpaid checkout drafts; the order reaches them only after payment.
            .Where(o => !o.IsDeleted && o.Status.ToLower() != "awaiting_payment");

        if (!string.IsNullOrWhiteSpace(status))
        {
            var normalized = status.Trim().ToLowerInvariant();
            query = query.Where(o => o.Status.ToLower() == normalized);
        }

        var orders = await query
            .OrderByDescending(o => o.CreatedOnUtc)
            .Take(1000)
            .ToListAsync(cancellationToken);

        var pendingOffers = await customerDb.CustomerOrderVendorOffers
            .AsNoTracking()
            .Where(x =>
                x.VendorId == vendorId &&
                x.Status == "pending" &&
                !x.IsDeleted &&
                x.ExpiresAt > now)
            .OrderBy(x => x.OfferRank)
            .ToListAsync(cancellationToken);

        var pendingByOrder = pendingOffers
            .GroupBy(x => x.CustomerRentalOrderId)
            .ToDictionary(g => g.Key, g => g.First());

        var listingIds = orders
            .Select(o => o.VendorProductListingId)
            .Concat(pendingOffers.Select(x => x.VendorProductListingId))
            .Distinct()
            .ToList();

        var map = await LoadListingsWithVendorAsync(listingIds, cancellationToken);
        var productMap = await LoadProductsWithImagesAsync(map.Values.Select(l => l.ProductId), cancellationToken);
        var results = orders
            .Select(o =>
            {
                var isAwaiting = string.Equals(o.Status, "awaiting_vendor_acceptance", StringComparison.OrdinalIgnoreCase);
                if (isAwaiting)
                {
                    if (!pendingByOrder.TryGetValue(o.Id, out var pendingOffer))
                        return null;

                    var pendingListing = map.GetValueOrDefault(pendingOffer.VendorProductListingId) ?? map.GetValueOrDefault(o.VendorProductListingId);
                    var pendingImg = ResolveOrderPrimaryImageUrl(pendingListing, productMap);
                    return new CustomerRentalOrderWithListing(o, pendingListing, pendingImg);
                }

                var listing = map.GetValueOrDefault(o.VendorProductListingId);
                if (listing is null || listing.VendorId != vendorId)
                    return null;

                var img = ResolveOrderPrimaryImageUrl(listing, productMap);
                return new CustomerRentalOrderWithListing(o, listing, img);
            })
            .Where(x => x is not null)
            .Select(x => x!)
            .ToList();
            
        var withMedical = await AttachMedicalReferencesAsync(results, cancellationToken);
        return await AttachVariantDescriptionsAsync(withMedical, cancellationToken);
    }

    public async Task<VendorOrderListResult> SearchVendorOrderSummariesAsync(
        VendorOrderListQuerySpec spec,
        CancellationToken cancellationToken)
    {
        var page = Math.Max(1, spec.Page);
        var pageSize = Math.Clamp(spec.PageSize, 1, 50);
        var search = spec.Search?.Trim() ?? string.Empty;
        var status = string.IsNullOrWhiteSpace(spec.Status) ? "all" : spec.Status.Trim();
        var visible = await LoadVendorVisibleOrdersAsync(spec.VendorId, cancellationToken);
        var (fromUtc, toUtc) = NormalizePlacedWindow(spec.FromUtc, spec.ToUtc);

        IEnumerable<CustomerRentalOrderWithListing> filtered = visible.Where(row =>
            MatchesPlacedInstant(row.Order.CreatedOnUtc, fromUtc, toUtc));
        if (!string.IsNullOrEmpty(search))
        {
            filtered = filtered.Where(row =>
                row.Order.OrderNumber.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                row.Order.Id.ToString().Contains(search, StringComparison.OrdinalIgnoreCase) ||
                (row.Listing?.ListingTitle ?? "").Contains(search, StringComparison.OrdinalIgnoreCase) ||
                (row.Order.Customer?.FullName ?? "").Contains(search, StringComparison.OrdinalIgnoreCase) ||
                (row.Order.CustomerAddress?.City ?? "").Contains(search, StringComparison.OrdinalIgnoreCase));
        }

        var searchable = filtered.ToList();
        var statusCounts = BuildVendorStatusCounts(searchable);
        if (!string.Equals(status, "all", StringComparison.OrdinalIgnoreCase))
        {
            searchable = searchable.Where(row => MatchesVendorStatusFilter(row.Order.Status, status)).ToList();
        }

        var totalCount = searchable.Count;
        var pageRows = searchable.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        var orderIds = pageRows.ConvertAll(r => r.Order.Id);
        var assetTags = await GetCustomerOrderAssetTagsByOrderIdsAsync(orderIds, cancellationToken);
        var items = await OrderReturnMapper.AttachAsync(
            this,
            pageRows
                .Select(r => VendorOrderMapper.ToVendorOrderDto(
                    r,
                    assetTags.TryGetValue(r.Order.Id, out var tags) ? tags : null))
                .ToList(),
            cancellationToken);

        return new VendorOrderListResult
        {
            Items = items,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize,
            StatusCounts = statusCounts,
        };
    }

    public async Task<List<VendorOrderDto>> GetVendorOrderGroupAsync(
        Guid vendorId,
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var visible = await LoadVendorVisibleOrdersAsync(vendorId, cancellationToken);
        var current = visible.FirstOrDefault(r => r.Order.Id == orderId);
        if (current is null)
            return [];

        var baseNumber = CustomerOrderBaseNumber(current.Order.OrderNumber);
        var siblings = visible.Where(r => CustomerOrderBaseNumber(r.Order.OrderNumber) == baseNumber).ToList();
        var assetTags = await GetCustomerOrderAssetTagsByOrderIdsAsync(
            siblings.ConvertAll(r => r.Order.Id),
            cancellationToken);
        return await OrderReturnMapper.AttachAsync(
            this,
            siblings
                .Select(r => VendorOrderMapper.ToVendorOrderDto(
                    r,
                    assetTags.TryGetValue(r.Order.Id, out var tags) ? tags : null))
                .ToList(),
            cancellationToken);
    }

    public async Task<VendorExpirationListResult> SearchVendorExpirationSummariesAsync(
        Guid vendorId,
        int withinDays,
        string? search,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);
        var days = Math.Clamp(withinDays, 1, 60);
        var fromDate = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var toDate = fromDate.AddDays(days);
        var rows = await GetExpiringOrdersForVendorAsync(vendorId, fromDate, toDate, cancellationToken);
        var dtos = rows.Select(r => ExpiringOrderMap(r, fromDate)).ToList();
        var q = search?.Trim() ?? string.Empty;
        if (!string.IsNullOrEmpty(q))
        {
            dtos = dtos.Where(row =>
                row.OrderNumber.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                CustomerOrderBaseNumber(row.OrderNumber).Contains(q, StringComparison.OrdinalIgnoreCase) ||
                row.ListingTitle.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                row.CustomerName.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        var groups = new List<VendorExpirationGroupDto>();
        foreach (var row in dtos)
        {
            var baseNumber = CustomerOrderBaseNumber(row.OrderNumber);
            var group = groups.Find(g => g.BaseOrderNumber == baseNumber);
            if (group is null)
            {
                group = new VendorExpirationGroupDto { BaseOrderNumber = baseNumber, Items = [] };
                groups.Add(group);
            }

            group.Items.Add(row);
        }

        return new VendorExpirationListResult
        {
            Items = groups.Skip((page - 1) * pageSize).Take(pageSize).ToList(),
            TotalCount = groups.Count,
            Page = page,
            PageSize = pageSize,
        };
    }

    public async Task<VendorDispatchOfferListResult> SearchVendorDispatchOfferSummariesAsync(
        Guid vendorId,
        string? search,
        string? orderType,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);
        var now = DateTimeOffset.UtcNow;
        var offers = (await GetPendingVendorOffersAsync(vendorId, cancellationToken))
            .Where(o => IsOpenDispatchOffer(o, now))
            .ToList();
        if (offers.Count == 0)
        {
            return new VendorDispatchOfferListResult
            {
                Items = [],
                TotalCount = 0,
                PendingCount = 0,
                Page = page,
                PageSize = pageSize,
                TypeCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
                {
                    ["all"] = 0,
                    ["rent"] = 0,
                    ["buy"] = 0,
                },
            };
        }

        var orderIds = offers.Select(o => o.CustomerRentalOrderId).Distinct().ToList();
        var orders = await customerDb.CustomerRentalOrders
            .AsNoTracking()
            .Where(o => orderIds.Contains(o.Id) && !o.IsDeleted)
            .ToListAsync(cancellationToken);
        var orderMap = orders.ToDictionary(o => o.Id);
        var listingIds = offers.Select(o => o.VendorProductListingId).Distinct().ToList();
        var listings = await LoadListingsWithVendorAsync(listingIds, cancellationToken);
        var productMap = await LoadProductsWithImagesAsync(listings.Values.Select(l => l.ProductId), cancellationToken);

        var joined = offers
            .Select(o => orderMap.TryGetValue(o.CustomerRentalOrderId, out var order) ? (Offer: o, Order: order) : default)
            .Where(x => x.Order is not null
                && string.Equals(x.Order.Status, "awaiting_vendor_acceptance", StringComparison.OrdinalIgnoreCase))
            .ToList();
        var pendingCount = joined.Count(x =>
            string.Equals(x.Offer.Status, "pending", StringComparison.OrdinalIgnoreCase));

        var q = search?.Trim() ?? string.Empty;
        if (!string.IsNullOrEmpty(q))
        {
            joined = joined.Where(x =>
                x.Order.OrderNumber.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                (listings.GetValueOrDefault(x.Offer.VendorProductListingId)?.ListingTitle ?? "")
                    .Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        var typeCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["all"] = joined.Count(x => string.Equals(x.Offer.Status, "pending", StringComparison.OrdinalIgnoreCase)),
            ["rent"] = joined.Count(x =>
                string.Equals(x.Offer.Status, "pending", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(x.Order.OrderType, "rent", StringComparison.OrdinalIgnoreCase)),
            ["buy"] = joined.Count(x =>
                string.Equals(x.Offer.Status, "pending", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(x.Order.OrderType, "buy", StringComparison.OrdinalIgnoreCase)),
        };

        if (!string.IsNullOrWhiteSpace(orderType) &&
            !string.Equals(orderType, "all", StringComparison.OrdinalIgnoreCase))
        {
            var type = orderType.Trim().ToLowerInvariant();
            joined = joined.Where(x => string.Equals(x.Order.OrderType, type, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        var list = joined;
        var pageItems = list.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        var items = pageItems.ConvertAll(x =>
        {
            var listing = listings.GetValueOrDefault(x.Offer.VendorProductListingId);
            return new VendorDispatchOfferDto(
                x.Offer.Id,
                x.Order.Id,
                x.Order.OrderNumber,
                x.Offer.VendorProductListingId,
                listing?.ListingTitle ?? "Listing",
                x.Order.OrderType,
                x.Order.Quantity,
                x.Order.RentalDays,
                x.Offer.ExpiresAt,
                x.Offer.Status,
                x.Order.TotalAmount,
                x.Order.StartDate,
                x.Order.EndDate,
                ListingPrimaryImageUrl: ResolveOrderPrimaryImageUrl(listing, productMap),
                ProductVariantId: x.Order.ProductVariantId,
                RentalPeriodUnit: x.Order.RentalPeriodUnit,
                RentalPricingPlanId: x.Order.RentalPricingPlanId,
                RentalDurationLabel: x.Order.RentalDurationLabel,
                RentalDurationDays: x.Order.RentalDurationDays,
                RentalNormalPrice: x.Order.RentalNormalPrice,
                RentalDiscountType: x.Order.RentalDiscountType,
                RentalDiscountValue: x.Order.RentalDiscountValue,
                RentalFinalPrice: x.Order.RentalFinalPrice,
                VendorSubtotalAmount: x.Order.VendorSubtotalAmount);
        });

        return new VendorDispatchOfferListResult
        {
            Items = items,
            TotalCount = list.Count,
            PendingCount = pendingCount,
            Page = page,
            PageSize = pageSize,
            TypeCounts = typeCounts,
        };
    }

    public Task<int> CountPendingVendorDispatchOffersAsync(Guid vendorId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        return customerDb.CustomerOrderVendorOffers
            .AsNoTracking()
            .CountAsync(x =>
                x.VendorId == vendorId &&
                !x.IsDeleted &&
                x.Status == "pending" &&
                x.ExpiresAt > now &&
                customerDb.CustomerRentalOrders.Any(o =>
                    o.Id == x.CustomerRentalOrderId &&
                    !o.IsDeleted &&
                    o.Status == "awaiting_vendor_acceptance"),
                cancellationToken);
    }

    public async Task<VendorDashboardOrderStats> GetVendorDashboardOrderStatsAsync(
        Guid vendorId,
        CancellationToken cancellationToken)
    {
        var fromDate = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var toDate = fromDate.AddDays(7);
        var visible = await LoadVendorVisibleOrdersAsync(vendorId, cancellationToken);
        var pending = await CountPendingVendorDispatchOffersAsync(vendorId, cancellationToken);
        var expirations = await GetExpiringOrdersForVendorAsync(vendorId, fromDate, toDate, cancellationToken);
        return new VendorDashboardOrderStats
        {
            PendingRequestsCount = pending,
            ConfirmedOrdersCount = visible.Count(r => MatchesVendorStatusFilter(r.Order.Status, "confirmed")),
            InTransitOrdersCount = visible.Count(r => MatchesVendorStatusFilter(r.Order.Status, "in_transit")),
            DueReturnsCount = expirations.Count,
        };
    }

    private async Task<List<CustomerRentalOrderWithListing>> LoadVendorVisibleOrdersAsync(
        Guid vendorId,
        CancellationToken cancellationToken)
    {
        await RestoreDispatchFailedLabelsAsync(cancellationToken);
        var listingIds = await vendorDb.VendorProductListings
            .AsNoTracking()
            .Where(l => l.VendorId == vendorId && !l.IsDeleted)
            .Select(l => l.Id)
            .ToListAsync(cancellationToken);

        var now = DateTimeOffset.UtcNow;
        var pendingOffers = await customerDb.CustomerOrderVendorOffers
            .AsNoTracking()
            .Where(x =>
                x.VendorId == vendorId &&
                !x.IsDeleted &&
                x.Status == "pending" &&
                x.ExpiresAt > now)
            .ToListAsync(cancellationToken);
        var pendingByOrder = pendingOffers
            .GroupBy(x => x.CustomerRentalOrderId)
            .ToDictionary(g => g.Key, g => g.First());

        var pendingOrderIds = pendingByOrder.Keys.ToList();
        var orders = await customerDb.CustomerRentalOrders
            .AsNoTracking()
            .Include(o => o.Customer)
            .Include(o => o.CustomerAddress)
            .Where(o =>
                !o.IsDeleted &&
                o.Status.ToLower() != "awaiting_payment" &&
                (listingIds.Contains(o.VendorProductListingId) || pendingOrderIds.Contains(o.Id)))
            .OrderByDescending(o => o.CreatedOnUtc)
            .ToListAsync(cancellationToken);

        var map = await LoadListingsWithVendorAsync(
            orders.Select(o => o.VendorProductListingId).Concat(pendingOffers.Select(x => x.VendorProductListingId)).ToList(),
            cancellationToken);
        var productMap = await LoadProductsWithImagesAsync(map.Values.Select(l => l.ProductId), cancellationToken);

        var results = new List<CustomerRentalOrderWithListing>();
        foreach (var o in orders)
        {
            var isAwaiting = string.Equals(o.Status, "awaiting_vendor_acceptance", StringComparison.OrdinalIgnoreCase);
            if (isAwaiting)
            {
                if (!pendingByOrder.TryGetValue(o.Id, out var pendingOffer))
                    continue;
                var pendingListing = map.GetValueOrDefault(pendingOffer.VendorProductListingId)
                    ?? map.GetValueOrDefault(o.VendorProductListingId);
                results.Add(new CustomerRentalOrderWithListing(
                    o, pendingListing, ResolveOrderPrimaryImageUrl(pendingListing, productMap)));
                continue;
            }

            var listing = map.GetValueOrDefault(o.VendorProductListingId);
            if (listing is null || listing.VendorId != vendorId)
                continue;
            results.Add(new CustomerRentalOrderWithListing(
                o, listing, ResolveOrderPrimaryImageUrl(listing, productMap)));
        }

        return results;
    }

    private static Dictionary<string, int> BuildVendorStatusCounts(IReadOnlyList<CustomerRentalOrderWithListing> rows)
    {
        var keys = new[]
        {
            "all", "awaiting_vendor_acceptance", "confirmed", "in_transit", "active",
            "returned", "cancelled", "dispatch_failed", "bought_out",
        };
        var counts = keys.ToDictionary(k => k, _ => 0, StringComparer.OrdinalIgnoreCase);
        counts["all"] = rows.Count;
        foreach (var row in rows)
        {
            foreach (var key in keys.Skip(1))
            {
                if (MatchesVendorStatusFilter(row.Order.Status, key))
                    counts[key]++;
            }
        }

        return counts;
    }

    private static bool MatchesVendorStatusFilter(string storedStatus, string filter)
    {
        var display = CustomerOrderStatusMapper.ToDisplay(storedStatus).Trim().ToLowerInvariant().Replace('_', ' ');
        return filter.Trim().ToLowerInvariant() switch
        {
            "all" => true,
            "awaiting_vendor_acceptance" => display is "awaiting vendor acceptance",
            "in_transit" => display.Contains("transit"),
            "dispatch_failed" => display is "dispatch failed",
            "bought_out" => display is "bought out",
            "cancelled" => display is "cancelled" or "canceled",
            _ => display == filter.Trim().ToLowerInvariant().Replace('_', ' '),
        };
    }

    public async Task<CustomerRentalOrderWithListing?> GetVendorOrderAsync(Guid vendorId, Guid orderId, CancellationToken cancellationToken)
    {
        await RestoreDispatchFailedLabelsAsync(cancellationToken);
        var order = await customerDb.CustomerRentalOrders
            .AsNoTracking()
            .Include(o => o.Customer)
            .Include(o => o.CustomerAddress)
            .FirstOrDefaultAsync(o => o.Id == orderId && !o.IsDeleted, cancellationToken);

        if (order is null || IsAwaitingPaymentStatus(order.Status))
            return null;

        VendorProductListing? listing;
        if (string.Equals(order.Status, "awaiting_vendor_acceptance", StringComparison.OrdinalIgnoreCase))
        {
            var pendingOffer = await customerDb.CustomerOrderVendorOffers
                .AsNoTracking()
                .Where(x =>
                    x.CustomerRentalOrderId == order.Id &&
                    x.VendorId == vendorId &&
                    x.Status == "pending" &&
                    !x.IsDeleted &&
                    x.ExpiresAt > DateTimeOffset.UtcNow)
                .OrderBy(x => x.OfferRank)
                .FirstOrDefaultAsync(cancellationToken);

            if (pendingOffer is null)
                return null;

            listing = await LoadListingWithVendorAsync(pendingOffer.VendorProductListingId, cancellationToken)
                ?? await LoadListingWithVendorAsync(order.VendorProductListingId, cancellationToken);
        }
        else
        {
            listing = await LoadListingWithVendorAsync(order.VendorProductListingId, cancellationToken);
            if (listing is null || listing.VendorId != vendorId)
                return null;
        }

        var productMap = listing is null
            ? null
            : await LoadProductsWithImagesAsync([listing.ProductId], cancellationToken);
        var img = ResolveOrderPrimaryImageUrl(listing, productMap);
        var withMedical = await AttachMedicalReferenceAsync(new CustomerRentalOrderWithListing(order, listing, img), cancellationToken);
        return await AttachVariantDescriptionAsync(withMedical, cancellationToken);
    }

    public Task<bool> OrderNumberExistsAsync(string orderNumber, CancellationToken cancellationToken) =>

        customerDb.CustomerRentalOrders.AnyAsync(o => o.OrderNumber == orderNumber, cancellationToken);

    public Task<CustomerRentalOrder?> GetCustomerOrderEntityByIdAsync(Guid orderId, CancellationToken cancellationToken) =>
        customerDb.CustomerRentalOrders
            .FirstOrDefaultAsync(o => o.Id == orderId && !o.IsDeleted, cancellationToken);

    public async Task<int> SumOpenOrderQuantityAsync(Guid listingId, Guid? productVariantId, CancellationToken cancellationToken)
    {
        var query = customerDb.CustomerRentalOrders.AsNoTracking()
            .Where(o => !o.IsDeleted
                && o.VendorProductListingId == listingId
                && (o.Status.ToLower() == "awaiting_payment" || o.Status.ToLower() == "awaiting_vendor_acceptance"));
        query = productVariantId.HasValue
            ? query.Where(o => o.ProductVariantId == productVariantId)
            : query.Where(o => o.ProductVariantId == null);
        return await query.SumAsync(o => (int?)o.Quantity, cancellationToken) ?? 0;
    }

    public async Task<int> SumReservedOrderQuantityAsync(Guid listingId, CancellationToken cancellationToken)
    {
        return await customerDb.CustomerRentalOrders.AsNoTracking()
            .Where(o => !o.IsDeleted
                && o.VendorProductListingId == listingId
                && (o.Status.ToLower() == "confirmed" || o.Status.ToLower() == "in_transit"))
            .SumAsync(o => (int?)o.Quantity, cancellationToken) ?? 0;
    }

    public async Task<int> SumRentedOrderQuantityAsync(Guid listingId, CancellationToken cancellationToken)
    {
        return await customerDb.CustomerRentalOrders.AsNoTracking()
            .Where(o => !o.IsDeleted
                && o.VendorProductListingId == listingId
                && o.Status.ToLower() == "active"
                && o.OrderType.ToLower() != "buy")
            .SumAsync(o => (int?)o.Quantity, cancellationToken) ?? 0;
    }

    public async Task<CustomerRentalOrderWithListing?> GetCustomerOrderByIdAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var order = await customerDb.CustomerRentalOrders
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == orderId && !o.IsDeleted, cancellationToken);
        if (order is null)
            return null;

        var listing = await LoadListingWithVendorAsync(order.VendorProductListingId, cancellationToken);
        var productMap = listing is null
            ? null
            : await LoadProductsWithImagesAsync([listing.ProductId], cancellationToken);
        var img = ResolveOrderPrimaryImageUrl(listing, productMap);
        var withMedical = await AttachMedicalReferenceAsync(new CustomerRentalOrderWithListing(order, listing, img), cancellationToken);
        return await AttachVariantDescriptionAsync(withMedical, cancellationToken);
    }

    public async Task<List<CustomerRentalOrderWithListing>> GetAllCustomerOrdersForAdminAsync(CancellationToken cancellationToken)
    {
        var orders = await customerDb.CustomerRentalOrders
            .AsNoTracking()
            .Include(o => o.Customer)
            .Where(o => !o.IsDeleted)
            .OrderByDescending(o => o.CreatedOnUtc)
            .ToListAsync(cancellationToken);

        var listingIds = orders.ConvertAll(o => o.VendorProductListingId);
        var map = await LoadListingsWithVendorAsync(listingIds, cancellationToken);
        var productMap = await LoadProductsWithImagesAsync(map.Values.Select(l => l.ProductId), cancellationToken);

        var results = orders.ConvertAll(o =>
        {
            var listing = map.GetValueOrDefault(o.VendorProductListingId);
            var img = ResolveOrderPrimaryImageUrl(listing, productMap);
            return new CustomerRentalOrderWithListing(o, listing, img);
        });
        var withMedical = await AttachMedicalReferencesAsync(results, cancellationToken);
        return await AttachVariantDescriptionsAsync(withMedical, cancellationToken);
    }

    public async Task<List<CustomerRentalOrderWithListing>?> GetCustomerOrderGroupForAdminAsync(
        Guid orderId,
        CancellationToken cancellationToken)
    {
        await RestoreDispatchFailedLabelsAsync(cancellationToken);
        var seed = await customerDb.CustomerRentalOrders
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == orderId && !o.IsDeleted, cancellationToken);
        if (seed is null)
            return null;

        var parts = seed.OrderNumber.Split('-', StringSplitOptions.RemoveEmptyEntries);
        var baseNumber = parts.Length >= 3 ? string.Join("-", parts.Take(3)) : seed.OrderNumber;
        var prefix = baseNumber + "-";

        var orders = await customerDb.CustomerRentalOrders
            .AsNoTracking()
            .Include(o => o.Customer)
            .Where(o => !o.IsDeleted && (o.OrderNumber == baseNumber || o.OrderNumber.StartsWith(prefix)))
            .OrderBy(o => o.OrderNumber)
            .ToListAsync(cancellationToken);

        if (orders.Count == 0)
            return [];

        var listingIds = orders.ConvertAll(o => o.VendorProductListingId);
        var map = await LoadListingsWithVendorAsync(listingIds, cancellationToken);
        var productMap = await LoadProductsWithImagesAsync(map.Values.Select(l => l.ProductId), cancellationToken);

        var results = orders.ConvertAll(o =>
        {
            var listing = map.GetValueOrDefault(o.VendorProductListingId);
            var img = ResolveOrderPrimaryImageUrl(listing, productMap);
            decimal? gstPercent = null;
            if (listing is not null && productMap.TryGetValue(listing.ProductId, out var product))
                gstPercent = product.GstPercent;
            return new CustomerRentalOrderWithListing(o, listing, img, GstPercent: gstPercent);
        });
        var withMedical = await AttachMedicalReferencesAsync(results, cancellationToken);
        return await AttachVariantDescriptionsAsync(withMedical, cancellationToken);
    }

    public async Task<AdminOrderListResult> SearchAdminOrderSummariesAsync(
        AdminOrderListQuerySpec spec,
        CancellationToken cancellationToken)
    {
        await RestoreDispatchFailedLabelsAsync(cancellationToken);
        var page = Math.Max(1, spec.Page);
        var pageSize = Math.Clamp(spec.PageSize, 1, 200);
        var search = spec.Search?.Trim() ?? string.Empty;
        var status = (spec.Status ?? "all").Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(status)) status = "all";

        // Unpaid checkout drafts ("awaiting_payment") are not real orders: they stay out of the
        // default list, the totals and revenue, and only show under their own status tab.
        var withDrafts = customerDb.CustomerRentalOrders.AsNoTracking().Where(o => !o.IsDeleted);
        var live = withDrafts.Where(o => o.Status.ToLower() != "awaiting_payment");
        var fromUtc = NormalizeAdminOrderInstant(spec.FromUtc);
        var toUtc = NormalizeAdminOrderInstant(spec.ToUtc);
        if (fromUtc.HasValue && toUtc.HasValue && fromUtc > toUtc)
            (fromUtc, toUtc) = (toUtc, fromUtc);
        var placedWithDrafts = ApplyAdminOrderPlacedFilter(withDrafts, fromUtc, toUtc);
        var placed = status == "awaiting_payment"
            ? placedWithDrafts
            : placedWithDrafts.Where(o => o.Status.ToLower() != "awaiting_payment");

        var stats = new AdminOrderListStats(
            await live.CountAsync(cancellationToken),
            await live.SumAsync(o => (decimal?)o.TotalAmount, cancellationToken) ?? 0,
            await live.CountAsync(o => o.Status.ToLower() == "active", cancellationToken),
            await live.CountAsync(o => o.Status.ToLower() == "returned", cancellationToken),
            await live.CountAsync(o => o.Status.ToLower() == "dispatch_failed", cancellationToken));

        Dictionary<string, int> statusCounts;
        List<CustomerRentalOrder> pageOrders;

        if (string.IsNullOrEmpty(search))
        {
            statusCounts = await BuildStatusCountsFromQueryAsync(placedWithDrafts, cancellationToken);
            var filtered = ApplyAdminOrderStatusFilter(placed, status);
            var hasPlacedFilter = fromUtc.HasValue || toUtc.HasValue;
            var totalCount = status == "all" && !hasPlacedFilter
                ? stats.TotalCount
                : await filtered.CountAsync(cancellationToken);
            pageOrders = await filtered
                .Include(o => o.Customer)
                .OrderByDescending(o => o.CreatedOnUtc)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync(cancellationToken);

            var items = await MapAdminOrderListRowsAsync(pageOrders, cancellationToken);
            return new AdminOrderListResult
            {
                Items = items,
                TotalCount = totalCount,
                Page = page,
                PageSize = pageSize,
                Stats = stats,
                StatusCounts = statusCounts,
            };
        }

        var candidates = await placedWithDrafts
            .Include(o => o.Customer)
            .OrderByDescending(o => o.CreatedOnUtc)
            .ToListAsync(cancellationToken);

        var listingHints = await LoadAdminOrderListingHintsAsync(
            candidates.Select(o => o.VendorProductListingId),
            cancellationToken);

        var searchable = candidates
            .Where(o => MatchesAdminOrderSearch(o, listingHints, search))
            .ToList();

        statusCounts = BuildStatusCountsFromOrders(searchable);
        var statusFiltered = searchable
            .Where(o => MatchesAdminOrderStatus(o.Status, status))
            .Where(o => status == "awaiting_payment" || !IsAwaitingPaymentStatus(o.Status))
            .ToList();
        var searchTotal = statusFiltered.Count;
        pageOrders = statusFiltered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        var searchItems = await MapAdminOrderListRowsAsync(pageOrders, cancellationToken);
        return new AdminOrderListResult
        {
            Items = searchItems,
            TotalCount = searchTotal,
            Page = page,
            PageSize = pageSize,
            Stats = stats,
            StatusCounts = statusCounts,
        };
    }

    public Task<int> CountCriticalAdminOrdersAsync(CancellationToken cancellationToken)
    {
        return customerDb.CustomerRentalOrders
            .AsNoTracking()
            .Where(o => !o.IsDeleted)
            // An unpaid order the system gave up on (payment not completed) is not a problem to act on.
            .Where(o => o.CancelReason == null
                        || (o.CancelReason != OrderCancelReasons.PaymentNotCompleted
                            && o.CancelReason != OrderCancelReasons.CheckoutFailed))
            .Where(o =>
                o.Status.ToLower().Contains("dispatch_failed") ||
                o.Status.ToLower().Contains("dispatch failed") ||
                o.Status.ToLower().Contains("cancelled"))
            .CountAsync(cancellationToken);
    }

    public async Task AddCustomerRentalOrderExtensionAsync(CustomerRentalOrderExtension extension, CancellationToken cancellationToken)
    {
        await customerDb.CustomerRentalOrderExtensions.AddAsync(extension, cancellationToken);
    }

    public Task<CustomerRentalOrderExtension?> GetCustomerRentalOrderExtensionByIdAsync(Guid extensionId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerRentalOrderExtensions
            .FirstOrDefaultAsync(e => e.Id == extensionId && !e.IsDeleted, cancellationToken);
    }

    public Task UpdateCustomerRentalOrderExtensionAsync(CustomerRentalOrderExtension extension, CancellationToken cancellationToken)
    {
        customerDb.CustomerRentalOrderExtensions.Update(extension);
        return Task.CompletedTask;
    }

    public async Task AddCustomerRentalOrderBuyoutAsync(CustomerRentalOrderBuyout buyout, CancellationToken cancellationToken)
    {
        await customerDb.CustomerRentalOrderBuyouts.AddAsync(buyout, cancellationToken);
    }

    public Task<CustomerRentalOrderBuyout?> GetCustomerRentalOrderBuyoutByIdAsync(Guid buyoutId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerRentalOrderBuyouts
            .FirstOrDefaultAsync(b => b.Id == buyoutId && !b.IsDeleted, cancellationToken);
    }

    public Task UpdateCustomerRentalOrderBuyoutAsync(CustomerRentalOrderBuyout buyout, CancellationToken cancellationToken)
    {
        customerDb.CustomerRentalOrderBuyouts.Update(buyout);
        return Task.CompletedTask;
    }

    public async Task AddOrderReturnAsync(CustomerOrderReturn row, CancellationToken cancellationToken)
    {
        await customerDb.CustomerOrderReturns.AddAsync(row, cancellationToken);
    }

    public Task<CustomerOrderReturn?> GetOrderReturnByOrderIdAsync(Guid orderId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerOrderReturns
            .FirstOrDefaultAsync(r => r.CustomerRentalOrderId == orderId && !r.IsDeleted, cancellationToken);
    }

    public Task UpdateOrderReturnAsync(CustomerOrderReturn row, CancellationToken cancellationToken)
    {
        customerDb.CustomerOrderReturns.Update(row);
        return Task.CompletedTask;
    }

    public void DetachOrderReturn(CustomerOrderReturn row)
    {
        var local = customerDb.CustomerOrderReturns.Local.FirstOrDefault(r => r.Id == row.Id);
        if (local is not null)
            customerDb.Entry(local).State = EntityState.Detached;
    }

    public async Task<bool> TryClaimDepositRefundAsync(Guid returnId, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var claimed = await customerDb.CustomerOrderReturns
            .Where(r => r.Id == returnId && !r.IsDeleted && r.Status == OrderReturnStatuses.PendingRefund)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(r => r.Status, OrderReturnStatuses.Refunding)
                    .SetProperty(r => r.ModifiedOnUtc, now),
                cancellationToken);

        var local = customerDb.CustomerOrderReturns.Local.FirstOrDefault(r => r.Id == returnId);
        if (local is not null)
            customerDb.Entry(local).State = EntityState.Detached;

        return claimed == 1;
    }

    public async Task<Dictionary<Guid, OrderReturnDto>> GetOrderReturnDtosByOrderIdsAsync(
        IReadOnlyCollection<Guid> orderIds,
        CancellationToken cancellationToken)
    {
        var ids = orderIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0)
            return [];

        var returns = await customerDb.CustomerOrderReturns.AsNoTracking()
            .Where(r => ids.Contains(r.CustomerRentalOrderId) && !r.IsDeleted)
            .ToListAsync(cancellationToken);
        if (returns.Count == 0)
            return [];

        var sessionsByOrder = await customerDb.CustomerRentalOrders.AsNoTracking()
            .Where(o => ids.Contains(o.Id) && o.CheckoutSessionId != null)
            .Select(o => new { o.Id, SessionId = o.CheckoutSessionId!.Value })
            .ToListAsync(cancellationToken);

        var sessionIds = sessionsByOrder.Select(o => o.SessionId).Distinct().ToList();
        var sessions = sessionIds.Count == 0
            ? []
            : await customerDb.CustomerCheckoutSessions.AsNoTracking()
                .Where(s => sessionIds.Contains(s.Id) && !s.IsDeleted)
                .Select(s => new { s.Id, s.Status, s.Source, s.PaymentProvider, s.RazorpayPaymentId, s.AblePayTransactionId })
                .ToListAsync(cancellationToken);

        var sessionById = sessions.ToDictionary(s => s.Id);
        var sessionIdByOrder = sessionsByOrder.ToDictionary(o => o.Id, o => o.SessionId);
        var map = new Dictionary<Guid, OrderReturnDto>(returns.Count);
        foreach (var row in returns)
        {
            var hasOnline = false;
            if (sessionIdByOrder.TryGetValue(row.CustomerRentalOrderId, out var sessionId)
                && sessionById.TryGetValue(sessionId, out var session))
            {
                var capturedId = string.Equals(session.PaymentProvider, PaymentProviders.AblePay, StringComparison.OrdinalIgnoreCase)
                    ? session.AblePayTransactionId
                    : session.RazorpayPaymentId;
                hasOnline = string.Equals(session.Status, CheckoutSessionStatuses.Paid, StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(session.Source, CheckoutSessionSources.RentalExtension, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(capturedId);
            }

            var imageUrls = OrderReturns.ReadImagePaths(row.DamageImagePaths)
                .Select(fileUrlResolver.Resolve)
                .Where(url => !string.IsNullOrWhiteSpace(url))
                .ToList();
            map[row.CustomerRentalOrderId] = OrderReturnMapper.ToDto(row, hasOnline, imageUrls);
        }

        return map;
    }

    public async Task<decimal> SumRefundedAmountForCheckoutSessionAsync(
        Guid checkoutSessionId,
        CancellationToken cancellationToken,
        Guid? excludeCancellationRefundId = null)
    {
        var orderIds = await customerDb.CustomerRentalOrders.AsNoTracking()
            .Where(o => o.CheckoutSessionId == checkoutSessionId && !o.IsDeleted)
            .Select(o => o.Id)
            .ToListAsync(cancellationToken);
        if (orderIds.Count == 0)
            return 0;

        var deposit = await customerDb.CustomerOrderReturns.AsNoTracking()
            .Where(r => orderIds.Contains(r.CustomerRentalOrderId)
                && !r.IsDeleted
                && r.Status == OrderReturnStatuses.Refunded)
            .SumAsync(r => (decimal?)r.RefundAmount, cancellationToken) ?? 0;

        var cancellations = await customerDb.CustomerOrderCancellationRefunds.AsNoTracking()
            .Where(r => orderIds.Contains(r.CustomerRentalOrderId)
                && !r.IsDeleted
                && (r.Status == CancellationRefundStatuses.Refunded || r.Status == CancellationRefundStatuses.Refunding))
            .Select(r => new { r.Id, r.Status, r.RefundAmount, r.OriginalPaidAmount, r.RefundedOnlineAmount })
            .ToListAsync(cancellationToken);

        decimal cancellation = 0;
        foreach (var row in cancellations)
        {
            if (excludeCancellationRefundId.HasValue && row.Id == excludeCancellationRefundId.Value)
                continue;
            cancellation += row.Status == CancellationRefundStatuses.Refunded
                ? Math.Min(row.RefundAmount, row.OriginalPaidAmount)
                : Math.Min(row.RefundedOnlineAmount, row.OriginalPaidAmount);
        }

        return deposit + cancellation;
    }

    public Task<int> CountPendingDepositRefundsAsync(CancellationToken cancellationToken)
    {
        return customerDb.CustomerOrderReturns.CountAsync(
            r => !r.IsDeleted && r.Status == OrderReturnStatuses.PendingRefund,
            cancellationToken);
    }

    public async Task<List<PendingDepositRefundRow>> ListPendingDepositRefundsAsync(
        int take,
        CancellationToken cancellationToken)
    {
        take = Math.Clamp(take, 1, 200);
        var pending = await customerDb.CustomerOrderReturns.AsNoTracking()
            .Where(r => !r.IsDeleted && r.Status == OrderReturnStatuses.PendingRefund)
            .OrderByDescending(r => r.CreatedOnUtc)
            .Take(take)
            .Select(r => new
            {
                r.CustomerRentalOrderId,
                r.RefundAmount,
                r.DamageAmount,
                r.DepositAmount,
                r.CreatedOnUtc,
            })
            .ToListAsync(cancellationToken);
        if (pending.Count == 0)
            return [];

        var orderIds = pending.Select(p => p.CustomerRentalOrderId).ToList();
        var orders = await customerDb.CustomerRentalOrders.AsNoTracking()
            .Where(o => orderIds.Contains(o.Id) && !o.IsDeleted)
            .Select(o => new { o.Id, o.OrderNumber, o.CustomerId })
            .ToListAsync(cancellationToken);
        var customerIds = orders.Select(o => o.CustomerId).Distinct().ToList();
        var names = await customerDb.Customers.AsNoTracking()
            .Where(c => customerIds.Contains(c.Id))
            .Select(c => new { c.Id, c.FullName })
            .ToListAsync(cancellationToken);

        var orderById = orders.ToDictionary(o => o.Id);
        var nameById = names.ToDictionary(c => c.Id, c => c.FullName);
        var rows = new List<PendingDepositRefundRow>(pending.Count);
        foreach (var row in pending)
        {
            if (!orderById.TryGetValue(row.CustomerRentalOrderId, out var order))
                continue;

            nameById.TryGetValue(order.CustomerId, out var customerName);
            rows.Add(new PendingDepositRefundRow(
                order.Id,
                order.OrderNumber,
                string.IsNullOrWhiteSpace(customerName) ? "Customer" : customerName,
                row.RefundAmount,
                row.DamageAmount,
                row.DepositAmount,
                row.CreatedOnUtc));
        }

        return rows;
    }

    public async Task AddOrderCancellationRefundAsync(CustomerOrderCancellationRefund row, CancellationToken cancellationToken)
    {
        await customerDb.CustomerOrderCancellationRefunds.AddAsync(row, cancellationToken);
    }

    public Task<CustomerOrderCancellationRefund?> GetOrderCancellationRefundByOrderIdAsync(Guid orderId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerOrderCancellationRefunds
            .FirstOrDefaultAsync(r => r.CustomerRentalOrderId == orderId && !r.IsDeleted, cancellationToken);
    }

    public Task UpdateOrderCancellationRefundAsync(CustomerOrderCancellationRefund row, CancellationToken cancellationToken)
    {
        customerDb.CustomerOrderCancellationRefunds.Update(row);
        return Task.CompletedTask;
    }

    public void DetachOrderCancellationRefund(CustomerOrderCancellationRefund row)
    {
        var local = customerDb.CustomerOrderCancellationRefunds.Local.FirstOrDefault(r => r.Id == row.Id);
        if (local is not null)
            customerDb.Entry(local).State = EntityState.Detached;
    }

    public async Task<bool> TryClaimCancellationRefundAsync(
        Guid refundId,
        decimal chargeAmount,
        string? chargeReason,
        decimal refundAmount,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var claimed = await customerDb.CustomerOrderCancellationRefunds
            .Where(r => r.Id == refundId && !r.IsDeleted && r.Status == CancellationRefundStatuses.PendingReview)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(r => r.Status, CancellationRefundStatuses.Refunding)
                    .SetProperty(r => r.ChargeAmount, chargeAmount)
                    .SetProperty(r => r.ChargeReason, chargeReason)
                    .SetProperty(r => r.RefundAmount, refundAmount)
                    .SetProperty(r => r.ModifiedOnUtc, now),
                cancellationToken);

        var local = customerDb.CustomerOrderCancellationRefunds.Local.FirstOrDefault(r => r.Id == refundId);
        if (local is not null)
            customerDb.Entry(local).State = EntityState.Detached;

        return claimed == 1;
    }

    public async Task<bool> TrySettleCancellationRefundAsync(
        Guid refundId,
        decimal chargeAmount,
        string? chargeReason,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var settled = await customerDb.CustomerOrderCancellationRefunds
            .Where(r => r.Id == refundId && !r.IsDeleted && r.Status == CancellationRefundStatuses.PendingReview)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(r => r.Status, CancellationRefundStatuses.Settled)
                    .SetProperty(r => r.ChargeAmount, chargeAmount)
                    .SetProperty(r => r.ChargeReason, chargeReason)
                    .SetProperty(r => r.RefundAmount, 0m)
                    .SetProperty(r => r.ModifiedOnUtc, now),
                cancellationToken);

        var local = customerDb.CustomerOrderCancellationRefunds.Local.FirstOrDefault(r => r.Id == refundId);
        if (local is not null)
            customerDb.Entry(local).State = EntityState.Detached;

        return settled == 1;
    }

    public async Task<Dictionary<Guid, OrderCancelInfoDto>> GetOrderCancelInfosByOrderIdsAsync(
        IReadOnlyCollection<Guid> orderIds,
        CancellationToken cancellationToken)
    {
        var ids = orderIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0)
            return [];

        var rows = await customerDb.CustomerRentalOrders.AsNoTracking()
            .Where(o => ids.Contains(o.Id) && o.CancelReason != null)
            .ToListAsync(cancellationToken);

        var map = new Dictionary<Guid, OrderCancelInfoDto>();
        foreach (var o in rows)
        {
            var info = OrderCancelInfoDto.FromOrder(o);
            if (info is not null)
                map[o.Id] = info;
        }

        return map;
    }

    public async Task<Dictionary<Guid, OrderCancellationRefundDto>> GetOrderCancellationRefundDtosByOrderIdsAsync(
        IReadOnlyCollection<Guid> orderIds,
        CancellationToken cancellationToken)
    {
        var ids = orderIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0)
            return [];

        var rows = await customerDb.CustomerOrderCancellationRefunds.AsNoTracking()
            .Where(r => ids.Contains(r.CustomerRentalOrderId) && !r.IsDeleted)
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(r => r.CustomerRentalOrderId, OrderCancellationMapper.ToDto);
    }

    public Task<int> CountPendingCancellationRefundsAsync(CancellationToken cancellationToken)
    {
        return customerDb.CustomerOrderCancellationRefunds.CountAsync(
            r => !r.IsDeleted && r.Status == CancellationRefundStatuses.PendingReview,
            cancellationToken);
    }

    public async Task<List<PendingCancellationRefundRow>> ListPendingCancellationRefundsAsync(
        int take,
        CancellationToken cancellationToken)
    {
        take = Math.Clamp(take, 1, 200);
        var pending = await customerDb.CustomerOrderCancellationRefunds.AsNoTracking()
            .Where(r => !r.IsDeleted && r.Status == CancellationRefundStatuses.PendingReview)
            .OrderByDescending(r => r.CreatedOnUtc)
            .Take(take)
            .Select(r => new
            {
                r.CustomerRentalOrderId,
                r.PaidAmount,
                r.ActorLabel,
                r.Outcome,
                r.CreatedOnUtc,
            })
            .ToListAsync(cancellationToken);
        if (pending.Count == 0)
            return [];

        var orderIds = pending.Select(p => p.CustomerRentalOrderId).ToList();
        var orders = await customerDb.CustomerRentalOrders.AsNoTracking()
            .Where(o => orderIds.Contains(o.Id) && !o.IsDeleted)
            .Select(o => new { o.Id, o.OrderNumber, o.CustomerId })
            .ToListAsync(cancellationToken);
        var customerIds = orders.Select(o => o.CustomerId).Distinct().ToList();
        var names = await customerDb.Customers.AsNoTracking()
            .Where(c => customerIds.Contains(c.Id))
            .Select(c => new { c.Id, c.FullName })
            .ToListAsync(cancellationToken);

        var orderById = orders.ToDictionary(o => o.Id);
        var nameById = names.ToDictionary(c => c.Id, c => c.FullName);
        var rows = new List<PendingCancellationRefundRow>(pending.Count);
        foreach (var row in pending)
        {
            if (!orderById.TryGetValue(row.CustomerRentalOrderId, out var order))
                continue;

            nameById.TryGetValue(order.CustomerId, out var customerName);
            rows.Add(new PendingCancellationRefundRow(
                order.Id,
                order.OrderNumber,
                string.IsNullOrWhiteSpace(customerName) ? "Customer" : customerName,
                row.PaidAmount,
                row.ActorLabel,
                row.Outcome,
                row.CreatedOnUtc));
        }

        return rows;
    }

    public async Task<List<CustomerRentalOrder>> ListPaidClosedOrdersMissingCancellationRefundAsync(
        int take,
        CancellationToken cancellationToken)
    {
        take = Math.Clamp(take, 1, 50);
        var existing = customerDb.CustomerOrderCancellationRefunds
            .Where(r => !r.IsDeleted)
            .Select(r => r.CustomerRentalOrderId);
        var paidSessions = customerDb.CustomerCheckoutSessions.Where(s =>
            !s.IsDeleted
            && s.Status == CheckoutSessionStatuses.Paid
            && s.Source != CheckoutSessionSources.RentalExtension);

        return await customerDb.CustomerRentalOrders
            .Where(o => !o.IsDeleted
                && (o.Status == CancellationOutcomes.Cancelled || o.Status == CancellationOutcomes.DispatchFailed)
                && o.CheckoutSessionId != null
                && paidSessions.Any(s => s.Id == o.CheckoutSessionId)
                && !existing.Contains(o.Id))
            .OrderByDescending(o => o.ModifiedOnUtc ?? o.CreatedOnUtc)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<CustomerCheckoutSession>> GetPaidExtensionSessionsAsync(
        Guid orderId,
        CancellationToken cancellationToken)
    {
        var extensionIds = await customerDb.CustomerRentalOrderExtensions.AsNoTracking()
            .Where(e => e.CustomerRentalOrderId == orderId
                && !e.IsDeleted
                && e.Status == RentalExtensionStatuses.Paid)
            .OrderBy(e => e.CreatedOnUtc)
            .Select(e => e.Id)
            .ToListAsync(cancellationToken);
        if (extensionIds.Count == 0)
            return [];

        var receipts = extensionIds.Select(id => "ext_" + id.ToString("N")).ToList();
        var sessions = await customerDb.CustomerCheckoutSessions.AsNoTracking()
            .Where(s => s.Receipt != null
                && receipts.Contains(s.Receipt)
                && !s.IsDeleted
                && s.Status == CheckoutSessionStatuses.Paid
                && s.Source == CheckoutSessionSources.RentalExtension)
            .ToListAsync(cancellationToken);

        var byReceipt = sessions
            .Where(s => !string.IsNullOrWhiteSpace(s.Receipt))
            .GroupBy(s => s.Receipt!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.PaidAt).First(), StringComparer.Ordinal);

        var ordered = new List<CustomerCheckoutSession>(extensionIds.Count);
        foreach (var id in extensionIds)
        {
            if (byReceipt.TryGetValue("ext_" + id.ToString("N"), out var session))
                ordered.Add(session);
        }

        return ordered;
    }

    public async Task AddCustomerRentalOrderAssetAsync(CustomerRentalOrderAsset asset, CancellationToken cancellationToken)
    {
        await customerDb.CustomerRentalOrderAssets.AddAsync(asset, cancellationToken);
    }

    public Task<List<CustomerRentalOrderAsset>> GetCustomerRentalOrderAssetsAsync(Guid customerOrderId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerRentalOrderAssets
            .Where(x => x.CustomerRentalOrderId == customerOrderId)
            .ToListAsync(cancellationToken);
    }

    public async Task AddCustomerOrderPrescriptionFileAsync(CustomerOrderPrescriptionFile file, CancellationToken cancellationToken)
    {
        await customerDb.CustomerOrderPrescriptionFiles.AddAsync(file, cancellationToken);
    }

    public Task<List<CustomerOrderPrescriptionFile>> GetCustomerOrderPrescriptionFilesAsync(Guid customerOrderId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerOrderPrescriptionFiles
            .Where(x => x.CustomerRentalOrderId == customerOrderId && !x.IsDeleted)
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.CreatedOnUtc)
            .ToListAsync(cancellationToken);
    }

    public Task<CustomerOrderPrescriptionFile?> GetCustomerOrderPrescriptionFileByIdAsync(Guid customerOrderId, Guid fileId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerOrderPrescriptionFiles
            .FirstOrDefaultAsync(
                x => x.Id == fileId && x.CustomerRentalOrderId == customerOrderId && !x.IsDeleted,
                cancellationToken);
    }

    public Task UpdateCustomerOrderPrescriptionFileAsync(CustomerOrderPrescriptionFile file, CancellationToken cancellationToken)
    {
        customerDb.CustomerOrderPrescriptionFiles.Update(file);
        return Task.CompletedTask;
    }

    public Task<int> CountCustomerOrderPrescriptionFilesAsync(Guid customerOrderId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerOrderPrescriptionFiles
            .CountAsync(x => x.CustomerRentalOrderId == customerOrderId && !x.IsDeleted, cancellationToken);
    }

    public async Task AddCustomerOrderImageAsync(CustomerOrderImage image, CancellationToken cancellationToken)
    {
        await customerDb.CustomerOrderImages.AddAsync(image, cancellationToken);
    }

    public Task<List<CustomerOrderImage>> GetCustomerOrderImagesAsync(Guid customerOrderId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerOrderImages
            .Where(x => x.CustomerRentalOrderId == customerOrderId && !x.IsDeleted)
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.CreatedOnUtc)
            .ToListAsync(cancellationToken);
    }

    public Task<CustomerOrderImage?> GetCustomerOrderImageByIdAsync(Guid customerOrderId, Guid imageId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerOrderImages
            .FirstOrDefaultAsync(
                x => x.Id == imageId && x.CustomerRentalOrderId == customerOrderId && !x.IsDeleted,
                cancellationToken);
    }

    public Task UpdateCustomerOrderImageAsync(CustomerOrderImage image, CancellationToken cancellationToken)
    {
        customerDb.CustomerOrderImages.Update(image);
        return Task.CompletedTask;
    }

    public Task<int> CountCustomerOrderImagesAsync(Guid customerOrderId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerOrderImages
            .CountAsync(x => x.CustomerRentalOrderId == customerOrderId && !x.IsDeleted, cancellationToken);
    }

    public async Task AddCustomerOrderImageRequestAsync(CustomerOrderImageRequest request, CancellationToken cancellationToken)
    {
        await customerDb.CustomerOrderImageRequests.AddAsync(request, cancellationToken);
    }

    public Task<CustomerOrderImageRequest?> GetOpenCustomerOrderImageRequestAsync(Guid customerOrderId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerOrderImageRequests
            .FirstOrDefaultAsync(
                x => x.CustomerRentalOrderId == customerOrderId
                     && !x.IsDeleted
                     && x.Status == CustomerOrderImageRequest.StatusOpen,
                cancellationToken);
    }

    public Task<CustomerOrderImageRequest?> GetCustomerOrderImageRequestByIdAsync(Guid requestId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerOrderImageRequests
            .FirstOrDefaultAsync(x => x.Id == requestId && !x.IsDeleted, cancellationToken);
    }

    public Task UpdateCustomerOrderImageRequestAsync(CustomerOrderImageRequest request, CancellationToken cancellationToken)
    {
        customerDb.CustomerOrderImageRequests.Update(request);
        return Task.CompletedTask;
    }

    public Task<List<CustomerOrderImage>> GetCustomerOrderImagesByRequestIdAsync(Guid requestId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerOrderImages
            .Where(x => x.RequestId == requestId && !x.IsDeleted)
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.CreatedOnUtc)
            .ToListAsync(cancellationToken);
    }

    public Task<int> CountCustomerOrderImagesByRequestIdAsync(Guid requestId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerOrderImages
            .CountAsync(x => x.RequestId == requestId && !x.IsDeleted, cancellationToken);
    }

    public async Task AddCustomerOrderImageRequestOptionAsync(CustomerOrderImageRequestOption option, CancellationToken cancellationToken)
    {
        await customerDb.CustomerOrderImageRequestOptions.AddAsync(option, cancellationToken);
    }

    public Task<List<CustomerOrderImageRequestOption>> GetCustomerOrderImageRequestOptionsAsync(Guid requestId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerOrderImageRequestOptions
            .Where(x => x.RequestId == requestId && !x.IsDeleted)
            .OrderBy(x => x.OptionNumber)
            .ToListAsync(cancellationToken);
    }

    public Task<CustomerOrderImageRequestOption?> GetCustomerOrderImageRequestOptionByIdAsync(Guid requestId, Guid optionId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerOrderImageRequestOptions
            .FirstOrDefaultAsync(x => x.Id == optionId && x.RequestId == requestId && !x.IsDeleted, cancellationToken);
    }

    public Task UpdateCustomerOrderImageRequestOptionAsync(CustomerOrderImageRequestOption option, CancellationToken cancellationToken)
    {
        customerDb.CustomerOrderImageRequestOptions.Update(option);
        return Task.CompletedTask;
    }

    public Task<int> CountCustomerOrderImagesByOptionIdAsync(Guid optionId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerOrderImages
            .CountAsync(x => x.OptionId == optionId && !x.IsDeleted, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, List<string>>> GetCustomerOrderAssetTagsByOrderIdsAsync(
        IEnumerable<Guid> orderIds,
        CancellationToken cancellationToken)
    {
        var ids = orderIds.Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<Guid, List<string>>();

        var links = await customerDb.CustomerRentalOrderAssets
            .AsNoTracking()
            .Where(x => ids.Contains(x.CustomerRentalOrderId))
            .ToListAsync(cancellationToken);

        if (links.Count == 0)
            return new Dictionary<Guid, List<string>>();

        var assetIds = links.Select(x => x.VendorProductAssetId).Distinct().ToList();
        var assetTags = await vendorDb.VendorProductAssets
            .AsNoTracking()
            .Where(a => assetIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, a => a.AssetTag, cancellationToken);

        var result = new Dictionary<Guid, List<string>>();
        foreach (var link in links)
        {
            if (!assetTags.TryGetValue(link.VendorProductAssetId, out var tag))
                continue;

            if (!result.TryGetValue(link.CustomerRentalOrderId, out var tags))
            {
                tags = [];
                result[link.CustomerRentalOrderId] = tags;
            }

            tags.Add(tag);
        }

        return result;
    }

    public Task RemoveCustomerRentalOrderAssetAsync(CustomerRentalOrderAsset asset, CancellationToken cancellationToken)
    {
        customerDb.CustomerRentalOrderAssets.Remove(asset);
        return Task.CompletedTask;
    }

    public async Task<CustomerRentalOrderWithListing?> GetActiveCustomerOrderForAssetAsync(Guid assetId, CancellationToken cancellationToken)
    {
        var orderAsset = await customerDb.CustomerRentalOrderAssets
            .Include(a => a.CustomerRentalOrder)
                .ThenInclude(o => o.Customer)
            .FirstOrDefaultAsync(a => a.VendorProductAssetId == assetId && !a.CustomerRentalOrder.IsDeleted && a.CustomerRentalOrder.Status == "active", cancellationToken);

        if (orderAsset is null || orderAsset.CustomerRentalOrder is null) return null;

        var order = orderAsset.CustomerRentalOrder;
        var listing = await LoadListingWithVendorAsync(order.VendorProductListingId, cancellationToken);
        var productMap = listing is null
            ? null
            : await LoadProductsWithImagesAsync([listing.ProductId], cancellationToken);
        var img = ResolveOrderPrimaryImageUrl(listing, productMap);
        var withMedical = new CustomerRentalOrderWithListing(order, listing, img);
        return await AttachVariantDescriptionAsync(withMedical, cancellationToken);
    }

    public Task UpdateCustomerRentalOrderAsync(CustomerRentalOrder order, CancellationToken cancellationToken)

    {

        customerDb.CustomerRentalOrders.Update(order);

        return Task.CompletedTask;

    }

    public async Task AddCustomerOrderVendorOfferAsync(CustomerOrderVendorOffer offer, CancellationToken cancellationToken) =>
        await customerDb.CustomerOrderVendorOffers.AddAsync(offer, cancellationToken);

    public Task<List<CustomerOrderVendorOffer>> GetCustomerOrderVendorOffersAsync(Guid customerOrderId, CancellationToken cancellationToken) =>
        customerDb.CustomerOrderVendorOffers
            .Where(x => x.CustomerRentalOrderId == customerOrderId && !x.IsDeleted)
            .OrderBy(x => x.OfferRank)
            .ToListAsync(cancellationToken);

    public Task<CustomerOrderVendorOffer?> GetCustomerOrderVendorOfferAsync(Guid customerOrderId, Guid vendorId, CancellationToken cancellationToken) =>
        customerDb.CustomerOrderVendorOffers
            .FirstOrDefaultAsync(x =>
                x.CustomerRentalOrderId == customerOrderId &&
                x.VendorId == vendorId &&
                !x.IsDeleted,
                cancellationToken);

    private static bool IsOpenDispatchOffer(CustomerOrderVendorOffer offer, DateTimeOffset now)
    {
        var status = offer.Status?.Trim() ?? string.Empty;
        var open = status.Equals("pending", StringComparison.OrdinalIgnoreCase)
            || status.Contains("awaiting", StringComparison.OrdinalIgnoreCase);
        return open && offer.ExpiresAt > now;
    }

    public Task<List<CustomerOrderVendorOffer>> GetPendingVendorOffersAsync(Guid vendorId, CancellationToken cancellationToken)
    {
        var recent = DateTime.UtcNow.AddHours(-24);
        return customerDb.CustomerOrderVendorOffers
            .Where(x => x.VendorId == vendorId && !x.IsDeleted &&
                        (x.Status == "pending" || 
                        ((x.Status == "expired" || x.Status == "missed" || x.Status == "rejected") && x.CreatedOnUtc >= recent)))
            .OrderByDescending(x => x.CreatedOnUtc)
            .ToListAsync(cancellationToken);
    }

    public Task UpdateCustomerOrderVendorOfferAsync(CustomerOrderVendorOffer offer, CancellationToken cancellationToken)
    {
        customerDb.CustomerOrderVendorOffers.Update(offer);
        return Task.CompletedTask;
    }

    public async Task<List<Guid>> GetAwaitingOrderIdsWithExpiredPendingOffersAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var expiredPending = await (
            from offer in customerDb.CustomerOrderVendorOffers
            join order in customerDb.CustomerRentalOrders on offer.CustomerRentalOrderId equals order.Id
            where !offer.IsDeleted
                  && !order.IsDeleted
                  && offer.Status == "pending"
                  && offer.ExpiresAt <= now
                  && order.Status == "awaiting_vendor_acceptance"
            select order.Id
        ).Distinct().ToListAsync(cancellationToken);

        var strandedQueued = await (
            from order in customerDb.CustomerRentalOrders
            where !order.IsDeleted
                  && order.Status == "awaiting_vendor_acceptance"
                  && customerDb.CustomerOrderVendorOffers.Any(x =>
                      x.CustomerRentalOrderId == order.Id
                      && !x.IsDeleted
                      && x.Status == "queued")
                  && !customerDb.CustomerOrderVendorOffers.Any(x =>
                      x.CustomerRentalOrderId == order.Id
                      && !x.IsDeleted
                      && x.Status == "pending"
                      && x.ExpiresAt > now)
            select order.Id
        ).Distinct().ToListAsync(cancellationToken);

        return expiredPending.Union(strandedQueued).ToList();
    }

    public async Task<List<ClosedVendorOfferNotice>> ExpireOpenOffersOnClosedOrdersAsync(
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var rows = await (
            from offer in customerDb.CustomerOrderVendorOffers
            join order in customerDb.CustomerRentalOrders on offer.CustomerRentalOrderId equals order.Id
            where !offer.IsDeleted
                  && (offer.Status == "pending" || offer.Status == "queued")
                  && (order.IsDeleted || order.Status != "awaiting_vendor_acceptance")
            select new { offer, order.Id, order.OrderNumber, order.Status }
        ).ToListAsync(cancellationToken);

        var notices = new List<ClosedVendorOfferNotice>();
        foreach (var row in rows)
        {
            if (string.Equals(row.offer.Status, "pending", StringComparison.OrdinalIgnoreCase))
                notices.Add(new ClosedVendorOfferNotice(row.offer.VendorId, row.OrderNumber, row.Status, row.Id));
            row.offer.Status = "expired";
            row.offer.RespondedAt = now;
        }

        return notices;
    }

    public Task<List<CustomerRentalOrder>> GetSiblingCheckoutOrdersAsync(
        Guid customerId,
        string orderNumber,
        Guid exceptOrderId,
        CancellationToken cancellationToken)
    {
        var prefix = SequentialDispatchRules.CheckoutGroupPrefix(orderNumber);
        if (prefix is null)
            return Task.FromResult(new List<CustomerRentalOrder>());

        var startsWith = prefix + "-";
        return customerDb.CustomerRentalOrders
            .Where(o =>
                o.CustomerId == customerId
                && !o.IsDeleted
                && o.Id != exceptOrderId
                && o.OrderNumber.StartsWith(startsWith))
            .ToListAsync(cancellationToken);
    }

    public async Task<List<ExpiringOrderAggregate>> GetExpiringOrdersForCustomerAsync(
        Guid customerId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        var orders = await customerDb.CustomerRentalOrders
            .AsNoTracking()
            .Include(o => o.Customer)
            .Where(o =>
                o.CustomerId == customerId &&
                !o.IsDeleted &&
                o.EndDate.HasValue &&
                o.EndDate.Value >= fromDate &&
                o.EndDate.Value <= toDate &&
                o.OrderType.ToLower() != "buy" &&
                o.Status == "active")
            .OrderBy(o => o.EndDate)
            .ToListAsync(cancellationToken);

        return await MapExpiringOrdersAsync(orders, cancellationToken);
    }

    public async Task<List<ExpiringOrderAggregate>> GetExpiringOrdersForVendorAsync(
        Guid vendorId,
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        var listingIds = await vendorDb.VendorProductListings
            .AsNoTracking()
            .Where(x => x.VendorId == vendorId && !x.IsDeleted)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        if (listingIds.Count == 0)
        {
            return [];
        }

        var orders = await customerDb.CustomerRentalOrders
            .AsNoTracking()
            .Include(o => o.Customer)
            .Where(o =>
                listingIds.Contains(o.VendorProductListingId) &&
                !o.IsDeleted &&
                o.EndDate.HasValue &&
                o.EndDate.Value >= fromDate &&
                o.EndDate.Value <= toDate &&
                o.OrderType.ToLower() != "buy" &&
                o.Status == "active")
            .OrderBy(o => o.EndDate)
            .ToListAsync(cancellationToken);

        return await MapExpiringOrdersAsync(orders, cancellationToken);
    }

    public async Task<List<ExpiringOrderAggregate>> GetExpiringOrdersForAdminAsync(
        DateOnly fromDate,
        DateOnly toDate,
        CancellationToken cancellationToken)
    {
        var orders = await customerDb.CustomerRentalOrders
            .AsNoTracking()
            .Include(o => o.Customer)
            .Where(o =>
                !o.IsDeleted &&
                o.EndDate.HasValue &&
                o.EndDate.Value >= fromDate &&
                o.EndDate.Value <= toDate &&
                o.OrderType.ToLower() != "buy" &&
                o.Status == "active")
            .OrderBy(o => o.EndDate)
            .ToListAsync(cancellationToken);

        return await MapExpiringOrdersAsync(orders, cancellationToken);
    }

    public async Task<AdminExpirationListResult> SearchAdminExpirationSummariesAsync(
        AdminExpirationListQuerySpec spec,
        CancellationToken cancellationToken)
    {
        var page = Math.Max(1, spec.Page);
        var pageSize = Math.Clamp(spec.PageSize, 1, 100);
        var days = Math.Clamp(spec.WithinDays, 1, 60);
        var fromDate = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var toDate = fromDate.AddDays(days);
        var search = spec.Search?.Trim() ?? string.Empty;

        var orders = await customerDb.CustomerRentalOrders
            .AsNoTracking()
            .Include(o => o.Customer)
            .Where(o =>
                !o.IsDeleted &&
                o.EndDate.HasValue &&
                o.EndDate.Value >= fromDate &&
                o.EndDate.Value <= toDate &&
                o.OrderType.ToLower() != "buy" &&
                o.Status == "active")
            .OrderBy(o => o.EndDate)
            .ThenBy(o => o.OrderNumber)
            .ToListAsync(cancellationToken);

        IEnumerable<CustomerRentalOrder> filtered = orders;
        if (!string.IsNullOrEmpty(search))
        {
            var hints = await LoadAdminOrderListingHintsAsync(
                orders.Select(o => o.VendorProductListingId),
                cancellationToken);
            filtered = orders.Where(o => MatchesAdminExpirationSearch(o, hints, search));
        }

        var groups = new List<List<CustomerRentalOrder>>();
        var index = new Dictionary<string, List<CustomerRentalOrder>>(StringComparer.OrdinalIgnoreCase);
        foreach (var order in filtered)
        {
            var key = AdminExpirationGroupKey(order.OrderNumber);
            if (!index.TryGetValue(key, out var bucket))
            {
                bucket = [];
                index[key] = bucket;
                groups.Add(bucket);
            }
            bucket.Add(order);
        }

        var pageOrders = groups
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .SelectMany(g => g)
            .ToList();
        var aggregates = await MapExpiringOrdersAsync(pageOrders, cancellationToken);

        return new AdminExpirationListResult
        {
            Items = aggregates.ConvertAll(r => new ExpiringOrderDto(
                r.OrderId,
                r.OrderNumber,
                r.CustomerName,
                r.VendorName,
                r.ListingTitle,
                r.Status,
                r.OrderType,
                r.EndDate,
                Math.Max(0, r.EndDate.DayNumber - fromDate.DayNumber),
                r.ListingPrimaryImageUrl)),
            TotalCount = groups.Count,
            Page = page,
            PageSize = pageSize,
        };
    }

    public async Task<int> CountAdminExpirationGroupsAsync(int withinDays, CancellationToken cancellationToken)
    {
        var days = Math.Clamp(withinDays, 1, 60);
        var fromDate = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var toDate = fromDate.AddDays(days);

        var orderNumbers = await customerDb.CustomerRentalOrders
            .AsNoTracking()
            .Where(o =>
                !o.IsDeleted &&
                o.EndDate.HasValue &&
                o.EndDate.Value >= fromDate &&
                o.EndDate.Value <= toDate &&
                o.OrderType.ToLower() != "buy" &&
                o.Status == "active")
            .Select(o => o.OrderNumber)
            .ToListAsync(cancellationToken);

        return orderNumbers
            .Select(AdminExpirationGroupKey)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
    }

    public Task<List<CustomerNotification>> GetCustomerNotificationsAsync(Guid customerId, CancellationToken cancellationToken) =>

        customerDb.CustomerNotifications

            .AsNoTracking()

            .Where(n => n.CustomerId == customerId && !n.IsDeleted)

            .OrderByDescending(n => n.CreatedOnUtc)

            .ToListAsync(cancellationToken);



    public Task<CustomerNotification?> GetCustomerNotificationByIdAsync(Guid customerId, Guid notificationId, CancellationToken cancellationToken) =>

        customerDb.CustomerNotifications

            .FirstOrDefaultAsync(n => n.Id == notificationId && n.CustomerId == customerId && !n.IsDeleted, cancellationToken);



    public async Task AddCustomerNotificationAsync(CustomerNotification notification, CancellationToken cancellationToken) =>

        await customerDb.CustomerNotifications.AddAsync(notification, cancellationToken);



    public async Task RemoveAwaitingPaymentNotificationsAsync(Guid orderId, CancellationToken cancellationToken)
    {
        var stale = await customerDb.CustomerNotifications
            .Where(n => n.RelatedOrderId == orderId
                        && !n.IsDeleted
                        && n.NotificationType == "order_awaiting_payment")
            .ToListAsync(cancellationToken);
        foreach (var n in stale)
        {
            n.IsDeleted = true;
            n.DeletedAt = DateTimeOffset.UtcNow;
        }
    }

    public async Task<int> MarkAllCustomerNotificationsReadAsync(Guid customerId, CancellationToken cancellationToken)

    {

        var list = await customerDb.CustomerNotifications

            .Where(n => n.CustomerId == customerId && !n.IsDeleted && n.ReadAt == null)

            .ToListAsync(cancellationToken);

        var nowOffset = DateTimeOffset.UtcNow;

        var nowUtc = DateTime.UtcNow;

        foreach (var n in list)

        {

            n.ReadAt = nowOffset;

            n.ModifiedOnUtc = nowUtc;

        }

        return list.Count;

    }



    // --- Medical Directory (Admin-owned doctors + hospitals) ---

    public async Task<Prilixor.VendorPortal.Domain.Common.Doctor?> GetDoctorByIdAsync(Guid doctorId, CancellationToken cancellationToken)
    {
        return await commonDb.Doctors
            .Include(d => d.Hospitals)
            .ThenInclude(hd => hd.Hospital)
            .FirstOrDefaultAsync(x => x.Id == doctorId && !x.IsDeleted, cancellationToken);
    }

    public async Task<Prilixor.VendorPortal.Domain.Common.Doctor?> FindDoctorByEmailAsync(
        string email,
        Guid? excludeDoctorId,
        CancellationToken cancellationToken)
    {
        var normalized = (email ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(normalized))
            return null;

        var query = commonDb.Doctors.Where(x => !x.IsDeleted && x.Email.ToLower() == normalized);
        if (excludeDoctorId.HasValue)
            query = query.Where(x => x.Id != excludeDoctorId.Value);

        return await query.FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<Prilixor.VendorPortal.Domain.Common.Doctor?> GetDoctorByUniqueCodeAsync(string uniqueCode, CancellationToken cancellationToken)
    {
        var code = uniqueCode.Trim().ToUpperInvariant();
        return await commonDb.Doctors
            .Include(d => d.Hospitals)
            .ThenInclude(hd => hd.Hospital)
            .FirstOrDefaultAsync(x => !x.IsDeleted && x.IsActive && x.UniqueCode == code, cancellationToken);
    }

    public async Task<List<Prilixor.VendorPortal.Domain.Common.Doctor>> SearchDoctorsAsync(string searchTerm, CancellationToken cancellationToken)
    {
        var query = commonDb.Doctors
            .Include(d => d.Hospitals)
            .ThenInclude(hd => hd.Hospital)
            .Where(x => !x.IsDeleted && x.IsActive);

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = $"%{searchTerm.Trim()}%";
            var code = searchTerm.Trim().ToUpperInvariant();
            query = query.Where(x =>
                x.UniqueCode == code
                || EF.Functions.ILike(x.FullName, term)
                || EF.Functions.ILike(x.Specialization ?? "", term));
        }

        return await query.OrderBy(x => x.FullName).Take(50).ToListAsync(cancellationToken);
    }

    public async Task<List<Prilixor.VendorPortal.Domain.Common.Doctor>> ListDoctorsForAdminAsync(string? searchTerm, bool? isActive, CancellationToken cancellationToken)
    {
        var query = commonDb.Doctors
            .Include(d => d.Hospitals)
            .ThenInclude(hd => hd.Hospital)
            .Where(x => !x.IsDeleted);

        if (isActive.HasValue)
            query = query.Where(x => x.IsActive == isActive.Value);

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = $"%{searchTerm.Trim()}%";
            var code = searchTerm.Trim().ToUpperInvariant();
            query = query.Where(x =>
                x.UniqueCode == code
                || EF.Functions.ILike(x.FullName, term)
                || EF.Functions.ILike(x.Email, term)
                || EF.Functions.ILike(x.Specialization ?? "", term));
        }

        return await query.OrderByDescending(x => x.CreatedOnUtc).Take(200).ToListAsync(cancellationToken);
    }

    public async Task<List<(Guid Id, string FullName, string UniqueCode, string? Specialization, string Email)>> ListDoctorOptionsForAdminAsync(
        string? searchTerm,
        bool? isActive,
        CancellationToken cancellationToken)
    {
        var query = FilterAdminDoctors(commonDb.Doctors.AsNoTracking(), searchTerm, isActive);
        var rows = await query
            .OrderBy(x => x.FullName)
            .Take(2000)
            .Select(x => new { x.Id, x.FullName, x.UniqueCode, x.Specialization, x.Email })
            .ToListAsync(cancellationToken);
        return rows.Select(x => (x.Id, x.FullName, x.UniqueCode, x.Specialization, x.Email)).ToList();
    }

    public async Task<(List<Prilixor.VendorPortal.Domain.Common.Doctor> Items, int TotalCount)> SearchDoctorsForAdminPagedAsync(
        string? searchTerm,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var filtered = FilterAdminDoctors(commonDb.Doctors.AsNoTracking(), searchTerm, isActive);
        var totalCount = await filtered.CountAsync(cancellationToken);
        var items = await filtered
            .Include(d => d.Hospitals)
            .ThenInclude(hd => hd.Hospital)
            .OrderByDescending(x => x.CreatedOnUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    private static IQueryable<Prilixor.VendorPortal.Domain.Common.Doctor> FilterAdminDoctors(
        IQueryable<Prilixor.VendorPortal.Domain.Common.Doctor> query,
        string? searchTerm,
        bool? isActive)
    {
        query = query.Where(x => !x.IsDeleted);

        if (isActive.HasValue)
            query = query.Where(x => x.IsActive == isActive.Value);

        if (string.IsNullOrWhiteSpace(searchTerm))
            return query;

        var term = $"%{searchTerm.Trim()}%";
        var code = searchTerm.Trim().ToUpperInvariant();
        return query.Where(x =>
            x.UniqueCode == code
            || EF.Functions.ILike(x.FullName, term)
            || EF.Functions.ILike(x.Email, term)
            || EF.Functions.ILike(x.Specialization ?? "", term));
    }

    public async Task AddDoctorAsync(Prilixor.VendorPortal.Domain.Common.Doctor doctor, CancellationToken cancellationToken)
    {
        commonDb.Doctors.Add(doctor);
        await commonDb.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateDoctorAsync(Prilixor.VendorPortal.Domain.Common.Doctor doctor, CancellationToken cancellationToken)
    {
        commonDb.Doctors.Update(doctor);
        await commonDb.SaveChangesAsync(cancellationToken);
    }

    public async Task SoftDeleteDoctorAsync(Guid doctorId, Guid? deletedBy, CancellationToken cancellationToken)
    {
        var doctor = await commonDb.Doctors.FirstOrDefaultAsync(x => x.Id == doctorId && !x.IsDeleted, cancellationToken);
        if (doctor is null) return;
        doctor.IsDeleted = true;
        doctor.DeletedAt = DateTimeOffset.UtcNow;
        doctor.DeletedBy = deletedBy;
        doctor.IsActive = false;
        await commonDb.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> CountDoctorsEnrolledInYearAsync(string yearYy, CancellationToken cancellationToken)
    {
        var year = (yearYy ?? string.Empty).Trim();
        if (year.Length != 2)
            return 0;

        // Codes are DRxxYYNNN (e.g. DRPD26001). Sequence is year-wide, not per initials.
        var pattern = $"____{year}___";
        return await commonDb.Doctors.CountAsync(
            x => EF.Functions.Like(x.UniqueCode, pattern),
            cancellationToken);
    }

    public async Task SetDoctorHospitalLinksAsync(Guid doctorId, IReadOnlyList<Guid> hospitalIds, CancellationToken cancellationToken)
    {
        var existing = await commonDb.HospitalDoctors.Where(x => x.DoctorId == doctorId).ToListAsync(cancellationToken);
        commonDb.HospitalDoctors.RemoveRange(existing);

        var distinct = hospitalIds.Distinct().ToList();
        foreach (var hospitalId in distinct)
        {
            commonDb.HospitalDoctors.Add(new Prilixor.VendorPortal.Domain.Common.HospitalDoctor
            {
                DoctorId = doctorId,
                HospitalId = hospitalId,
            });
        }

        await commonDb.SaveChangesAsync(cancellationToken);
    }

    public async Task<List<Prilixor.VendorPortal.Domain.Common.Hospital>> GetHospitalsForDoctorAsync(Guid doctorId, CancellationToken cancellationToken)
    {
        return await commonDb.HospitalDoctors
            .Where(x => x.DoctorId == doctorId)
            .Select(x => x.Hospital)
            .Where(h => !h.IsDeleted)
            .OrderBy(h => h.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<Prilixor.VendorPortal.Domain.Common.Hospital?> GetHospitalByIdAsync(Guid hospitalId, CancellationToken cancellationToken)
    {
        return await commonDb.Hospitals
            .Include(h => h.Doctors)
            .ThenInclude(hd => hd.Doctor)
            .FirstOrDefaultAsync(x => x.Id == hospitalId && !x.IsDeleted, cancellationToken);
    }

    public async Task<List<Prilixor.VendorPortal.Domain.Common.Hospital>> ListHospitalsForAdminAsync(string? searchTerm, bool? isActive, CancellationToken cancellationToken)
    {
        var query = commonDb.Hospitals
            .Include(h => h.Doctors)
            .ThenInclude(hd => hd.Doctor)
            .Where(x => !x.IsDeleted);

        if (isActive.HasValue)
            query = query.Where(x => x.IsActive == isActive.Value);

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = $"%{searchTerm.Trim()}%";
            query = query.Where(x =>
                EF.Functions.ILike(x.Name, term)
                || EF.Functions.ILike(x.City ?? "", term)
                || EF.Functions.ILike(x.AddressLine1 ?? "", term));
        }

        return await query.OrderBy(x => x.Name).Take(200).ToListAsync(cancellationToken);
    }

    public async Task<List<(Guid Id, string Name, string? City, string? State, string? AddressLine1)>> ListHospitalOptionsForAdminAsync(
        string? searchTerm,
        bool? isActive,
        CancellationToken cancellationToken)
    {
        var query = FilterAdminHospitals(commonDb.Hospitals.AsNoTracking(), searchTerm, isActive);
        var rows = await query
            .OrderBy(x => x.Name)
            .Take(2000)
            .Select(x => new { x.Id, x.Name, x.City, x.State, x.AddressLine1 })
            .ToListAsync(cancellationToken);
        return rows.Select(x => (x.Id, x.Name, x.City, x.State, x.AddressLine1)).ToList();
    }

    public async Task<(List<Prilixor.VendorPortal.Domain.Common.Hospital> Items, int TotalCount)> SearchHospitalsForAdminPagedAsync(
        string? searchTerm,
        bool? isActive,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var filtered = FilterAdminHospitals(commonDb.Hospitals.AsNoTracking(), searchTerm, isActive);
        var totalCount = await filtered.CountAsync(cancellationToken);
        var items = await filtered
            .Include(h => h.Doctors)
            .ThenInclude(hd => hd.Doctor)
            .OrderBy(x => x.Name)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    private static IQueryable<Prilixor.VendorPortal.Domain.Common.Hospital> FilterAdminHospitals(
        IQueryable<Prilixor.VendorPortal.Domain.Common.Hospital> query,
        string? searchTerm,
        bool? isActive)
    {
        query = query.Where(x => !x.IsDeleted);

        if (isActive.HasValue)
            query = query.Where(x => x.IsActive == isActive.Value);

        if (string.IsNullOrWhiteSpace(searchTerm))
            return query;

        var term = $"%{searchTerm.Trim()}%";
        return query.Where(x =>
            EF.Functions.ILike(x.Name, term)
            || EF.Functions.ILike(x.City ?? "", term)
            || EF.Functions.ILike(x.AddressLine1 ?? "", term));
    }

    public async Task AddHospitalAsync(Prilixor.VendorPortal.Domain.Common.Hospital hospital, CancellationToken cancellationToken)
    {
        commonDb.Hospitals.Add(hospital);
        await commonDb.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateHospitalAsync(Prilixor.VendorPortal.Domain.Common.Hospital hospital, CancellationToken cancellationToken)
    {
        commonDb.Hospitals.Update(hospital);
        await commonDb.SaveChangesAsync(cancellationToken);
    }

    public async Task SoftDeleteHospitalAsync(Guid hospitalId, Guid? deletedBy, CancellationToken cancellationToken)
    {
        var hospital = await commonDb.Hospitals.FirstOrDefaultAsync(x => x.Id == hospitalId && !x.IsDeleted, cancellationToken);
        if (hospital is null) return;
        hospital.IsDeleted = true;
        hospital.DeletedAt = DateTimeOffset.UtcNow;
        hospital.DeletedBy = deletedBy;
        hospital.IsActive = false;

        var links = await commonDb.HospitalDoctors.Where(x => x.HospitalId == hospitalId).ToListAsync(cancellationToken);
        commonDb.HospitalDoctors.RemoveRange(links);

        await commonDb.SaveChangesAsync(cancellationToken);
    }

    public async Task SetHospitalDoctorLinksAsync(Guid hospitalId, IReadOnlyList<Guid> doctorIds, CancellationToken cancellationToken)
    {
        var existing = await commonDb.HospitalDoctors.Where(x => x.HospitalId == hospitalId).ToListAsync(cancellationToken);
        commonDb.HospitalDoctors.RemoveRange(existing);

        foreach (var doctorId in doctorIds.Distinct())
        {
            commonDb.HospitalDoctors.Add(new Prilixor.VendorPortal.Domain.Common.HospitalDoctor
            {
                HospitalId = hospitalId,
                DoctorId = doctorId,
            });
        }

        await commonDb.SaveChangesAsync(cancellationToken);
    }

    public async Task<List<Prilixor.VendorPortal.Domain.Common.Doctor>> GetDoctorsForHospitalAsync(Guid hospitalId, CancellationToken cancellationToken)
    {
        return await commonDb.HospitalDoctors
            .Where(x => x.HospitalId == hospitalId)
            .Select(x => x.Doctor)
            .Where(d => !d.IsDeleted)
            .OrderBy(d => d.FullName)
            .ToListAsync(cancellationToken);
    }

    public Task SaveCommonChangesAsync(CancellationToken cancellationToken) =>
        commonDb.SaveChangesAsync(cancellationToken);

    public async Task AddCheckoutSessionAsync(CustomerCheckoutSession session, CancellationToken cancellationToken) =>
        await customerDb.CustomerCheckoutSessions.AddAsync(session, cancellationToken);

    public Task UpdateCheckoutSessionAsync(CustomerCheckoutSession session, CancellationToken cancellationToken)
    {
        customerDb.CustomerCheckoutSessions.Update(session);
        return Task.CompletedTask;
    }

    public async Task AddCheckoutSessionOrderAsync(CustomerCheckoutSessionOrder link, CancellationToken cancellationToken) =>
        await customerDb.CustomerCheckoutSessionOrders.AddAsync(link, cancellationToken);

    public Task<List<AbandonedCheckoutDraft>> ListAbandonedCheckoutDraftsAsync(
        DateTime createdBeforeUtc,
        int take,
        CancellationToken cancellationToken) =>
        (from o in customerDb.CustomerRentalOrders.AsNoTracking()
         join s in customerDb.CustomerCheckoutSessions.AsNoTracking() on o.CheckoutSessionId equals s.Id
         where !o.IsDeleted
               && !s.IsDeleted
               && o.Status.ToLower() == "awaiting_payment"
               && o.CreatedOnUtc < createdBeforeUtc
               && s.Status.ToLower() == "created"
               && s.Source.ToLower() != "admin_payment_link"
               && s.Source.ToLower() != "rental_extension"
         orderby o.CreatedOnUtc
         select new AbandonedCheckoutDraft(o.Id, o.CustomerId, s.Id))
        .Take(take)
        .ToListAsync(cancellationToken);

    public Task<CustomerCheckoutSession?> GetCheckoutSessionByIdAsync(Guid sessionId, CancellationToken cancellationToken) =>
        customerDb.CustomerCheckoutSessions
            .Include(x => x.SessionOrders)
            .FirstOrDefaultAsync(x => x.Id == sessionId && !x.IsDeleted, cancellationToken);

    public Task<CustomerCheckoutSession?> GetCheckoutSessionByRazorpayOrderIdAsync(string razorpayOrderId, CancellationToken cancellationToken) =>
        customerDb.CustomerCheckoutSessions
            .Include(x => x.SessionOrders)
            .FirstOrDefaultAsync(x => x.RazorpayOrderId == razorpayOrderId && !x.IsDeleted, cancellationToken);

    public Task<CustomerCheckoutSession?> GetCheckoutSessionByAblePayOrderIdAsync(string ablePayOrderId, CancellationToken cancellationToken) =>
        customerDb.CustomerCheckoutSessions
            .Include(x => x.SessionOrders)
            .FirstOrDefaultAsync(x => x.AblePayOrderId == ablePayOrderId && !x.IsDeleted, cancellationToken);

    public Task<CustomerCheckoutSession?> GetCheckoutSessionByPaymentLinkIdAsync(string paymentLinkId, CancellationToken cancellationToken) =>
        customerDb.CustomerCheckoutSessions
            .Include(x => x.SessionOrders)
            .FirstOrDefaultAsync(x => x.RazorpayPaymentLinkId == paymentLinkId && !x.IsDeleted, cancellationToken);

    public Task<CustomerCheckoutSession?> GetOpenCheckoutSessionByReceiptAsync(string receipt, CancellationToken cancellationToken) =>
        customerDb.CustomerCheckoutSessions
            .Where(x => x.Receipt == receipt && !x.IsDeleted && x.Status == CheckoutSessionStatuses.Created)
            .OrderByDescending(x => x.CreatedOnUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<List<CustomerRentalOrder>> GetOrdersByCheckoutSessionIdAsync(Guid sessionId, CancellationToken cancellationToken) =>
        customerDb.CustomerRentalOrders
            .Where(o => o.CheckoutSessionId == sessionId && !o.IsDeleted)
            .ToListAsync(cancellationToken);

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken) =>

        customerDb.SaveChangesAsync(cancellationToken);

    public async Task<EmergencyListingSnapshot?> GetEmergencyListingSnapshotAsync(Guid listingId, CancellationToken cancellationToken)
    {
        var listing = await vendorDb.VendorProductListings
            .AsNoTracking()
            .Include(l => l.Vendor)
            .ThenInclude(v => v.Profile)
            .Include(l => l.Product)
            .ThenInclude(p => p.Category)
            .FirstOrDefaultAsync(l => l.Id == listingId && !l.IsDeleted, cancellationToken);

        var category = listing?.Product?.Category;
        if (listing is null || category is null || category.IsDeleted)
            return null;

        var vendorName = listing.Vendor?.Profile?.BusinessName;
        if (string.IsNullOrWhiteSpace(vendorName))
            vendorName = listing.Vendor?.Email;
        if (string.IsNullOrWhiteSpace(vendorName))
            vendorName = "Vendor";

        var productName = string.IsNullOrWhiteSpace(listing.ListingTitle)
            ? listing.Product.ProductName
            : listing.ListingTitle;

        return new EmergencyListingSnapshot(
            listing.VendorId,
            vendorName.Trim(),
            productName.Trim(),
            // Product override wins; null means follow the category flag.
            (listing.Product.EmergencySupport ?? category.EmergencySupportEnabled) && category.IsActive);
    }

    public Task<CustomerOrderEmergency?> GetLatestOrderEmergencyAsync(Guid orderId, CancellationToken cancellationToken) =>
        customerDb.CustomerOrderEmergencies
            .Where(x => x.CustomerRentalOrderId == orderId && !x.IsDeleted)
            .OrderByDescending(x => x.CreatedOnUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<CustomerOrderEmergency?> GetActiveOrderEmergencyAsync(Guid orderId, CancellationToken cancellationToken) =>
        customerDb.CustomerOrderEmergencies
            .Where(x => x.CustomerRentalOrderId == orderId
                && !x.IsDeleted
                && (x.Status == EquipmentEmergencyStatuses.Open
                    || x.Status == EquipmentEmergencyStatuses.Acknowledged))
            .OrderByDescending(x => x.CreatedOnUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<CustomerOrderEmergency?> GetOrderEmergencyByIdAsync(Guid emergencyId, CancellationToken cancellationToken) =>
        customerDb.CustomerOrderEmergencies
            .FirstOrDefaultAsync(x => x.Id == emergencyId && !x.IsDeleted, cancellationToken);

    public async Task AddOrderEmergencyAsync(CustomerOrderEmergency emergency, CancellationToken cancellationToken) =>
        await customerDb.CustomerOrderEmergencies.AddAsync(emergency, cancellationToken);

    private IQueryable<CustomerOrderEmergency> EmergenciesByStatus(string? status)
    {
        var query = customerDb.CustomerOrderEmergencies.AsNoTracking().Where(x => !x.IsDeleted);
        return status?.Trim().ToLowerInvariant() switch
        {
            "live" => query.Where(x => x.Status == EquipmentEmergencyStatuses.Open || x.Status == EquipmentEmergencyStatuses.Acknowledged),
            "open" => query.Where(x => x.Status == EquipmentEmergencyStatuses.Open),
            "acknowledged" => query.Where(x => x.Status == EquipmentEmergencyStatuses.Acknowledged),
            "resolved" => query.Where(x => x.Status == EquipmentEmergencyStatuses.Resolved),
            _ => query,
        };
    }

    public Task<List<CustomerOrderEmergency>> ListRecentOrderEmergenciesAsync(int take, Guid? orderId, string? status, CancellationToken cancellationToken) =>
        EmergenciesByStatus(status)
            .Where(x => orderId == null || x.CustomerRentalOrderId == orderId)
            .OrderByDescending(x => x.CreatedOnUtc)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<(List<CustomerOrderEmergency> Items, int TotalCount)> ListOrderEmergencyPageAsync(
        string? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var query = EmergenciesByStatus(status);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(x => x.CreatedOnUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public async Task<(int Open, int Acknowledged, int Resolved)> GetEmergencyStatusCountsAsync(CancellationToken cancellationToken)
    {
        var grouped = await customerDb.CustomerOrderEmergencies
            .AsNoTracking()
            .Where(x => !x.IsDeleted)
            .GroupBy(x => x.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        int Count(string status) => grouped.Where(g => g.Status == status).Sum(g => g.Count);
        return (
            Count(EquipmentEmergencyStatuses.Open),
            Count(EquipmentEmergencyStatuses.Acknowledged),
            Count(EquipmentEmergencyStatuses.Resolved));
    }



    private async Task<VendorProductListing?> LoadListingWithVendorAsync(Guid listingId, CancellationToken cancellationToken) =>

        await vendorDb.VendorProductListings

            .AsNoTracking()

            .Include(l => l.Vendor)

            .ThenInclude(v => v.Profile)

            .Include(l => l.Images)

            .FirstOrDefaultAsync(l => l.Id == listingId && !l.IsDeleted, cancellationToken);



    private static readonly string[] AdminOrderStatusTabs =
    [
        "all", "pending", "confirmed", "in_transit", "active", "returned", "bought_out", "cancelled", "dispatch_failed", "awaiting_payment"
    ];

    private static (DateTime? FromUtc, DateTime? ToUtc) NormalizePlacedWindow(DateTime? fromUtc, DateTime? toUtc)
    {
        if (fromUtc.HasValue && toUtc.HasValue && fromUtc > toUtc)
            return (toUtc, fromUtc);
        return (fromUtc, toUtc);
    }

    private static bool MatchesPlacedInstant(DateTime createdOnUtc, DateTime? fromUtc, DateTime? toUtc)
    {
        if (fromUtc.HasValue && createdOnUtc < fromUtc.Value)
            return false;
        if (toUtc.HasValue && createdOnUtc >= toUtc.Value.AddMinutes(1))
            return false;
        return true;
    }

    private static DateTime? NormalizeAdminOrderInstant(DateTime? value)
    {
        if (value is null) return null;
        var instant = value.Value;
        return instant.Kind switch
        {
            DateTimeKind.Utc => instant,
            DateTimeKind.Local => instant.ToUniversalTime(),
            _ => DateTime.SpecifyKind(instant, DateTimeKind.Utc),
        };
    }

    private static IQueryable<CustomerRentalOrder> ApplyAdminOrderPlacedFilter(
        IQueryable<CustomerRentalOrder> query,
        DateTime? fromUtc,
        DateTime? toUtc)
    {
        if (fromUtc.HasValue)
        {
            var from = fromUtc.Value;
            query = query.Where(o => o.CreatedOnUtc >= from);
        }

        if (toUtc.HasValue)
        {
            // The picker is minute precision. Include every order placed in that minute.
            var endExclusive = toUtc.Value.AddMinutes(1);
            query = query.Where(o => o.CreatedOnUtc < endExclusive);
        }

        return query;
    }

    private static IQueryable<CustomerRentalOrder> ApplyAdminOrderStatusFilter(
        IQueryable<CustomerRentalOrder> query,
        string status)
    {
        return status switch
        {
            "all" or "" => query,
            "pending" => query.Where(o =>
                o.Status.ToLower() == "pending" || o.Status.ToLower() == "awaiting_vendor_acceptance"),
            "in_transit" => query.Where(o => o.Status.ToLower().Contains("transit")),
            "cancelled" => query.Where(o =>
                o.Status.ToLower() == "cancelled" || o.Status.ToLower() == "canceled"),
            "dispatch_failed" => query.Where(o => o.Status.ToLower() == "dispatch_failed"),
            "critical" => query.Where(o =>
                o.Status.ToLower().Contains("dispatch_failed") ||
                o.Status.ToLower().Contains("dispatch failed") ||
                o.Status.ToLower().Contains("cancelled") ||
                o.Status.ToLower().Contains("canceled")),
            _ => query.Where(o => o.Status.ToLower() == status),
        };
    }

    private static bool IsAwaitingPaymentStatus(string? rawStatus) =>
        string.Equals(
            rawStatus?.Trim().Replace('_', ' '),
            "awaiting payment",
            StringComparison.OrdinalIgnoreCase);

    private static bool MatchesAdminOrderStatus(string rawStatus, string tab)
    {
        if (tab is "all" or "") return true;
        var s = rawStatus.Trim().ToLowerInvariant().Replace('_', ' ');
        return tab switch
        {
            "pending" => s is "pending" or "awaiting vendor acceptance",
            "in_transit" => s.Contains("transit", StringComparison.Ordinal),
            "dispatch_failed" => s == "dispatch failed",
            "cancelled" => s is "cancelled" or "canceled",
            "critical" => s.Contains("dispatch failed", StringComparison.Ordinal) ||
                          s is "cancelled" or "canceled",
            _ => s == tab.Replace('_', ' '),
        };
    }

    private static bool MatchesAdminOrderSearch(
        CustomerRentalOrder order,
        IReadOnlyDictionary<Guid, (string ListingTitle, string VendorName)> listingHints,
        string search)
    {
        var q = search.Trim();
        if (q.Length == 0) return true;
        if (order.OrderNumber.Contains(q, StringComparison.OrdinalIgnoreCase)) return true;
        if (order.Id.ToString().Contains(q, StringComparison.OrdinalIgnoreCase)) return true;
        if (order.Customer?.FullName.Contains(q, StringComparison.OrdinalIgnoreCase) == true) return true;
        if (order.Customer?.Email.Contains(q, StringComparison.OrdinalIgnoreCase) == true) return true;
        if (listingHints.TryGetValue(order.VendorProductListingId, out var hint))
        {
            if (hint.ListingTitle.Contains(q, StringComparison.OrdinalIgnoreCase)) return true;
            if (hint.VendorName.Contains(q, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private async Task<Dictionary<string, int>> BuildStatusCountsFromQueryAsync(
        IQueryable<CustomerRentalOrder> query,
        CancellationToken cancellationToken)
    {
        var groups = await query
            .GroupBy(o => o.Status.ToLower())
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        return BuildStatusCountsFromPairs(groups.Select(g => (g.Status, g.Count)));
    }

    private static Dictionary<string, int> BuildStatusCountsFromOrders(IEnumerable<CustomerRentalOrder> orders)
    {
        return BuildStatusCountsFromPairs(
            orders.GroupBy(o => o.Status.Trim().ToLowerInvariant())
                .Select(g => (g.Key, g.Count())));
    }

    private static Dictionary<string, int> BuildStatusCountsFromPairs(IEnumerable<(string Status, int Count)> groups)
    {
        var counts = AdminOrderStatusTabs.ToDictionary(tab => tab, _ => 0);
        foreach (var (status, count) in groups)
        {
            // Unpaid drafts are not real orders yet: they only appear under their own tab.
            if (!IsAwaitingPaymentStatus(status))
                counts["all"] += count;
            foreach (var tab in AdminOrderStatusTabs)
            {
                if (tab == "all") continue;
                if (MatchesAdminOrderStatus(status, tab))
                    counts[tab] += count;
            }
        }
        return counts;
    }

    private async Task<Dictionary<Guid, (string ListingTitle, string VendorName)>> LoadAdminOrderListingHintsAsync(
        IEnumerable<Guid> listingIds,
        CancellationToken cancellationToken)
    {
        var ids = listingIds.Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<Guid, (string, string)>();

        var rows = await vendorDb.VendorProductListings
            .AsNoTracking()
            .Where(l => ids.Contains(l.Id) && !l.IsDeleted)
            .Select(l => new
            {
                l.Id,
                l.ListingTitle,
                VendorName = l.Vendor.Profile != null && l.Vendor.Profile.BusinessName != null
                    ? l.Vendor.Profile.BusinessName
                    : l.Vendor.Email,
            })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(
            r => r.Id,
            r => (r.ListingTitle, string.IsNullOrWhiteSpace(r.VendorName) ? "Vendor" : r.VendorName));
    }

    private async Task<List<AdminOrderListRow>> MapAdminOrderListRowsAsync(
        List<CustomerRentalOrder> orders,
        CancellationToken cancellationToken)
    {
        if (orders.Count == 0)
            return [];

        var listingIds = orders.ConvertAll(o => o.VendorProductListingId);
        var map = await LoadListingsWithVendorAsync(listingIds, cancellationToken);
        var productMap = await LoadProductsWithImagesAsync(map.Values.Select(l => l.ProductId), cancellationToken);
        var variantIds = orders
            .Where(o => o.ProductVariantId.HasValue)
            .Select(o => o.ProductVariantId!.Value)
            .Distinct()
            .ToList();
        var variants = variantIds.Count == 0
            ? new Dictionary<Guid, ProductVariant>()
                : await commonDb.Set<ProductVariant>()
                .AsNoTracking()
                .Where(v => variantIds.Contains(v.Id))
                .ToDictionaryAsync(v => v.Id, cancellationToken);
        var cancelInfos = await GetOrderCancelInfosByOrderIdsAsync(
            orders.Where(o => o.Status.Contains("cancel", StringComparison.OrdinalIgnoreCase))
                .Select(o => o.Id)
                .ToList(),
            cancellationToken);

        return orders.ConvertAll(o =>
        {
            var listing = map.GetValueOrDefault(o.VendorProductListingId);
            var unassigned = string.Equals(o.Status, "dispatch_failed", StringComparison.OrdinalIgnoreCase)
                || string.Equals(o.Status, "awaiting_vendor_acceptance", StringComparison.OrdinalIgnoreCase);
            var vendorName = unassigned
                ? "Unassigned"
                : (listing?.Vendor?.Profile?.BusinessName ?? listing?.Vendor?.Email ?? "Vendor");
            var title = listing?.ListingTitle ?? "Deleted Product";
            if (o.ProductVariantId.HasValue && variants.TryGetValue(o.ProductVariantId.Value, out var variant))
            {
                var desc = Prilixor.VendorPortal.Application.Common.SizeFormatting.Format(variant.SizeValue, variant.SizeUnit);
                if (!string.IsNullOrWhiteSpace(desc))
                    title = $"{title} ({desc})";
            }

            return new AdminOrderListRow(
                o.Id,
                o.OrderNumber,
                o.CustomerId,
                o.Customer?.FullName ?? "Customer",
                o.Customer?.Email ?? "customer@example.com",
                vendorName,
                title,
                o.Status,
                o.OrderType,
                o.Quantity,
                o.RentalDays,
                o.TotalAmount,
                o.DepositAmount,
                o.VendorSubtotalAmount,
                o.CreatedOnUtc,
                o.StartDate,
                o.EndDate,
                ResolveOrderPrimaryImageUrl(listing, productMap),
                o.IsExtended,
                cancelInfos.GetValueOrDefault(o.Id));
        });
    }

    private async Task<Dictionary<Guid, VendorProductListing>> LoadListingsWithVendorAsync(

        IReadOnlyCollection<Guid> listingIds,

        CancellationToken cancellationToken)

    {

        var ids = listingIds.Distinct().ToList();

        if (ids.Count == 0)

            return new Dictionary<Guid, VendorProductListing>();



        var listings = await vendorDb.VendorProductListings

            .AsNoTracking()

            .Include(l => l.Vendor)

            .ThenInclude(v => v.Profile)

            .Include(l => l.Images)

            .Where(l => ids.Contains(l.Id) && !l.IsDeleted)

            .ToListAsync(cancellationToken);



        return listings.ToDictionary(l => l.Id);

    }

    private async Task<List<CustomerRentalOrderWithListing>> AttachVariantDescriptionsAsync(
        List<CustomerRentalOrderWithListing> items,
        CancellationToken cancellationToken)
    {
        var variantIds = items
            .Select(x => x.Order.ProductVariantId)
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();

        if (variantIds.Count == 0) return items;

        var variants = await commonDb.Set<ProductVariant>()
            .AsNoTracking()
            .Where(v => variantIds.Contains(v.Id))
            .ToDictionaryAsync(v => v.Id, cancellationToken);

        return items.Select(item =>
        {
            if (item.Order.ProductVariantId.HasValue &&
                variants.TryGetValue(item.Order.ProductVariantId.Value, out var variant))
            {
                var desc = Prilixor.VendorPortal.Application.Common.SizeFormatting.Format(variant.SizeValue, variant.SizeUnit);
                return item with { VariantDescription = desc };
            }
            return item;
        }).ToList();
    }

    private async Task<CustomerRentalOrderWithListing?> AttachVariantDescriptionAsync(
        CustomerRentalOrderWithListing? item,
        CancellationToken cancellationToken)
    {
        if (item?.Order.ProductVariantId == null) return item;

        var variant = await commonDb.Set<ProductVariant>()
            .AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == item.Order.ProductVariantId.Value, cancellationToken);

        if (variant is not null)
        {
            var desc = Prilixor.VendorPortal.Application.Common.SizeFormatting.Format(variant.SizeValue, variant.SizeUnit);
            return item with { VariantDescription = desc };
        }
        return item;
    }

    private static string AdminExpirationGroupKey(string orderNumber)
    {
        var parts = orderNumber.Split('-', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 3 ? string.Join("-", parts.Take(3)) : orderNumber;
    }

    private static bool MatchesAdminExpirationSearch(
        CustomerRentalOrder order,
        Dictionary<Guid, (string ListingTitle, string VendorName)> hints,
        string search)
    {
        if (order.OrderNumber.Contains(search, StringComparison.OrdinalIgnoreCase))
            return true;

        var groupKey = AdminExpirationGroupKey(order.OrderNumber);
        if (groupKey.Contains(search, StringComparison.OrdinalIgnoreCase))
            return true;

        if ((order.Customer?.FullName ?? string.Empty).Contains(search, StringComparison.OrdinalIgnoreCase))
            return true;

        if (!hints.TryGetValue(order.VendorProductListingId, out var hint))
            return false;

        return hint.ListingTitle.Contains(search, StringComparison.OrdinalIgnoreCase)
            || hint.VendorName.Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<List<ExpiringOrderAggregate>> MapExpiringOrdersAsync(
        IReadOnlyCollection<CustomerRentalOrder> orders,
        CancellationToken cancellationToken)
    {
        if (orders.Count == 0)
        {
            return [];
        }

        var listingIds = orders.Select(o => o.VendorProductListingId).Distinct().ToList();
        var listings = await vendorDb.VendorProductListings
            .AsNoTracking()
            .Include(x => x.Vendor).ThenInclude(v => v.Profile)
            .Include(x => x.Images)
            .Where(x => listingIds.Contains(x.Id) && !x.IsDeleted)
            .ToDictionaryAsync(x => x.Id, cancellationToken);

        var productMap = await LoadProductsWithImagesAsync(
            listings.Values.Select(l => l.ProductId),
            cancellationToken);

        var result = new List<ExpiringOrderAggregate>(orders.Count);
        foreach (var order in orders)
        {
            if (!order.EndDate.HasValue)
                continue;

            var listing = listings.GetValueOrDefault(order.VendorProductListingId);
            if (listing is null)
                continue;

            var vendorName = listing.Vendor.Profile?.BusinessName;
            if (string.IsNullOrWhiteSpace(vendorName))
            {
                vendorName = listing.Vendor.Email;
            }

            result.Add(new ExpiringOrderAggregate(
                order.Id,
                order.OrderNumber,
                order.CustomerId,
                order.Customer?.FullName ?? "Customer",
                listing.VendorId,
                vendorName ?? "Vendor",
                listing.Id,
                listing.ListingTitle,
                order.Status,
                order.OrderType,
                order.EndDate.Value,
                order.EndDate.Value.DayNumber - DateOnly.FromDateTime(DateTime.UtcNow).DayNumber,
                ResolveOrderPrimaryImageUrl(listing, productMap)));
        }

        return result;
    }



    private async Task<IReadOnlyDictionary<Guid, RentalDurationIcon>> GetLiveRentalDurationIconsAsync(
        CancellationToken cancellationToken)
    {
        var rows = await commonDb.RentalDurationIcons
            .AsNoTracking()
            .Where(x => !x.IsDeleted)
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            rows = await vendorDb.RentalDurationIcons
                .AsNoTracking()
                .Where(x => !x.IsDeleted)
                .ToListAsync(cancellationToken);
        }

        return RentalDurationIconLiveResolve.ToLookup(rows);
    }

    private async Task<List<RentalDurationMaster>> GetActiveRentalDurationMastersAsync(
        CancellationToken cancellationToken)
    {
        var rows = await commonDb.RentalDurationMasters
            .AsNoTracking()
            .Where(x => !x.IsDeleted && x.IsActive && x.DurationDays > 0)
            .OrderBy(x => x.DurationDays)
            .ThenBy(x => x.SortOrder)
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
        {
            rows = await vendorDb.RentalDurationMasters
                .AsNoTracking()
                .Where(x => !x.IsDeleted && x.IsActive && x.DurationDays > 0)
                .OrderBy(x => x.DurationDays)
                .ThenBy(x => x.SortOrder)
                .ToListAsync(cancellationToken);
        }

        return rows;
    }

    private async Task<Dictionary<Guid, VendorListingPriceSnapshot>> LoadListingPriceOverridesAsync(
        IReadOnlyCollection<Guid> listingIds,
        CancellationToken cancellationToken)
    {
        if (listingIds.Count == 0)
            return [];

        var rows = await vendorDb.VendorListingPriceOverrides
            .AsNoTracking()
            .Include(x => x.Variants)
            .Where(x => listingIds.Contains(x.VendorProductListingId) && x.IsCustomPricing)
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(
            x => x.VendorProductListingId,
            x => new VendorListingPriceSnapshot
            {
                IsCustomPricing = true,
                DailyRent = x.DailyRent,
                SecurityDeposit = x.SecurityDeposit,
                BuyPrice = x.BuyPrice,
                VendorDailyRent = x.VendorDailyRent,
                VendorBuyPrice = x.VendorBuyPrice,
                Variants = x.Variants.ToDictionary(
                    v => v.ProductVariantId,
                    v => new VendorListingVariantPriceSnapshot(v.BuyPrice, v.VendorPrice)),
            });
    }

    private VendorProductListingAggregate ToAggregate(
        VendorProductListing listing,
        Product product,
        List<Prilixor.VendorPortal.Domain.Vendors.VendorVariantInventory> variantInventory,
        IReadOnlyDictionary<Guid, RentalDurationIcon>? liveIcons = null,
        IReadOnlyList<RentalDurationMaster>? durationMasters = null,
        int? productTotalAvailableQuantity = null,
        List<VariantInventoryItem>? marketplaceVariantInventory = null,
        VendorListingPriceSnapshot? priceOverride = null)
    {
        var inv = listing.Inventory;
        var resolved = ResolveOrderedDistinctListingImages(listing.Images);
        if (resolved.Count == 0)
        {
            resolved = ResolveOrderedDistinctProductImages(product.ProductImages);
        }
        var desc = string.IsNullOrWhiteSpace(product.LongDescription)
            ? product.ShortDescription ?? string.Empty
            : product.LongDescription!;
        var listingAvailable = CatalogListingAvailability.ResolveAvailableQuantity(
            product.Category?.IsChemical == true || product.ChemicalProperty != null,
            inv?.AvailableQuantity ?? listing.AvailableQuantity,
            variantInventory.Count > 0 ? variantInventory.Sum(vi => vi.AvailableQuantity) : null);

        var customVendorPrice = priceOverride?.IsCustomPricing == true;
        var vendorDailyRent = VendorListingPriceSnapshot.Rate(customVendorPrice, priceOverride?.VendorDailyRent, product.VendorDailyRent);
        var vendorBuyPrice = VendorListingPriceSnapshot.Money(customVendorPrice, priceOverride?.VendorBuyPrice, product.VendorBuyPrice);
        var (vendorWeeklyRent, vendorMonthlyRent) = customVendorPrice
            ? VendorListingPriceSnapshot.ScalePeriodRates(product.VendorDailyRent, product.VendorWeeklyRent, product.VendorMonthlyRent, vendorDailyRent)
            : (product.VendorWeeklyRent, product.VendorMonthlyRent);

        return new VendorProductListingAggregate
        {
            ListingId = listing.Id,
            ProductId = listing.ProductId,
            CategoryId = product.CategoryId,
            VendorId = listing.VendorId,
            VendorAccountStatus = listing.Vendor.AccountStatus,
            VendorBusinessName = string.IsNullOrWhiteSpace(listing.Vendor.Profile?.BusinessName)
                ? listing.Vendor.Email
                : listing.Vendor.Profile!.BusinessName,
            VendorLatitude = listing.Vendor.Profile?.Latitude,
            VendorLongitude = listing.Vendor.Profile?.Longitude,
            ListingTitle = string.IsNullOrWhiteSpace(product.ProductName)
                ? listing.ListingTitle
                : product.ProductName,
            ListingStatus = listing.ListingStatus,
            DailyRent = product.DailyRent,
            WeeklyRent = product.WeeklyRent,
            MonthlyRent = product.MonthlyRent,
            SecurityDeposit = product.SecurityDeposit,
            BuyPrice = product.BuyPrice,
            VendorDailyRent = vendorDailyRent,
            VendorWeeklyRent = vendorWeeklyRent,
            VendorMonthlyRent = vendorMonthlyRent,
            VendorSecurityDeposit = product.VendorSecurityDeposit,
            VendorBuyPrice = vendorBuyPrice,
            GstPercent = product.GstPercent,
            IsRentEnabled = product.IsRentEnabled,
            IsBuyEnabled = product.IsBuyEnabled,
            IsChemical = product.Category?.IsChemical ?? false,
            ListingAvailableQuantity = listing.AvailableQuantity,
            CategoryPrescriptionRequired = product.Category?.PrescriptionRequired ?? false,
            CategoryDepositRequired = product.Category?.DepositRequired ?? false,
            CategoryName = product.Category?.CategoryName ?? "General",
            Description = desc,
            ImageUrls = resolved.Select(x => x.Url).ToList(),
            ImageThumbnailUrls = resolved.Select(x => x.ThumbnailUrl ?? "").ToList(),
            InventoryId = inv?.Id,
            InventoryAvailable = listingAvailable,
            ProductTotalAvailableQuantity = productTotalAvailableQuantity ?? listingAvailable,
            MarketplaceVariantInventory = marketplaceVariantInventory
                ?? variantInventory
                    .Select(vi => new VariantInventoryItem(vi.ProductVariantId, vi.AvailableQuantity))
                    .ToList(),
            InventoryReserved = inv?.ReservedQuantity ?? 0,
            InventoryTotal = inv?.TotalQuantity ?? listing.AvailableQuantity,
            InventoryRented = inv?.RentedQuantity ?? 0,
            InventoryBlocked = inv?.BlockedQuantity ?? 0,
            CasNumber = product.ChemicalProperty?.CasNumber,
            ChemicalFormula = product.ChemicalProperty?.ChemicalFormula,
            PurityPercentage = product.ChemicalProperty?.PurityPercentage,
            MolecularWeight = product.ChemicalProperty?.MolecularWeight,
            BaseUnit = product.ChemicalProperty?.BaseUnit,
            SdsDocumentUrl = product.ChemicalProperty?.SdsDocumentUrl,
            CoaDocumentUrl = product.ChemicalProperty?.CoaDocumentUrl,
            Documents = ProductCatalogDocuments.ToDtos(product, fileUrlResolver),
            Variants = product.Variants?.Select(v =>
            {
                var variantPayout = v.VendorPrice;
                if (customVendorPrice && priceOverride!.Variants.TryGetValue(v.Id, out var variantPrice))
                    variantPayout = variantPrice.VendorPrice;

                return new Prilixor.VendorPortal.Application.Onboarding.ProductVariantDto(
                    v.Id.ToString(),
                    v.ProductId.ToString(),
                    v.Sku,
                    v.SizeValue,
                    v.SizeUnit,
                    variantPayout,
                    v.BuyPrice,
                    v.IsActive);
            }).ToList() ?? [],
            RentalPricingPlans = ProductRentalPricingPlanSync.ToProjectedDtos(
                product,
                durationMasters ?? [],
                rentalPricingOptions.Value,
                fileUrlResolver,
                liveIcons),
            VariantInventory = variantInventory
                .Select(vi => new VariantInventoryItem(vi.ProductVariantId, vi.AvailableQuantity))
                .ToList(),
        };
    }

    private readonly record struct ResolvedCatalogImage(string Url, string? ThumbnailUrl);

    private List<ResolvedCatalogImage> ResolveOrderedDistinctListingImages(IEnumerable<VendorProductImage> images)
    {
        var ordered = images.Where(i => !i.IsDeleted)
            .OrderByDescending(i => i.IsPrimary)
            .ThenBy(i => i.DisplayOrder);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<ResolvedCatalogImage>();
        foreach (var im in ordered)
        {
            var key = (im.ImageUrl ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(key)) continue;
            if (!seen.Add(key)) continue;
            var thumb = im.ThumbnailUrl?.Trim();
            list.Add(new ResolvedCatalogImage(
                fileUrlResolver.Resolve(key),
                string.IsNullOrEmpty(thumb) ? null : fileUrlResolver.Resolve(thumb)));
        }

        return list;
    }

    private List<ResolvedCatalogImage> ResolveOrderedDistinctProductImages(IEnumerable<ProductImage> images)
    {
        var ordered = images.Where(i => !i.IsDeleted)
            .OrderByDescending(i => i.IsPrimary)
            .ThenBy(i => i.DisplayOrder);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<ResolvedCatalogImage>();
        foreach (var im in ordered)
        {
            var key = (im.ImageUrl ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(key)) continue;
            if (!seen.Add(key)) continue;
            var thumb = im.ThumbnailUrl?.Trim();
            list.Add(new ResolvedCatalogImage(
                fileUrlResolver.Resolve(key),
                string.IsNullOrEmpty(thumb) ? null : fileUrlResolver.Resolve(thumb)));
        }

        return list;
    }



    private string? ResolveStoredImageUrl(string? imageUrl, string? thumbnailUrl)
    {
        // Same as production: prefer thumbnail when present, then original.
        var thumb = thumbnailUrl?.Trim();
        if (!string.IsNullOrEmpty(thumb))
            return fileUrlResolver.Resolve(thumb);

        var original = imageUrl?.Trim();
        if (!string.IsNullOrEmpty(original))
            return fileUrlResolver.Resolve(original);

        return null;
    }

    private string? ResolvePrimaryListingImageUrl(IEnumerable<VendorProductImage> images)
    {
        var primary = images.Where(i => !i.IsDeleted)
            .OrderByDescending(i => i.IsPrimary)
            .ThenBy(i => i.DisplayOrder)
            .FirstOrDefault();
        if (primary is null) return null;
        return ResolveStoredImageUrl(primary.ImageUrl, primary.ThumbnailUrl);
    }

    private string? ResolvePrimaryProductImageUrl(IEnumerable<ProductImage> images)
    {
        var primary = images.Where(i => !i.IsDeleted)
            .OrderByDescending(i => i.IsPrimary)
            .ThenBy(i => i.DisplayOrder)
            .FirstOrDefault();
        if (primary is null) return null;
        return ResolveStoredImageUrl(primary.ImageUrl, primary.ThumbnailUrl);
    }

    /// <summary>
    /// Prefer listing primary image; fall back to product primary image (same as Browse catalog).
    /// </summary>
    private string? ResolveOrderPrimaryImageUrl(
        VendorProductListing? listing,
        IReadOnlyDictionary<Guid, Product>? productMap = null)
    {
        if (listing is null) return null;
        var listingUrl = ResolvePrimaryListingImageUrl(listing.Images);
        if (!string.IsNullOrWhiteSpace(listingUrl)) return listingUrl;
        if (productMap is null) return null;
        var product = productMap.GetValueOrDefault(listing.ProductId);
        return ResolvePrimaryProductImageUrl(product?.ProductImages ?? []);
    }

    private async Task<Dictionary<Guid, Product>> LoadProductsWithImagesAsync(
        IEnumerable<Guid> productIds,
        CancellationToken cancellationToken)
    {
        var ids = productIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<Guid, Product>();

        var products = await commonDb.Products
            .AsNoTracking()
            .Include(p => p.ProductImages)
            .Include(p => p.Category)
            .Where(p => ids.Contains(p.Id) && !p.IsDeleted)
            .ToListAsync(cancellationToken);

        return products.ToDictionary(p => p.Id);
    }

    public Task<CustomerNotificationPreference?> GetCustomerNotificationPreferenceAsync(Guid customerId, CancellationToken cancellationToken) =>
        customerDb.CustomerNotificationPreferences.FirstOrDefaultAsync(p => p.CustomerId == customerId && !p.IsDeleted, cancellationToken);

    public async Task AddCustomerNotificationPreferenceAsync(CustomerNotificationPreference preference, CancellationToken cancellationToken) =>
        await customerDb.CustomerNotificationPreferences.AddAsync(preference, cancellationToken);

    public Task UpdateCustomerNotificationPreferenceAsync(CustomerNotificationPreference preference, CancellationToken cancellationToken)
    {
        customerDb.CustomerNotificationPreferences.Update(preference);
        return Task.CompletedTask;
    }

    public Task<List<ChatSession>> GetCustomerChatSessionsAsync(Guid customerId, CancellationToken cancellationToken) =>
        customerDb.ChatSessions.Where(s => s.CustomerId == customerId && !s.IsDeleted).OrderByDescending(s => s.LastMessageAt).ToListAsync(cancellationToken);

    public Task<List<ChatSession>> GetVendorChatSessionsAsync(Guid vendorId, CancellationToken cancellationToken) =>
        customerDb.ChatSessions
            .Where(s => s.VendorId == vendorId
                        && !s.IsDeleted
                        && s.CounterpartyType == ChatCounterpartyTypes.Vendor)
            .OrderByDescending(s => s.LastMessageAt)
            .ToListAsync(cancellationToken);

    public Task<List<ChatSession>> GetAdminChatSessionsAsync(CancellationToken cancellationToken) =>
        customerDb.ChatSessions
            .Where(s => !s.IsDeleted && s.CounterpartyType == ChatCounterpartyTypes.Admin)
            .OrderByDescending(s => s.LastMessageAt)
            .ToListAsync(cancellationToken);

    public async Task<(List<ChatSession> Items, int TotalCount)> SearchAdminChatSessionsPagedAsync(
        string? searchTerm,
        int page,
        int pageSize,
        CancellationToken cancellationToken,
        bool unreadOnly = false)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = customerDb.ChatSessions
            .AsNoTracking()
            .Where(s => !s.IsDeleted && s.CounterpartyType == ChatCounterpartyTypes.Admin);

        if (unreadOnly)
        {
            query = query.Where(s => s.Messages.Any(m =>
                !m.IsDeleted && !m.IsRead && m.SenderType == "Customer"));
        }

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = $"%{searchTerm.Trim()}%";
            query = query.Where(s =>
                EF.Functions.ILike(s.Subject, term)
                || customerDb.Customers.Any(c =>
                    c.Id == s.CustomerId && !c.IsDeleted && EF.Functions.ILike(c.FullName, term))
                || (s.OrderId.HasValue && customerDb.CustomerRentalOrders.Any(o =>
                    o.Id == s.OrderId.Value && !o.IsDeleted && EF.Functions.ILike(o.OrderNumber, term))));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var pageIds = await query
            .Select(s => new
            {
                s.Id,
                Unread = s.Messages.Count(m =>
                    !m.IsDeleted && !m.IsRead && m.SenderType == "Customer"),
                s.LastMessageAt
            })
            .OrderByDescending(x => x.Unread > 0)
            .ThenByDescending(x => x.LastMessageAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        var items = pageIds.Count == 0
            ? []
            : await customerDb.ChatSessions
                .AsNoTracking()
                .Where(s => pageIds.Contains(s.Id))
                .ToListAsync(cancellationToken);

        var order = pageIds.Select((id, index) => (id, index)).ToDictionary(x => x.id, x => x.index);
        items = items.OrderBy(s => order.GetValueOrDefault(s.Id, int.MaxValue)).ToList();

        return (items, totalCount);
    }

    public Task<ChatSession?> GetChatSessionAsync(Guid customerId, Guid vendorId, Guid? orderId, CancellationToken cancellationToken)
    {
        if (orderId.HasValue)
        {
            return customerDb.ChatSessions.FirstOrDefaultAsync(s =>
                s.CustomerId == customerId
                && s.VendorId == vendorId
                && s.OrderId == orderId
                && s.CounterpartyType == ChatCounterpartyTypes.Vendor
                && !s.IsDeleted, cancellationToken);
        }
        return customerDb.ChatSessions.FirstOrDefaultAsync(s =>
            s.CustomerId == customerId
            && s.VendorId == vendorId
            && s.OrderId == null
            && s.CounterpartyType == ChatCounterpartyTypes.Vendor
            && !s.IsDeleted, cancellationToken);
    }

    public Task<ChatSession?> GetAdminChatSessionForOrderAsync(Guid customerId, Guid orderId, CancellationToken cancellationToken) =>
        customerDb.ChatSessions.FirstOrDefaultAsync(s =>
            s.CustomerId == customerId
            && s.OrderId == orderId
            && s.CounterpartyType == ChatCounterpartyTypes.Admin
            && !s.IsDeleted, cancellationToken);

    public Task<ChatSession?> GetChatSessionByIdAsync(Guid sessionId, CancellationToken cancellationToken) =>
        customerDb.ChatSessions.FirstOrDefaultAsync(s => s.Id == sessionId && !s.IsDeleted, cancellationToken);

    public async Task AddChatSessionAsync(ChatSession session, CancellationToken cancellationToken) =>
        await customerDb.ChatSessions.AddAsync(session, cancellationToken);

    public Task UpdateChatSessionAsync(ChatSession session, CancellationToken cancellationToken)
    {
        customerDb.ChatSessions.Update(session);
        return Task.CompletedTask;
    }

    public Task<List<ChatMessage>> GetChatMessagesAsync(Guid sessionId, CancellationToken cancellationToken) =>
        customerDb.ChatMessages.Where(m => m.ChatSessionId == sessionId && !m.IsDeleted).OrderBy(m => m.SentAt).ToListAsync(cancellationToken);

    public async Task AddChatMessageAsync(ChatMessage message, CancellationToken cancellationToken) =>
        await customerDb.ChatMessages.AddAsync(message, cancellationToken);

    public Task<int> CountUnreadChatMessagesAsync(Guid sessionId, string senderType, CancellationToken cancellationToken) =>
        customerDb.ChatMessages.CountAsync(
            m => m.ChatSessionId == sessionId
                 && !m.IsDeleted
                 && !m.IsRead
                 && m.SenderType == senderType,
            cancellationToken);

    public Task<int> CountUnreadAdminInboxMessagesAsync(CancellationToken cancellationToken) =>
        customerDb.ChatMessages
            .Where(m => !m.IsDeleted
                        && !m.IsRead
                        && m.SenderType == "Customer"
                        && m.ChatSession!.CounterpartyType == ChatCounterpartyTypes.Admin
                        && !m.ChatSession.IsDeleted)
            .CountAsync(cancellationToken);

    public async Task<Dictionary<Guid, int>> GetUnreadChatCountsBySessionAsync(
        IReadOnlyCollection<Guid> sessionIds,
        string senderType,
        CancellationToken cancellationToken)
    {
        if (sessionIds.Count == 0)
            return new Dictionary<Guid, int>();

        var rows = await customerDb.ChatMessages
            .Where(m => sessionIds.Contains(m.ChatSessionId)
                        && !m.IsDeleted
                        && !m.IsRead
                        && m.SenderType == senderType)
            .GroupBy(m => m.ChatSessionId)
            .Select(g => new { SessionId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(x => x.SessionId, x => x.Count);
    }

    public async Task<int> MarkChatMessagesReadAsync(Guid sessionId, string senderType, CancellationToken cancellationToken)
    {
        var messages = await customerDb.ChatMessages
            .Where(m => m.ChatSessionId == sessionId
                        && !m.IsDeleted
                        && !m.IsRead
                        && m.SenderType == senderType)
            .ToListAsync(cancellationToken);

        if (messages.Count == 0)
            return 0;

        var now = DateTime.UtcNow;
        foreach (var m in messages)
        {
            m.IsRead = true;
            m.ModifiedOnUtc = now;
        }

        return messages.Count;
    }

    public Task<string?> GetVendorBusinessNameAsync(Guid vendorId, CancellationToken cancellationToken) =>
        vendorDb.VendorProfiles.Where(p => p.VendorId == vendorId).Select(p => p.BusinessName).FirstOrDefaultAsync(cancellationToken);

    public Task<List<CustomerFavorite>> GetCustomerFavoritesAsync(Guid customerId, CancellationToken cancellationToken) =>
        customerDb.CustomerFavorites
            .Where(f => f.CustomerId == customerId)
            .OrderByDescending(f => f.AddedAtUtc)
            .ToListAsync(cancellationToken);

    public Task<CustomerFavorite?> GetCustomerFavoriteAsync(Guid customerId, Guid vendorProductListingId, CancellationToken cancellationToken) =>
        customerDb.CustomerFavorites
            .FirstOrDefaultAsync(f => f.CustomerId == customerId && f.VendorProductListingId == vendorProductListingId, cancellationToken);

    public async Task AddCustomerFavoriteAsync(CustomerFavorite favorite, CancellationToken cancellationToken) =>
        await customerDb.CustomerFavorites.AddAsync(favorite, cancellationToken);

    public Task RemoveCustomerFavoriteAsync(CustomerFavorite favorite, CancellationToken cancellationToken)
    {
        customerDb.CustomerFavorites.Remove(favorite);
        return Task.CompletedTask;
    }

    public Task<List<Guid>> GetCustomersByFavoriteListingAsync(Guid vendorProductListingId, CancellationToken cancellationToken) =>
        customerDb.CustomerFavorites
            .Where(f => f.VendorProductListingId == vendorProductListingId)
            .Select(f => f.CustomerId)
            .Distinct()
            .ToListAsync(cancellationToken);

    public async Task<Dictionary<Guid, int>> GetFavoriteCountsByListingsAsync(List<Guid> listingIds, CancellationToken cancellationToken)
    {
        var counts = await customerDb.CustomerFavorites
            .Where(f => listingIds.Contains(f.VendorProductListingId))
            .GroupBy(f => f.VendorProductListingId)
            .Select(g => new { ListingId = g.Key, Count = g.Select(x => x.CustomerId).Distinct().Count() })
            .ToDictionaryAsync(x => x.ListingId, x => x.Count, cancellationToken);
            
        return counts;
    }

    public async Task<Dictionary<Guid, int>> GetFavoriteCountsByProductsAsync(CancellationToken cancellationToken)
    {
        var listingFavorites = await customerDb.CustomerFavorites
            .GroupBy(f => f.VendorProductListingId)
            .Select(g => new { ListingId = g.Key, Count = g.Select(x => x.CustomerId).Distinct().Count() })
            .ToListAsync(cancellationToken);

        var listingIds = listingFavorites.Select(x => x.ListingId).ToList();
        if (listingIds.Count == 0) return new Dictionary<Guid, int>();

        var listingToProduct = await vendorDb.VendorProductListings
            .Where(l => listingIds.Contains(l.Id))
            .Select(l => new { l.Id, l.ProductId })
            .ToListAsync(cancellationToken);

        var productMap = listingToProduct.ToDictionary(x => x.Id, x => x.ProductId);

        var result = new Dictionary<Guid, int>();
        foreach (var lf in listingFavorites)
        {
            if (productMap.TryGetValue(lf.ListingId, out var productId))
            {
                if (result.ContainsKey(productId))
                {
                    result[productId] += lf.Count;
                }
                else
                {
                    result[productId] = lf.Count;
                }
            }
        }

        return result;
    }

    public async Task<Dictionary<Guid, int>> GetFavoriteCountsForProductIdsAsync(
        IReadOnlyCollection<Guid> productIds,
        CancellationToken cancellationToken)
    {
        if (productIds.Count == 0) return [];

        var ids = productIds.Distinct().ToList();
        var listings = await vendorDb.VendorProductListings
            .AsNoTracking()
            .Where(l => ids.Contains(l.ProductId))
            .Select(l => new { l.Id, l.ProductId })
            .ToListAsync(cancellationToken);

        if (listings.Count == 0) return [];

        var listingIds = listings.Select(l => l.Id).ToList();
        var listingCounts = await GetFavoriteCountsByListingsAsync(listingIds, cancellationToken);

        var result = new Dictionary<Guid, int>();
        foreach (var listing in listings)
        {
            if (!listingCounts.TryGetValue(listing.Id, out var count) || count <= 0) continue;
            result[listing.ProductId] = result.GetValueOrDefault(listing.ProductId) + count;
        }

        return result;
    }

    public async Task<List<AdminCustomerListItemDto>> SearchCustomersForAdminAsync(string? search, int page, int pageSize, CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var q = customerDb.Customers.AsNoTracking().Where(c => !c.IsDeleted);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLowerInvariant();
            q = q.Where(c => c.Email.Contains(s) || c.FullName.ToLower().Contains(s) || (c.Phone != null && c.Phone.Contains(s)));
        }

        var customers = await q
            .OrderByDescending(c => c.CreatedOnUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var ids = customers.Select(c => c.Id).ToList();
        var orderCounts = await customerDb.CustomerRentalOrders
            .AsNoTracking()
            .Where(o => ids.Contains(o.CustomerId) && !o.IsDeleted)
            .GroupBy(o => o.CustomerId)
            .Select(g => new { CustomerId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        var countMap = orderCounts.ToDictionary(x => x.CustomerId, x => x.Count);

        return customers.Select(c => new AdminCustomerListItemDto(
            c.Id.ToString(),
            c.Email,
            c.FullName,
            c.Phone,
            c.IsEmailVerified,
            c.LastLoginAt,
            c.CreatedOnUtc,
            countMap.GetValueOrDefault(c.Id),
            ProfilePhotoRules.ResolveUrl(c.ProfilePhotoUrl, fileUrlResolver))).ToList();
    }

    public Task<int> CountCustomersForAdminAsync(string? search, CancellationToken cancellationToken)
    {
        var q = customerDb.Customers.AsNoTracking().Where(c => !c.IsDeleted);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLowerInvariant();
            q = q.Where(c => c.Email.Contains(s) || c.FullName.ToLower().Contains(s) || (c.Phone != null && c.Phone.Contains(s)));
        }

        return q.CountAsync(cancellationToken);
    }

    public async Task<AdminCustomerDetailDto?> GetCustomerDetailForAdminAsync(
        Guid customerId, int ordersPage, int ordersPageSize, CancellationToken cancellationToken)
    {
        var c = await customerDb.Customers.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == customerId && !x.IsDeleted, cancellationToken);
        if (c is null) return null;

        var addresses = await customerDb.CustomerAddresses.AsNoTracking()
            .Where(a => a.CustomerId == customerId && !a.IsDeleted)
            .OrderByDescending(a => a.IsDefault)
            .ThenBy(a => a.CreatedOnUtc)
            .ToListAsync(cancellationToken);

        var orderQuery = customerDb.CustomerRentalOrders.AsNoTracking()
            .Where(o => o.CustomerId == customerId && !o.IsDeleted);

        var orderCount = await orderQuery.CountAsync(cancellationToken);
        var page = Math.Max(1, ordersPage);
        var size = ordersPageSize is < 1 or > 50 ? 10 : ordersPageSize;
        var orders = await orderQuery
            .OrderByDescending(o => o.CreatedOnUtc)
            .Skip((page - 1) * size)
            .Take(size)
            .ToListAsync(cancellationToken);

        return new AdminCustomerDetailDto(
            c.Id.ToString(),
            c.Email,
            c.FullName,
            c.Phone,
            c.IsEmailVerified,
            c.LastLoginAt,
            c.CreatedOnUtc,
            addresses.Select(a => new AdminCustomerAddressDto(
                a.Id.ToString(), a.Label, a.Line1, a.City, a.State, a.Postal, a.IsDefault)).ToList(),
            orders.Select(o => new AdminCustomerOrderSummaryDto(
                o.Id.ToString(), o.OrderNumber, o.Status, o.TotalAmount, o.CreatedOnUtc,
                o.PlacedByAdminId?.ToString())).ToList(),
            orderCount,
            ProfilePhotoRules.ResolveUrl(c.ProfilePhotoUrl, fileUrlResolver));
    }

    public async Task<List<AdminOrderableListingDto>> SearchOrderableListingsForAdminAsync(
        string? search, int take, bool? isChemical, CancellationToken cancellationToken)
    {
        var q = vendorDb.VendorProductListings
            .AsNoTracking()
            .Include(l => l.Vendor)
            .ThenInclude(v => v.Profile)
            .Include(l => l.Images)
            .Include(l => l.Inventory)
            .Where(l =>
                !l.IsDeleted &&
                (EF.Functions.ILike(l.ListingStatus, "active") ||
                 EF.Functions.ILike(l.ListingStatus, "approved")) &&
                !l.Vendor.IsDeleted &&
                EF.Functions.ILike(l.Vendor.AccountStatus, "active"));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(l =>
                EF.Functions.ILike(l.ListingTitle, $"%{s}%") ||
                (l.Vendor.Profile != null && EF.Functions.ILike(l.Vendor.Profile.BusinessName, $"%{s}%")));
        }

        var rows = await q
            .OrderByDescending(l => l.CreatedOnUtc)
            .Take(Math.Max(take * 4, 80))
            .ToListAsync(cancellationToken);

        if (rows.Count == 0 && string.IsNullOrWhiteSpace(search))
            return [];

        var productIds = rows.Select(r => r.ProductId).Distinct().ToList();
        var productQuery = commonDb.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.ProductImages)
            .Include(p => p.Variants)
            .Include(p => p.RentalPricingPlans)
            .Where(p => !p.IsDeleted && p.IsActive && productIds.Contains(p.Id));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            // Also pull products matching name/brand so we can include their vendor listings
            var matchedProductIds = await commonDb.Products
                .AsNoTracking()
                .Where(p => !p.IsDeleted && p.IsActive && (
                    EF.Functions.ILike(p.ProductName, $"%{s}%") ||
                    (p.BrandName != null && EF.Functions.ILike(p.BrandName, $"%{s}%")) ||
                    (p.ModelName != null && EF.Functions.ILike(p.ModelName, $"%{s}%")) ||
                    (p.Category != null && EF.Functions.ILike(p.Category.CategoryName, $"%{s}%"))))
                .Select(p => p.Id)
                .Take(100)
                .ToListAsync(cancellationToken);

            if (matchedProductIds.Count > 0)
            {
                var extraRows = await vendorDb.VendorProductListings
                    .AsNoTracking()
                    .Include(l => l.Vendor)
                    .ThenInclude(v => v.Profile)
                    .Include(l => l.Images)
                    .Include(l => l.Inventory)
                    .Where(l =>
                        !l.IsDeleted &&
                        matchedProductIds.Contains(l.ProductId) &&
                        (EF.Functions.ILike(l.ListingStatus, "active") ||
                         EF.Functions.ILike(l.ListingStatus, "approved")) &&
                        !l.Vendor.IsDeleted &&
                        EF.Functions.ILike(l.Vendor.AccountStatus, "active"))
                    .OrderByDescending(l => l.CreatedOnUtc)
                    .Take(200)
                    .ToListAsync(cancellationToken);

                rows = rows
                    .Concat(extraRows)
                    .GroupBy(r => r.Id)
                    .Select(g => g.First())
                    .ToList();

                productIds = rows.Select(r => r.ProductId).Distinct().ToList();
                productQuery = commonDb.Products
                    .AsNoTracking()
                    .Include(p => p.Category)
                    .Include(p => p.ProductImages)
                    .Include(p => p.Variants)
                    .Include(p => p.RentalPricingPlans)
                    .Where(p => !p.IsDeleted && p.IsActive && productIds.Contains(p.Id));
            }
        }

        var products = await productQuery.ToListAsync(cancellationToken);
        var productMap = products.ToDictionary(p => p.Id);

        IEnumerable<VendorProductListing> filtered = rows;
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            filtered = filtered.Where(r =>
            {
                var product = productMap.GetValueOrDefault(r.ProductId);
                var productName = product?.ProductName ?? string.Empty;
                var brand = product?.BrandName ?? string.Empty;
                var model = product?.ModelName ?? string.Empty;
                var category = product?.Category?.CategoryName ?? string.Empty;
                return productName.Contains(s, StringComparison.OrdinalIgnoreCase) ||
                       brand.Contains(s, StringComparison.OrdinalIgnoreCase) ||
                       model.Contains(s, StringComparison.OrdinalIgnoreCase) ||
                       category.Contains(s, StringComparison.OrdinalIgnoreCase) ||
                       r.ListingTitle.Contains(s, StringComparison.OrdinalIgnoreCase) ||
                       (r.Vendor.Profile?.BusinessName?.Contains(s, StringComparison.OrdinalIgnoreCase) ?? false);
            });
        }

        if (isChemical.HasValue)
        {
            filtered = filtered.Where(r =>
            {
                var product = productMap.GetValueOrDefault(r.ProductId);
                return (product?.Category?.IsChemical ?? false) == isChemical.Value;
            });
        }

        var filteredList = filtered.ToList();
        var variantAvailableSums = await GetVariantAvailableSumsAsync(
            filteredList.Select(l => l.Id).Distinct().ToList(),
            cancellationToken);

        int Qty(VendorProductListing listing) =>
            ResolvePublicAvailableQuantity(
                listing,
                productMap.GetValueOrDefault(listing.ProductId),
                variantAvailableSums);

        return filteredList
            .OrderByDescending(r => Qty(r) > 0 ? 1 : 0)
            .ThenBy(r => r.ListingTitle)
            .Take(take)
            .Select(l =>
            {
                var product = productMap.GetValueOrDefault(l.ProductId);
                var vendorName = l.Vendor.Profile?.BusinessName;
                if (string.IsNullOrWhiteSpace(vendorName))
                    vendorName = l.Vendor.Email;
                var primaryUrl = ResolvePrimaryListingImageUrl(l.Images)
                    ?? ResolvePrimaryProductImageUrl(product?.ProductImages ?? []);
                var availableQuantity = Qty(l);
                var availabilityStatus = CatalogListingAvailability.ToStatus(availableQuantity);
                var (buyPrice, maxBuyPrice) = ResolveCatalogBuyPrices(product);

                return new AdminOrderableListingDto(
                    l.Id.ToString(),
                    l.VendorId.ToString(),
                    l.ProductId.ToString(),
                    string.IsNullOrWhiteSpace(product?.ProductName)
                        ? (string.IsNullOrWhiteSpace(l.ListingTitle) ? "Listing" : l.ListingTitle)
                        : product.ProductName,
                    vendorName ?? "Vendor",
                    product?.Category?.CategoryName ?? "General",
                    product?.Category?.IsChemical ?? false,
                    product?.IsRentEnabled ?? true,
                    product?.IsBuyEnabled ?? false,
                    product?.DailyRent ?? l.DailyRent,
                    product?.WeeklyRent ?? l.WeeklyRent,
                    product?.MonthlyRent ?? l.MonthlyRent,
                    product?.SecurityDeposit ?? l.SecurityDeposit,
                    buyPrice,
                    maxBuyPrice,
                    availableQuantity,
                    availabilityStatus,
                    l.ListingStatus,
                    primaryUrl,
                    product?.Category?.PrescriptionRequired ?? false);
            })
            .ToList();
    }

    public Task<bool> HasActiveOrdersForListingAsync(Guid listingId, CancellationToken cancellationToken)
    {
        var activeStatuses = new[] { "pending", "awaiting_vendor_acceptance", "confirmed", "in_transit", "active" };
        return customerDb.CustomerRentalOrders
            .AnyAsync(o => o.VendorProductListingId == listingId 
                           && activeStatuses.Contains(o.Status) 
                           && !o.IsDeleted, 
                       cancellationToken);
    }

    public Task<List<CustomerRentalOrderExtension>> GetPendingCustomerRentalOrderExtensionsAsync(Guid orderId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerRentalOrderExtensions
            .Where(x => x.CustomerRentalOrderId == orderId && !x.IsDeleted && x.Status == "pending_approval")
            .ToListAsync(cancellationToken);
    }

    public Task<List<CustomerRentalOrderExtension>> GetOpenCustomerRentalOrderExtensionsAsync(Guid orderId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerRentalOrderExtensions
            .Where(x => x.CustomerRentalOrderId == orderId && !x.IsDeleted
                && (x.Status == "pending_approval" || x.Status == "awaiting_payment"))
            .OrderBy(x => x.CreatedOnUtc)
            .ToListAsync(cancellationToken);
    }

    public Task<List<CustomerRentalOrderExtension>> GetCustomerExtensionHistoryAsync(Guid orderId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerRentalOrderExtensions
            .Where(x => x.CustomerRentalOrderId == orderId && !x.IsDeleted
                && (x.Status == "pending_approval" || x.Status == "awaiting_payment" || x.Status == "paid"))
            .OrderBy(x => x.CreatedOnUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<ExtensionPaymentApplyResult> ApplyPaidRentalExtensionAsync(
        Guid extensionId,
        Guid checkoutSessionId,
        string? razorpayPaymentId,
        decimal vendorCredit,
        CancellationToken cancellationToken)
    {
        await using var tx = await customerDb.Database.BeginTransactionAsync(cancellationToken);

        foreach (var entry in customerDb.ChangeTracker.Entries<CustomerRentalOrderExtension>()
                     .Where(e => e.Entity.Id == extensionId)
                     .ToList())
        {
            entry.State = EntityState.Detached;
        }

        var claimed = await customerDb.CustomerRentalOrderExtensions
            .Where(x => x.Id == extensionId && !x.IsDeleted && x.Status == "awaiting_payment")
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Status, "paid")
                .SetProperty(x => x.ModifiedOnUtc, DateTime.UtcNow), cancellationToken);

        if (claimed == 0)
        {
            var current = await customerDb.CustomerRentalOrderExtensions
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == extensionId && !x.IsDeleted, cancellationToken);
            if (string.Equals(current?.Status, "paid", StringComparison.OrdinalIgnoreCase))
            {
                await MarkExtensionCheckoutPaidAsync(checkoutSessionId, razorpayPaymentId, cancellationToken);
                await customerDb.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);
                return ExtensionPaymentApplyResult.AlreadyPaid;
            }

            await tx.RollbackAsync(cancellationToken);
            return ExtensionPaymentApplyResult.NotPayable;
        }

        var extension = await customerDb.CustomerRentalOrderExtensions
            .AsNoTracking()
            .FirstAsync(x => x.Id == extensionId, cancellationToken);

        foreach (var entry in customerDb.ChangeTracker.Entries<CustomerRentalOrder>()
                     .Where(e => e.Entity.Id == extension.CustomerRentalOrderId)
                     .ToList())
        {
            entry.State = EntityState.Detached;
        }

        var order = await customerDb.CustomerRentalOrders
            .FirstAsync(x => x.Id == extension.CustomerRentalOrderId && !x.IsDeleted, cancellationToken);

        order.EndDate = extension.NewEndDate;
        order.RentalDays += extension.AdditionalDays;
        order.SubtotalAmount += extension.ExtensionAmount;
        if (order.VendorSubtotalAmount > 0 && vendorCredit > 0)
            order.VendorSubtotalAmount += vendorCredit;
        order.ServiceFeeAmount += extension.ServiceFeeAmount;
        order.GstAmount += extension.GstAmount;
        order.TotalAmount += extension.TotalAmount;
        order.IsExtended = true;
        order.ModifiedOnUtc = DateTime.UtcNow;

        await MarkExtensionCheckoutPaidAsync(checkoutSessionId, razorpayPaymentId, cancellationToken);
        await customerDb.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return ExtensionPaymentApplyResult.Applied;
    }

    private async Task MarkExtensionCheckoutPaidAsync(Guid checkoutSessionId, string? razorpayPaymentId, CancellationToken cancellationToken)
    {
        var session = await customerDb.CustomerCheckoutSessions
            .FirstOrDefaultAsync(x => x.Id == checkoutSessionId && !x.IsDeleted, cancellationToken);
        if (session is null || string.Equals(session.Status, CheckoutSessionStatuses.Paid, StringComparison.OrdinalIgnoreCase))
            return;

        session.Status = CheckoutSessionStatuses.Paid;
        session.PaidAt = DateTimeOffset.UtcNow;
        session.ModifiedOnUtc = DateTime.UtcNow;
        if (!string.IsNullOrWhiteSpace(razorpayPaymentId))
            session.RazorpayPaymentId = razorpayPaymentId;
    }

    public async Task<List<Guid>> GetOrderIdsWithDuplicatePendingExtensionsAsync(CancellationToken cancellationToken)
    {
        var orderIds = await customerDb.CustomerRentalOrderExtensions
            .Where(x => !x.IsDeleted && x.Status == "pending_approval")
            .Select(x => x.CustomerRentalOrderId)
            .ToListAsync(cancellationToken);

        return orderIds
            .GroupBy(id => id)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToList();
    }

    public Task<List<CustomerRentalOrderBuyout>> GetPendingCustomerRentalOrderBuyoutsAsync(Guid orderId, CancellationToken cancellationToken)
    {
        return customerDb.CustomerRentalOrderBuyouts
            .Where(x => x.CustomerRentalOrderId == orderId && !x.IsDeleted && x.Status == "pending_approval")
            .ToListAsync(cancellationToken);
    }

    public async Task<List<PendingContinuationAggregate>> GetAllPendingContinuationsForAdminAsync(CancellationToken cancellationToken)
    {
        var extensions = await customerDb.CustomerRentalOrderExtensions
            .AsNoTracking()
            .Include(x => x.CustomerRentalOrder)
                .ThenInclude(o => o.Customer)
            .Where(x => !x.IsDeleted && x.Status == "pending_approval")
            .ToListAsync(cancellationToken);

        var buyouts = await customerDb.CustomerRentalOrderBuyouts
            .AsNoTracking()
            .Include(x => x.CustomerRentalOrder)
                .ThenInclude(o => o.Customer)
            .Where(x => !x.IsDeleted && x.Status == "pending_approval")
            .ToListAsync(cancellationToken);

        var listingIds = extensions.Select(x => x.CustomerRentalOrder.VendorProductListingId)
            .Union(buyouts.Select(x => x.CustomerRentalOrder.VendorProductListingId))
            .Distinct()
            .ToList();

        var map = await LoadListingsWithVendorAsync(listingIds, cancellationToken);

        var variantIds = extensions.Select(x => x.CustomerRentalOrder.ProductVariantId)
            .Concat(buyouts.Select(x => x.CustomerRentalOrder.ProductVariantId))
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();
        var variants = variantIds.Count > 0
            ? await commonDb.Set<ProductVariant>()
                .AsNoTracking()
                .Where(v => variantIds.Contains(v.Id))
                .ToDictionaryAsync(v => v.Id, cancellationToken)
            : new Dictionary<Guid, ProductVariant>();

        string ComposeTitle(VendorProductListing? listing, CustomerRentalOrder order)
        {
            var title = listing?.ListingTitle ?? "Deleted Product";
            if (order.ProductVariantId.HasValue && variants.TryGetValue(order.ProductVariantId.Value, out var variant))
            {
                title += $" ({Prilixor.VendorPortal.Application.Common.SizeFormatting.Format(variant.SizeValue, variant.SizeUnit)})";
            }
            return title;
        }

        var result = new List<PendingContinuationAggregate>();

        foreach (var e in extensions)
        {
            var listing = map.GetValueOrDefault(e.CustomerRentalOrder.VendorProductListingId);
            result.Add(new PendingContinuationAggregate(
                e.Id,
                e.CustomerRentalOrderId,
                e.CustomerRentalOrder.OrderNumber,
                e.CustomerRentalOrder.Customer?.FullName ?? "Customer",
                listing?.Vendor?.Profile?.BusinessName ?? listing?.Vendor?.Email ?? "Vendor",
                ComposeTitle(listing, e.CustomerRentalOrder),
                e.TotalAmount,
                e.CreatedOnUtc,
                "extension"
            ));
        }

        foreach (var b in buyouts)
        {
            var listing = map.GetValueOrDefault(b.CustomerRentalOrder.VendorProductListingId);
            result.Add(new PendingContinuationAggregate(
                b.Id,
                b.CustomerRentalOrderId,
                b.CustomerRentalOrder.OrderNumber,
                b.CustomerRentalOrder.Customer?.FullName ?? "Customer",
                listing?.Vendor?.Profile?.BusinessName ?? listing?.Vendor?.Email ?? "Vendor",
                ComposeTitle(listing, b.CustomerRentalOrder),
                b.TotalAmount,
                b.CreatedOnUtc,
                "buyout"
            ));
        }

        return result.OrderByDescending(x => x.CreatedOnUtc).ToList();
    }

    public async Task<(List<PendingContinuationAggregate> Items, int TotalCount)> SearchPendingContinuationsForAdminPagedAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var extensionKeys = await customerDb.CustomerRentalOrderExtensions
            .AsNoTracking()
            .Where(x => !x.IsDeleted && x.Status == "pending_approval")
            .Select(x => new { x.Id, x.CreatedOnUtc, Type = "extension" })
            .ToListAsync(cancellationToken);

        var buyoutKeys = await customerDb.CustomerRentalOrderBuyouts
            .AsNoTracking()
            .Where(x => !x.IsDeleted && x.Status == "pending_approval")
            .Select(x => new { x.Id, x.CreatedOnUtc, Type = "buyout" })
            .ToListAsync(cancellationToken);

        var keys = extensionKeys
            .Concat(buyoutKeys)
            .OrderByDescending(x => x.CreatedOnUtc)
            .ToList();
        var totalCount = keys.Count;
        var pageKeys = keys
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToList();

        var extensionIds = pageKeys.Where(x => x.Type == "extension").Select(x => x.Id).ToList();
        var buyoutIds = pageKeys.Where(x => x.Type == "buyout").Select(x => x.Id).ToList();

        var extensions = extensionIds.Count == 0
            ? []
            : await customerDb.CustomerRentalOrderExtensions
                .AsNoTracking()
                .Include(x => x.CustomerRentalOrder)
                    .ThenInclude(o => o.Customer)
                .Where(x => extensionIds.Contains(x.Id))
                .ToListAsync(cancellationToken);

        var buyouts = buyoutIds.Count == 0
            ? []
            : await customerDb.CustomerRentalOrderBuyouts
                .AsNoTracking()
                .Include(x => x.CustomerRentalOrder)
                    .ThenInclude(o => o.Customer)
                .Where(x => buyoutIds.Contains(x.Id))
                .ToListAsync(cancellationToken);

        var listingIds = extensions.Select(x => x.CustomerRentalOrder.VendorProductListingId)
            .Union(buyouts.Select(x => x.CustomerRentalOrder.VendorProductListingId))
            .Distinct()
            .ToList();
        var map = await LoadListingsWithVendorAsync(listingIds, cancellationToken);

        var variantIds = extensions.Select(x => x.CustomerRentalOrder.ProductVariantId)
            .Concat(buyouts.Select(x => x.CustomerRentalOrder.ProductVariantId))
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();
        var variants = variantIds.Count > 0
            ? await commonDb.Set<ProductVariant>()
                .AsNoTracking()
                .Where(v => variantIds.Contains(v.Id))
                .ToDictionaryAsync(v => v.Id, cancellationToken)
            : new Dictionary<Guid, ProductVariant>();

        string ComposeTitle(VendorProductListing? listing, CustomerRentalOrder order)
        {
            var title = listing?.ListingTitle ?? "Deleted Product";
            if (order.ProductVariantId.HasValue && variants.TryGetValue(order.ProductVariantId.Value, out var variant))
                title += $" ({Prilixor.VendorPortal.Application.Common.SizeFormatting.Format(variant.SizeValue, variant.SizeUnit)})";
            return title;
        }

        var byId = new Dictionary<(string Type, Guid Id), PendingContinuationAggregate>();
        foreach (var e in extensions)
        {
            var listing = map.GetValueOrDefault(e.CustomerRentalOrder.VendorProductListingId);
            byId[("extension", e.Id)] = new PendingContinuationAggregate(
                e.Id,
                e.CustomerRentalOrderId,
                e.CustomerRentalOrder.OrderNumber,
                e.CustomerRentalOrder.Customer?.FullName ?? "Customer",
                listing?.Vendor?.Profile?.BusinessName ?? listing?.Vendor?.Email ?? "Vendor",
                ComposeTitle(listing, e.CustomerRentalOrder),
                e.TotalAmount,
                e.CreatedOnUtc,
                "extension");
        }

        foreach (var b in buyouts)
        {
            var listing = map.GetValueOrDefault(b.CustomerRentalOrder.VendorProductListingId);
            byId[("buyout", b.Id)] = new PendingContinuationAggregate(
                b.Id,
                b.CustomerRentalOrderId,
                b.CustomerRentalOrder.OrderNumber,
                b.CustomerRentalOrder.Customer?.FullName ?? "Customer",
                listing?.Vendor?.Profile?.BusinessName ?? listing?.Vendor?.Email ?? "Vendor",
                ComposeTitle(listing, b.CustomerRentalOrder),
                b.TotalAmount,
                b.CreatedOnUtc,
                "buyout");
        }

        var items = pageKeys
            .Select(key => byId.GetValueOrDefault((key.Type, key.Id)))
            .Where(x => x is not null)
            .Select(x => x!)
            .ToList();

        return (items, totalCount);
    }

    private async Task<List<CustomerRentalOrderWithListing>> AttachMedicalReferencesAsync(List<CustomerRentalOrderWithListing> items, CancellationToken cancellationToken)
    {
        var orderIds = items.Select(x => x.Order.Id).ToList();
        var refs = await customerDb.CustomerOrderDoctorReferences.Where(r => orderIds.Contains(r.CustomerRentalOrderId) && !r.IsDeleted).ToListAsync(cancellationToken);

        var doctorIds = refs.Select(r => r.DoctorId).Distinct().ToList();
        var doctors = doctorIds.Count > 0
            ? await commonDb.Doctors.Where(d => doctorIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id, cancellationToken)
            : new();

        return items.Select(item =>
        {
            var r = refs.FirstOrDefault(x => x.CustomerRentalOrderId == item.Order.Id);
            var doctor = r != null ? doctors.GetValueOrDefault(r.DoctorId) : null;

            if (r != null) item.Order.DoctorReference = r;

            return item with { Doctor = doctor };
        }).ToList();
    }

    private async Task<CustomerRentalOrderWithListing?> AttachMedicalReferenceAsync(CustomerRentalOrderWithListing? item, CancellationToken cancellationToken)
    {
        if (item is null) return null;
        var list = await AttachMedicalReferencesAsync(new List<CustomerRentalOrderWithListing> { item }, cancellationToken);
        return list.FirstOrDefault();
    }

    /// <summary>
    /// Chemicals are priced per packaging size (variants). Prefer active variant buy prices;
    /// fall back to product-level BuyPrice for equipment.
    /// </summary>
    private static (decimal? MinBuyPrice, decimal? MaxBuyPrice) ResolveCatalogBuyPrices(Product? product)
    {
        if (product is null) return (null, null);

        var activeVariantPrices = product.Variants?
            .Where(v => v.IsActive && v.BuyPrice > 0)
            .Select(v => v.BuyPrice)
            .ToList() ?? [];

        if (activeVariantPrices.Count > 0)
        {
            var min = activeVariantPrices.Min();
            var max = activeVariantPrices.Max();
            return (min, max > min ? max : null);
        }

        return (product.BuyPrice, null);
    }

    /// <summary>
    /// Customer-facing stock for one catalog product: every public vendor listing.
    /// Chemicals are grouped by packaging size (ProductVariantId).
    /// </summary>
    private async Task<(int ProductTotal, List<VariantInventoryItem> VariantTotals)> LoadMarketplaceAvailabilityAsync(
        Guid productId,
        bool isChemical,
        CancellationToken cancellationToken)
    {
        var listings = await vendorDb.VendorProductListings
            .AsNoTracking()
            .Include(x => x.Inventory)
            .Where(x =>
                x.ProductId == productId &&
                !x.IsDeleted &&
                !x.Vendor.IsDeleted &&
                (EF.Functions.ILike(x.ListingStatus, "active") || EF.Functions.ILike(x.ListingStatus, "approved")) &&
                EF.Functions.ILike(x.Vendor.AccountStatus, "active"))
            .ToListAsync(cancellationToken);

        if (listings.Count == 0)
            return (0, []);

        if (isChemical)
        {
            var listingIds = listings.Select(l => l.Id).ToList();
            var variantRows = await vendorDb.VendorVariantInventories
                .AsNoTracking()
                .Where(vi => listingIds.Contains(vi.VendorProductListingId))
                .Select(vi => new { vi.ProductVariantId, vi.AvailableQuantity })
                .ToListAsync(cancellationToken);

            var byVariant = CatalogListingAvailability.SumByVariantId(
                variantRows.Select(v => (v.ProductVariantId, v.AvailableQuantity)));
            var variantTotals = byVariant
                .Select(kv => new VariantInventoryItem(kv.Key, kv.Value))
                .ToList();
            var productTotal = variantTotals.Count > 0
                ? CatalogListingAvailability.SumAvailable(variantTotals.Select(v => v.AvailableQuantity))
                : CatalogListingAvailability.SumAvailable(
                    listings.Select(l => l.Inventory?.AvailableQuantity ?? l.AvailableQuantity));
            return (productTotal, variantTotals);
        }

        var equipmentTotal = CatalogListingAvailability.SumAvailable(
            listings.Select(l => l.Inventory?.AvailableQuantity ?? l.AvailableQuantity));
        return (equipmentTotal, []);
    }

    private async Task<Dictionary<Guid, int>> GetVariantAvailableSumsAsync(
        IReadOnlyCollection<Guid> listingIds,
        CancellationToken cancellationToken)
    {
        if (listingIds.Count == 0)
        {
            return [];
        }

        return await vendorDb.VendorVariantInventories
            .AsNoTracking()
            .Where(vi => listingIds.Contains(vi.VendorProductListingId))
            .GroupBy(vi => vi.VendorProductListingId)
            .Select(g => new { ListingId = g.Key, Available = g.Sum(x => x.AvailableQuantity) })
            .ToDictionaryAsync(x => x.ListingId, x => x.Available, cancellationToken);
    }

    private static int ResolvePublicAvailableQuantity(
        VendorProductListing listing,
        Product? product,
        IReadOnlyDictionary<Guid, int> variantAvailableSums)
    {
        var isChemical = product?.Category?.IsChemical == true || product?.ChemicalProperty != null;
        int? variantSum = variantAvailableSums.TryGetValue(listing.Id, out var sum) ? sum : null;
        var listingLevel = listing.Inventory?.AvailableQuantity ?? listing.AvailableQuantity;
        return CatalogListingAvailability.ResolveAvailableQuantity(isChemical, listingLevel, variantSum);
    }
}




