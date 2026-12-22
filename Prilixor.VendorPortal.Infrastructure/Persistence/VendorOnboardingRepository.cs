using Prilixor.Shared.Extensions;
using Prilixor.VendorPortal.Application.Abstractions;
using Prilixor.VendorPortal.Application.Common;
using Prilixor.VendorPortal.Application.Onboarding;
using Prilixor.VendorPortal.Domain.Options;
using Prilixor.VendorPortal.Domain.Vendors;
using Prilixor.VendorPortal.Domain.Auth;
using Prilixor.VendorPortal.Domain.Support;
using Prilixor.Shared.Abstractions.DI;
using Microsoft.EntityFrameworkCore;

namespace Prilixor.VendorPortal.Infrastructure.Persistence;

public sealed class VendorOnboardingRepository(
    ApplicationDbContext dbContext,
    AdminPortalDbContext adminDbContext,
    CommonPortalDbContext commonDbContext,
    IVendorFileUrlResolver fileUrlResolver)
    : IVendorOnboardingRepository, IScopedService
{
    public Task<Vendor?> GetVendorByIdAsync(Guid vendorId, CancellationToken cancellationToken)
    {
        return dbContext.Vendors
            .FirstOrDefaultAsync(x => x.Id == vendorId && !x.IsDeleted, cancellationToken);
    }

    public Task<Vendor?> GetVendorByEmailAsync(string email, CancellationToken cancellationToken)
    {
        var normalized = email.Trim().ToLowerInvariant();
        return dbContext.Vendors
            .FirstOrDefaultAsync(x => x.Email == normalized && !x.IsDeleted, cancellationToken);
    }

    public Task<Vendor?> GetVendorByPhoneAsync(string phoneNumber, CancellationToken cancellationToken)
    {
        var normalized = IndianMobilePhone.NormalizeDigits(phoneNumber);
        if (string.IsNullOrEmpty(normalized))
            return Task.FromResult<Vendor?>(null);

        return dbContext.Vendors
            .FirstOrDefaultAsync(x => x.SupportPhone == normalized && !x.IsDeleted, cancellationToken);
    }

    public Task<Vendor?> GetVendorByEmailVerificationTokenAsync(string token, CancellationToken cancellationToken)
    {
        var normalized = token.Trim();
        return dbContext.Vendors
            .FirstOrDefaultAsync(x => x.EmailVerificationToken == normalized && !x.IsDeleted, cancellationToken);
    }

    public Task<List<Vendor>> GetVendorsAsync(CancellationToken cancellationToken)
    {
        return dbContext.Vendors
            .Include(x => x.Documents)
            .Where(x => !x.IsDeleted)
            .ToListAsync(cancellationToken);
    }

    public async Task<AdminVendorListResult> SearchVendorSummariesAsync(
        AdminVendorListQuerySpec spec,
        CancellationToken cancellationToken)
    {
        var page = Math.Max(1, spec.Page);
        var pageSize = Math.Clamp(spec.PageSize, 1, 100);
        var search = spec.Search?.Trim() ?? string.Empty;
        var status = (spec.Status ?? "all").Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(status)) status = "all";

        var query = dbContext.Vendors
            .AsNoTracking()
            .Where(v => !v.IsDeleted);

        if (status != "all")
        {
            query = query.Where(v => v.AccountStatus.ToLower() == status);
        }

        if (!string.IsNullOrEmpty(search))
        {
            var s = search.ToLower();
            query = query.Where(v =>
                v.Email.ToLower().Contains(s) ||
                (v.Profile != null && !v.Profile.IsDeleted && (
                    v.Profile.BusinessName.ToLower().Contains(s) ||
                    v.Profile.OwnerName.ToLower().Contains(s) ||
                    v.Profile.City.ToLower().Contains(s))));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderBy(v =>
                v.Profile != null && !v.Profile.IsDeleted && v.Profile.BusinessName != ""
                    ? v.Profile.BusinessName
                    : v.Email)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(v => new AdminVendorListRow(
                v.Id.ToString(),
                v.Email,
                v.AccountStatus,
                v.Profile != null && !v.Profile.IsDeleted ? v.Profile.BusinessName : null,
                v.Profile != null && !v.Profile.IsDeleted ? v.Profile.OwnerName : null,
                v.Profile != null && !v.Profile.IsDeleted ? v.Profile.City : null,
                v.Documents.Count(d => !d.IsDeleted),
                v.ProductListings.Count(l => !l.IsDeleted),
                v.ProfilePhotoUrl))
            .ToListAsync(cancellationToken);

        return new AdminVendorListResult
        {
            Items = rows.Select(r => r with
            {
                ProfilePhotoUrl = ProfilePhotoRules.ResolveUrl(r.ProfilePhotoUrl, fileUrlResolver)
            }).ToList(),
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize,
        };
    }

    public async Task<AdminVerificationListResult> SearchVendorVerificationSummariesAsync(
        AdminVerificationListQuerySpec spec,
        CancellationToken cancellationToken)
    {
        var page = Math.Max(1, spec.Page);
        var pageSize = Math.Clamp(spec.PageSize, 1, 100);
        var search = spec.Search?.Trim() ?? string.Empty;
        var status = (spec.Status ?? "all").Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(status)) status = "all";

        var query = dbContext.Vendors
            .AsNoTracking()
            .Where(v => !v.IsDeleted)
            .Where(v => v.Profile != null && !v.Profile.IsDeleted)
            .Where(v => v.RegistrationStage != "email_registered" && v.RegistrationStage != "profile_pending");

        if (status != "all")
        {
            query = query.Where(v => v.AccountStatus.ToLower() == status);
        }

        if (!string.IsNullOrEmpty(search))
        {
            var s = search.ToLower();
            query = query.Where(v =>
                v.Email.ToLower().Contains(s) ||
                (v.Profile != null && !v.Profile.IsDeleted && v.Profile.BusinessName.ToLower().Contains(s)));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(v => v.CreatedOnUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(v => new AdminVerificationListRow(
                v.Id.ToString(),
                v.Email,
                v.AccountStatus,
                v.RegistrationStage,
                v.IsEmailVerified,
                v.Profile != null && !v.Profile.IsDeleted ? v.Profile.BusinessName : null,
                v.ProfilePhotoUrl))
            .ToListAsync(cancellationToken);

        return new AdminVerificationListResult
        {
            Items = rows.Select(r => r with
            {
                ProfilePhotoUrl = ProfilePhotoRules.ResolveUrl(r.ProfilePhotoUrl, fileUrlResolver)
            }).ToList(),
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize,
        };
    }

    public async Task AddVendorAsync(Vendor vendor, CancellationToken cancellationToken)
    {
        await dbContext.Vendors.AddAsync(vendor, cancellationToken);
    }

    public Task UpdateVendorAsync(Vendor vendor, CancellationToken cancellationToken)
    {
        dbContext.Vendors.Update(vendor);
        return Task.CompletedTask;
    }

    public Task<VendorProfile?> GetVendorProfileAsync(Guid vendorId, CancellationToken cancellationToken)
    {
        return dbContext.VendorProfiles
            .FirstOrDefaultAsync(x => x.VendorId == vendorId && !x.IsDeleted, cancellationToken);
    }

    public async Task UpsertVendorProfileAsync(VendorProfile profile, CancellationToken cancellationToken)
    {
        if (profile.Id == Guid.Empty)
        {
            await dbContext.VendorProfiles.AddAsync(profile, cancellationToken);
            return;
        }

        dbContext.VendorProfiles.Update(profile);
    }

    public async Task AddVendorDocumentAsync(VendorDocument document, CancellationToken cancellationToken)
    {
        await dbContext.VendorDocuments.AddAsync(document, cancellationToken);
    }

    public Task<List<VendorDocument>> GetVendorDocumentsAsync(Guid vendorId, CancellationToken cancellationToken)
    {
        return dbContext.VendorDocuments
            .Where(x => x.VendorId == vendorId && !x.IsDeleted)
            .OrderByDescending(x => x.CreatedOnUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> AreAllVendorDocumentsApprovedAsync(Guid vendorId, CancellationToken cancellationToken)
    {
        var documents = await dbContext.VendorDocuments
            .Where(x => x.VendorId == vendorId && !x.IsDeleted)
            .ToListAsync(cancellationToken);

        if (documents.Count == 0) return false;

        return documents.All(d => d.VerificationStatus == "approved");
    }

    public Task<VendorDocument?> GetVendorDocumentByIdAsync(Guid vendorId, Guid documentId, CancellationToken cancellationToken)
    {
        return dbContext.VendorDocuments
            .FirstOrDefaultAsync(x => x.Id == documentId && x.VendorId == vendorId && !x.IsDeleted, cancellationToken);
    }

    public Task UpdateVendorDocumentAsync(VendorDocument document, CancellationToken cancellationToken)
    {
        dbContext.VendorDocuments.Update(document);
        return Task.CompletedTask;
    }

    public async Task AddVerificationRequestAsync(VendorVerificationRequest request, CancellationToken cancellationToken)
    {
        await dbContext.VendorVerificationRequests.AddAsync(request, cancellationToken);
    }

    public Task<List<VendorVerificationRequest>> GetVerificationRequestsAsync(Guid vendorId, CancellationToken cancellationToken)
    {
        return dbContext.VendorVerificationRequests
            .Where(x => x.VendorId == vendorId && !x.IsDeleted)
            .OrderByDescending(x => x.SubmittedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task AddVendorServiceAreaAsync(VendorServiceArea serviceArea, CancellationToken cancellationToken)
    {
        await dbContext.VendorServiceAreas.AddAsync(serviceArea, cancellationToken);
    }

    public Task<VendorServiceArea?> GetVendorServiceAreaByIdAsync(Guid vendorId, Guid serviceAreaId, CancellationToken cancellationToken)
    {
        return dbContext.VendorServiceAreas
            .FirstOrDefaultAsync(x => x.Id == serviceAreaId && x.VendorId == vendorId && !x.IsDeleted, cancellationToken);
    }

    public Task<List<VendorServiceArea>> GetVendorServiceAreasAsync(Guid vendorId, CancellationToken cancellationToken)
    {
        return dbContext.VendorServiceAreas
            .Where(x => x.VendorId == vendorId && !x.IsDeleted)
            .OrderByDescending(x => x.CreatedOnUtc)
            .ToListAsync(cancellationToken);
    }

    public Task<VendorWorkingHour?> GetVendorWorkingHourByDayAsync(Guid vendorId, short dayOfWeek, CancellationToken cancellationToken)
    {
        return dbContext.VendorWorkingHours
            .FirstOrDefaultAsync(x => x.VendorId == vendorId && x.DayOfWeek == dayOfWeek && !x.IsDeleted, cancellationToken);
    }

    public async Task UpsertVendorWorkingHourAsync(VendorWorkingHour workingHour, CancellationToken cancellationToken)
    {
        if (workingHour.Id == Guid.Empty)
        {
            await dbContext.VendorWorkingHours.AddAsync(workingHour, cancellationToken);
            return;
        }

        dbContext.VendorWorkingHours.Update(workingHour);
    }

    public Task<List<VendorWorkingHour>> GetVendorWorkingHoursAsync(Guid vendorId, CancellationToken cancellationToken)
    {
        return dbContext.VendorWorkingHours
            .Where(x => x.VendorId == vendorId && !x.IsDeleted)
            .OrderBy(x => x.DayOfWeek)
            .ToListAsync(cancellationToken);
    }

    public Task<VendorAvailabilityOverride?> GetVendorAvailabilityOverrideByDateAsync(Guid vendorId, DateOnly overrideDate, CancellationToken cancellationToken)
    {
        return dbContext.VendorAvailabilityOverrides
            .FirstOrDefaultAsync(x => x.VendorId == vendorId && x.OverrideDate == overrideDate, cancellationToken);
    }

    public Task<VendorAvailabilityOverride?> GetVendorAvailabilityOverrideByIdAsync(Guid vendorId, Guid overrideId, CancellationToken cancellationToken)
    {
        return dbContext.VendorAvailabilityOverrides
            .FirstOrDefaultAsync(x => x.Id == overrideId && x.VendorId == vendorId && !x.IsDeleted, cancellationToken);
    }

    public async Task UpsertVendorAvailabilityOverrideAsync(VendorAvailabilityOverride availabilityOverride, CancellationToken cancellationToken)
    {
        if (availabilityOverride.Id == Guid.Empty)
        {
            await dbContext.VendorAvailabilityOverrides.AddAsync(availabilityOverride, cancellationToken);
            return;
        }

        dbContext.VendorAvailabilityOverrides.Update(availabilityOverride);
    }

    public Task<List<VendorAvailabilityOverride>> GetVendorAvailabilityOverridesAsync(Guid vendorId, CancellationToken cancellationToken)
    {
        return dbContext.VendorAvailabilityOverrides
            .Where(x => x.VendorId == vendorId && !x.IsDeleted)
            .OrderByDescending(x => x.OverrideDate)
            .ToListAsync(cancellationToken);
    }

    public Task<VendorBankAccount?> GetVendorBankAccountByIdAsync(Guid vendorId, Guid bankAccountId, CancellationToken cancellationToken)
    {
        return dbContext.VendorBankAccounts
            .FirstOrDefaultAsync(x => x.Id == bankAccountId && x.VendorId == vendorId && !x.IsDeleted, cancellationToken);
    }

    public async Task AddVendorBankAccountAsync(VendorBankAccount bankAccount, CancellationToken cancellationToken)
    {
        await dbContext.VendorBankAccounts.AddAsync(bankAccount, cancellationToken);
    }

    public Task UpdateVendorBankAccountAsync(VendorBankAccount bankAccount, CancellationToken cancellationToken)
    {
        dbContext.VendorBankAccounts.Update(bankAccount);
        return Task.CompletedTask;
    }

    public Task<List<VendorBankAccount>> GetVendorBankAccountsAsync(Guid vendorId, CancellationToken cancellationToken)
    {
        return dbContext.VendorBankAccounts
            .Where(x => x.VendorId == vendorId && !x.IsDeleted)
            .OrderByDescending(x => x.CreatedOnUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<ProductCategory?> GetProductCategoryByIdAsync(Guid categoryId, CancellationToken cancellationToken)
    {
        var category = await commonDbContext.ProductCategories
            .FirstOrDefaultAsync(x => x.Id == categoryId && !x.IsDeleted, cancellationToken);

        if (category is not null)
        {
            return category;
        }

        return await dbContext.ProductCategories
            .FirstOrDefaultAsync(x => x.Id == categoryId && !x.IsDeleted, cancellationToken);
    }

    public async Task AddProductCategoryAsync(ProductCategory category, CancellationToken cancellationToken)
    {
        await commonDbContext.ProductCategories.AddAsync(category, cancellationToken);

        var legacyCategory = await dbContext.ProductCategories
            .FirstOrDefaultAsync(x => x.Id == category.Id, cancellationToken);
        if (legacyCategory is null)
        {
            await dbContext.ProductCategories.AddAsync(CloneCategory(category), cancellationToken);
            return;
        }

        CopyCategoryValues(category, legacyCategory);
        dbContext.ProductCategories.Update(legacyCategory);
    }

    public async Task UpdateProductCategoryAsync(ProductCategory category, CancellationToken cancellationToken)
    {
        commonDbContext.ProductCategories.Update(category);

        var legacyCategory = await dbContext.ProductCategories
            .FirstOrDefaultAsync(x => x.Id == category.Id, cancellationToken);
        if (legacyCategory is null)
        {
            await dbContext.ProductCategories.AddAsync(CloneCategory(category), cancellationToken);
            return;
        }

        CopyCategoryValues(category, legacyCategory);
        dbContext.ProductCategories.Update(legacyCategory);
    }

    public async Task DeleteProductCategoryAsync(Guid categoryId, CancellationToken cancellationToken)
    {
        var category = await commonDbContext.ProductCategories
            .FirstOrDefaultAsync(x => x.Id == categoryId && !x.IsDeleted, cancellationToken);

        if (category is not null)
        {
            category.IsDeleted = true;
            category.DeletedAt = DateTimeOffset.UtcNow;
            commonDbContext.ProductCategories.Update(category);
        }

        var legacyCategory = await dbContext.ProductCategories
            .FirstOrDefaultAsync(x => x.Id == categoryId && !x.IsDeleted, cancellationToken);
        if (legacyCategory is not null)
        {
            legacyCategory.IsDeleted = true;
            legacyCategory.DeletedAt = DateTimeOffset.UtcNow;
            dbContext.ProductCategories.Update(legacyCategory);
        }
    }

    public async Task<List<ProductCategory>> GetProductCategoriesAsync(CancellationToken cancellationToken, bool includeDeleted = false)
    {
        var commonQuery = commonDbContext.ProductCategories.AsQueryable();
        if (!includeDeleted)
        {
            commonQuery = commonQuery.Where(x => !x.IsDeleted);
        }
        var categories = await commonQuery
            .OrderBy(x => x.CategoryName)
            .ToListAsync(cancellationToken);

        if (categories.Count > 0)
        {
            return categories;
        }

        var query = dbContext.ProductCategories.AsQueryable();
        if (!includeDeleted)
        {
            query = query.Where(x => !x.IsDeleted);
        }
        return await query
            .OrderBy(x => x.CategoryName)
            .ToListAsync(cancellationToken);
    }

    public async Task<Product?> GetProductByIdAsync(Guid productId, CancellationToken cancellationToken)
    {
        var product = await commonDbContext.Products
            .Include(x => x.Category)
            .Include(x => x.ChemicalProperty)
            .Include(x => x.ProductImages)
            .Include(x => x.ProductDocuments)
            .Include(x => x.Variants)
            .Include(x => x.RentalPricingPlans)
            .FirstOrDefaultAsync(x => x.Id == productId && !x.IsDeleted, cancellationToken);
        if (product is not null)
        {
            return product;
        }

        return await dbContext.Products
            .Include(x => x.Category)
            .Include(x => x.ChemicalProperty)
            .Include(x => x.ProductImages)
            .Include(x => x.ProductDocuments)
            .Include(x => x.Variants)
            .Include(x => x.RentalPricingPlans)
            .FirstOrDefaultAsync(x => x.Id == productId && !x.IsDeleted, cancellationToken);
    }

    public async Task AddProductAsync(Product product, CancellationToken cancellationToken)
    {
        await commonDbContext.Products.AddAsync(product, cancellationToken);

        var legacyProduct = await dbContext.Products
            .Include(x => x.ChemicalProperty)
            .Include(x => x.Variants)
            .Include(x => x.RentalPricingPlans)
            .FirstOrDefaultAsync(x => x.Id == product.Id, cancellationToken);
        if (legacyProduct is null)
        {
            await dbContext.Products.AddAsync(CloneProduct(product), cancellationToken);
            return;
        }

        CopyProductValues(product, legacyProduct);
        await EnsureRentalPricingPlanGraphAsync(dbContext, legacyProduct, cancellationToken);
        await EnsureVariantAndChemicalGraphAsync(dbContext, legacyProduct, cancellationToken);
    }

    public async Task UpdateProductAsync(Product product, CancellationToken cancellationToken)
    {
        // Product is usually already tracked from GetProductByIdAsync.
        // Do NOT call Products.Update(product): EF marks newly added rental plans
        // (Ids already assigned via CreateVersion7) as Modified, which emits
        // UPDATE … WHERE id = @id and throws DbUpdateConcurrencyException (0 rows).
        if (commonDbContext.Entry(product).State == EntityState.Detached)
        {
            commonDbContext.Attach(product);
            commonDbContext.Entry(product).State = EntityState.Modified;
        }

        await EnsureRentalPricingPlanGraphAsync(commonDbContext, product, cancellationToken);
        await EnsureVariantAndChemicalGraphAsync(commonDbContext, product, cancellationToken);

        // Must include ChemicalProperty/Variants/Plans so CopyProductValues updates existing rows
        // instead of inserting duplicates (uq_chemical_properties_product / sku uniqueness).
        var legacyProduct = await dbContext.Products
            .Include(x => x.ChemicalProperty)
            .Include(x => x.Variants)
            .Include(x => x.RentalPricingPlans)
            .FirstOrDefaultAsync(x => x.Id == product.Id, cancellationToken);
        if (legacyProduct is null)
        {
            await dbContext.Products.AddAsync(CloneProduct(product), cancellationToken);
            return;
        }

        CopyProductValues(product, legacyProduct);
        await EnsureRentalPricingPlanGraphAsync(dbContext, legacyProduct, cancellationToken);
        await EnsureVariantAndChemicalGraphAsync(dbContext, legacyProduct, cancellationToken);
    }

    /// <summary>
    /// Keep rental-plan change-tracker states correct after collection sync:
    /// missing rows → Added, removed tracked plans → Deleted.
    /// </summary>
    private static async Task EnsureRentalPricingPlanGraphAsync(
        DbContext ctx,
        Product product,
        CancellationToken cancellationToken)
    {
        var keepIds = product.RentalPricingPlans?.Select(p => p.Id).ToHashSet() ?? [];

        if (product.RentalPricingPlans != null)
        {
            foreach (var plan in product.RentalPricingPlans)
            {
                var entry = ctx.Entry(plan);
                if (entry.State == EntityState.Detached)
                {
                    var exists = await ctx.Set<ProductRentalPricingPlan>()
                        .AsNoTracking()
                        .AnyAsync(p => p.Id == plan.Id, cancellationToken);
                    if (exists)
                    {
                        ctx.Attach(plan);
                        ctx.Entry(plan).State = EntityState.Modified;
                    }
                    else
                    {
                        ctx.Add(plan);
                    }

                    continue;
                }

                // Attach/Update can flip brand-new children (pre-assigned Ids) to Modified.
                if (entry.State == EntityState.Modified)
                {
                    var exists = await ctx.Set<ProductRentalPricingPlan>()
                        .AsNoTracking()
                        .AnyAsync(p => p.Id == plan.Id, cancellationToken);
                    if (!exists)
                    {
                        entry.State = EntityState.Added;
                    }
                }
            }
        }

        foreach (var orphan in ctx.ChangeTracker.Entries<ProductRentalPricingPlan>()
                     .Where(e => e.Entity.ProductId == product.Id
                                 && e.State is not (EntityState.Deleted or EntityState.Detached)
                                 && !keepIds.Contains(e.Entity.Id))
                     .ToList())
        {
            orphan.State = EntityState.Deleted;
        }
    }

    /// <summary>
    /// Same store-generated-key trap as rental plans: chemical updates assign Guids on
    /// packaging sizes and chemical_properties, then copy them into the vendor DB. EF
    /// treats a non-empty Guid as an existing row (Modified) and UPDATE affects 0 rows.
    /// </summary>
    private static async Task EnsureVariantAndChemicalGraphAsync(
        DbContext ctx,
        Product product,
        CancellationToken cancellationToken)
    {
        ctx.ChangeTracker.DetectChanges();

        if (product.ChemicalProperty != null)
        {
            var chem = product.ChemicalProperty;
            var existingChem = await ctx.Set<ChemicalProperty>()
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == chem.Id || c.ProductId == product.Id, cancellationToken);

            if (existingChem is not null && existingChem.Id != chem.Id)
            {
                var tracked = ctx.Set<ChemicalProperty>().Local.FirstOrDefault(c => c.Id == existingChem.Id)
                    ?? await ctx.Set<ChemicalProperty>().FirstAsync(c => c.Id == existingChem.Id, cancellationToken);
                tracked.CasNumber = chem.CasNumber;
                tracked.ChemicalFormula = chem.ChemicalFormula;
                tracked.PurityPercentage = chem.PurityPercentage;
                tracked.MolecularWeight = chem.MolecularWeight;
                tracked.BaseUnit = chem.BaseUnit;
                tracked.SdsDocumentUrl = chem.SdsDocumentUrl;
                tracked.CoaDocumentUrl = chem.CoaDocumentUrl;

                var chemEntry = ctx.Entry(chem);
                if (!ReferenceEquals(tracked, chem) && chemEntry.State != EntityState.Detached)
                {
                    chemEntry.State = EntityState.Detached;
                }

                product.ChemicalProperty = tracked;
            }
            else
            {
                await EnsurePreKeyedChildStateAsync(ctx, chem, cancellationToken);
            }
        }

        var keepIds = product.Variants?.Select(v => v.Id).ToHashSet() ?? [];

        if (product.Variants != null)
        {
            foreach (var variant in product.Variants)
            {
                await EnsurePreKeyedChildStateAsync(ctx, variant, cancellationToken);
            }
        }

        foreach (var orphan in ctx.ChangeTracker.Entries<ProductVariant>()
                     .Where(e => e.Entity.ProductId == product.Id
                                 && e.State is not (EntityState.Deleted or EntityState.Detached)
                                 && !keepIds.Contains(e.Entity.Id))
                     .ToList())
        {
            orphan.State = EntityState.Deleted;
        }

        foreach (var deleted in ctx.ChangeTracker.Entries<ProductVariant>()
                     .Where(e => e.Entity.ProductId == product.Id && e.State == EntityState.Deleted)
                     .ToList())
        {
            var exists = await ctx.Set<ProductVariant>()
                .AsNoTracking()
                .AnyAsync(v => v.Id == deleted.Entity.Id, cancellationToken);
            if (!exists)
            {
                deleted.State = EntityState.Detached;
            }
        }
    }

    private static async Task EnsurePreKeyedChildStateAsync<T>(
        DbContext ctx,
        T entity,
        CancellationToken cancellationToken) where T : class
    {
        var entry = ctx.Entry(entity);
        var id = entry.Property("Id").CurrentValue is Guid guid ? guid : Guid.Empty;
        if (id == Guid.Empty)
        {
            return;
        }

        if (entry.State == EntityState.Detached)
        {
            var exists = await ctx.Set<T>()
                .AsNoTracking()
                .AnyAsync(e => EF.Property<Guid>(e, "Id") == id, cancellationToken);
            if (exists)
            {
                ctx.Attach(entity);
                ctx.Entry(entity).State = EntityState.Modified;
            }
            else
            {
                ctx.Add(entity);
            }

            return;
        }

        if (entry.State == EntityState.Modified)
        {
            var exists = await ctx.Set<T>()
                .AsNoTracking()
                .AnyAsync(e => EF.Property<Guid>(e, "Id") == id, cancellationToken);
            if (!exists)
            {
                entry.State = EntityState.Added;
            }
        }
    }

    public async Task DeleteProductAsync(Guid productId, CancellationToken cancellationToken)
    {
        var product = await commonDbContext.Products
            .FirstOrDefaultAsync(x => x.Id == productId && !x.IsDeleted, cancellationToken);

        if (product is not null)
        {
            product.IsDeleted = true;
            product.DeletedAt = DateTimeOffset.UtcNow;
            commonDbContext.Products.Update(product);
        }

        var legacyProduct = await dbContext.Products
            .FirstOrDefaultAsync(x => x.Id == productId && !x.IsDeleted, cancellationToken);
        if (legacyProduct is not null)
        {
            legacyProduct.IsDeleted = true;
            legacyProduct.DeletedAt = DateTimeOffset.UtcNow;
            dbContext.Products.Update(legacyProduct);
        }
    }

    public async Task<List<Product>> GetProductsAsync(Guid? categoryId, CancellationToken cancellationToken)
    {
        var query = commonDbContext.Products
            .Include(x => x.ChemicalProperty)
            .Include(x => x.ProductImages)
            .Include(x => x.ProductDocuments)
            .Include(x => x.Variants)
            .Include(x => x.RentalPricingPlans)
            .Where(x => !x.IsDeleted)
            .AsQueryable();

        if (categoryId.HasValue)
        {
            query = query.Where(x => x.CategoryId == categoryId.Value);
        }

        var products = await query.OrderBy(x => x.ProductName).ToListAsync(cancellationToken);
        if (products.Count > 0)
        {
            return products;
        }

        var legacyQuery = dbContext.Products
            .Include(x => x.ChemicalProperty)
            .Include(x => x.ProductImages)
            .Include(x => x.ProductDocuments)
            .Include(x => x.Variants)
            .Include(x => x.RentalPricingPlans)
            .Where(x => !x.IsDeleted)
            .AsQueryable();
        if (categoryId.HasValue)
        {
            legacyQuery = legacyQuery.Where(x => x.CategoryId == categoryId.Value);
        }

        return await legacyQuery.OrderBy(x => x.ProductName).ToListAsync(cancellationToken);
    }

    public async Task<ProductListResult> SearchProductSummariesAsync(ProductListQuerySpec spec, CancellationToken cancellationToken)
    {
        var page = Math.Max(1, spec.Page);
        var pageSize = Math.Clamp(spec.PageSize, 1, 100);
        var hasCommon = await commonDbContext.Products.AsNoTracking().AnyAsync(x => !x.IsDeleted, cancellationToken);
        var catalog = hasCommon ? (ApplicationDbContext)commonDbContext : dbContext;
        return await SearchProductSummariesInStoreAsync(catalog, spec, page, pageSize, cancellationToken);
    }

    private static async Task<ProductListResult> SearchProductSummariesInStoreAsync(
        ApplicationDbContext catalog,
        ProductListQuerySpec spec,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var query = catalog.Products.AsNoTracking().Where(x => !x.IsDeleted);

        if (spec.CategoryId.HasValue)
        {
            query = query.Where(x => x.CategoryId == spec.CategoryId.Value);
        }

        if (!string.IsNullOrWhiteSpace(spec.Search))
        {
            var term = spec.Search.Trim().ToLower();
            query = query.Where(x =>
                x.ProductName.ToLower().Contains(term)
                || (x.BrandName != null && x.BrandName.ToLower().Contains(term))
                || (x.ModelName != null && x.ModelName.ToLower().Contains(term)));
        }

        if (spec.IsActive.HasValue)
        {
            query = query.Where(x => x.IsActive == spec.IsActive.Value);
        }

        if (spec.IsChemical == true)
        {
            query = query.Where(x => x.Category.IsChemical || x.ChemicalProperty != null);
        }
        else if (spec.IsChemical == false)
        {
            query = query.Where(x => !x.Category.IsChemical && x.ChemicalProperty == null);
        }

        if (spec.ProductIds is { Count: > 0 })
        {
            var ids = spec.ProductIds.ToList();
            query = query.Where(x => ids.Contains(x.Id));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        if (totalCount == 0)
        {
            return new ProductListResult { Items = [], TotalCount = 0 };
        }

        var items = await query
            .OrderBy(x => x.ProductName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new ProductListRow
            {
                Id = x.Id,
                CategoryId = x.CategoryId,
                ProductName = x.ProductName,
                BrandName = x.BrandName,
                ModelName = x.ModelName,
                DailyRent = x.DailyRent,
                WeeklyRent = x.WeeklyRent,
                MonthlyRent = x.MonthlyRent,
                SecurityDeposit = x.SecurityDeposit,
                BuyPrice = x.BuyPrice,
                VendorDailyRent = x.VendorDailyRent,
                VendorWeeklyRent = x.VendorWeeklyRent,
                VendorMonthlyRent = x.VendorMonthlyRent,
                VendorSecurityDeposit = x.VendorSecurityDeposit,
                VendorBuyPrice = x.VendorBuyPrice,
                GstPercent = x.GstPercent,
                IsRentEnabled = x.IsRentEnabled,
                IsBuyEnabled = x.IsBuyEnabled,
                IsActive = x.IsActive,
                CasNumber = x.ChemicalProperty != null ? x.ChemicalProperty.CasNumber : null,
                ChemicalFormula = x.ChemicalProperty != null ? x.ChemicalProperty.ChemicalFormula : null,
                PurityPercentage = x.ChemicalProperty != null ? x.ChemicalProperty.PurityPercentage : null,
                MolecularWeight = x.ChemicalProperty != null ? x.ChemicalProperty.MolecularWeight : null,
                BaseUnit = x.ChemicalProperty != null ? x.ChemicalProperty.BaseUnit : null,
                PrimaryImageId = x.ProductImages
                    .Where(i => !i.IsDeleted)
                    .OrderByDescending(i => i.IsPrimary)
                    .ThenBy(i => i.DisplayOrder)
                    .Select(i => (Guid?)i.Id)
                    .FirstOrDefault(),
                PrimaryImageUrl = x.ProductImages
                    .Where(i => !i.IsDeleted)
                    .OrderByDescending(i => i.IsPrimary)
                    .ThenBy(i => i.DisplayOrder)
                    .Select(i => i.ImageUrl)
                    .FirstOrDefault(),
                PrimaryThumbnailUrl = x.ProductImages
                    .Where(i => !i.IsDeleted)
                    .OrderByDescending(i => i.IsPrimary)
                    .ThenBy(i => i.DisplayOrder)
                    .Select(i => i.ThumbnailUrl)
                    .FirstOrDefault(),
                PrimaryImageDisplayOrder = x.ProductImages
                    .Where(i => !i.IsDeleted)
                    .OrderByDescending(i => i.IsPrimary)
                    .ThenBy(i => i.DisplayOrder)
                    .Select(i => i.DisplayOrder)
                    .FirstOrDefault(),
                PrimaryImageIsPrimary = x.ProductImages
                    .Where(i => !i.IsDeleted)
                    .OrderByDescending(i => i.IsPrimary)
                    .ThenBy(i => i.DisplayOrder)
                    .Select(i => i.IsPrimary)
                    .FirstOrDefault(),
                Variants = x.Variants.Select(v => new ProductListVariantRow
                {
                    Id = v.Id,
                    ProductId = v.ProductId,
                    Sku = v.Sku,
                    SizeValue = v.SizeValue,
                    SizeUnit = v.SizeUnit,
                    VendorPrice = v.VendorPrice,
                    BuyPrice = v.BuyPrice,
                    IsActive = v.IsActive
                }).ToList()
            })
            .ToListAsync(cancellationToken);

        return new ProductListResult { Items = items, TotalCount = totalCount };
    }

    public async Task AddProductImageAsync(ProductImage image, CancellationToken cancellationToken)
    {
        await commonDbContext.ProductImages.AddAsync(image, cancellationToken);
    }

    public Task<ProductImage?> GetProductImageByIdAsync(Guid productId, Guid imageId, CancellationToken cancellationToken)
    {
        return commonDbContext.ProductImages
            .FirstOrDefaultAsync(x => x.Id == imageId && x.ProductId == productId && !x.IsDeleted, cancellationToken);
    }

    public Task UpdateProductImageAsync(ProductImage image, CancellationToken cancellationToken)
    {
        commonDbContext.ProductImages.Update(image);
        return Task.CompletedTask;
    }

    public Task<List<ProductImage>> GetProductImagesAsync(Guid productId, CancellationToken cancellationToken)
    {
        return commonDbContext.ProductImages
            .Where(x => x.ProductId == productId && !x.IsDeleted)
            .OrderByDescending(x => x.IsPrimary)
            .ThenBy(x => x.DisplayOrder)
            .ToListAsync(cancellationToken);
    }

    public Task<List<ProductImage>> GetProductImagesMissingThumbnailsAsync(int limit, CancellationToken cancellationToken)
    {
        var take = Math.Clamp(limit, 1, 500);
        return commonDbContext.ProductImages
            .Where(x => !x.IsDeleted && (x.ThumbnailUrl == null || x.ThumbnailUrl == ""))
            .OrderBy(x => x.CreatedOnUtc)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public Task<List<ProductImage>> GetProductImagesForFittedThumbnailRebuildAsync(
        int limit,
        DateTime modifiedBeforeUtc,
        CancellationToken cancellationToken)
    {
        var take = Math.Clamp(limit, 1, 500);
        return commonDbContext.ProductImages
            .Where(x => !x.IsDeleted && (x.ModifiedOnUtc == null || x.ModifiedOnUtc < modifiedBeforeUtc))
            .OrderBy(x => x.CreatedOnUtc)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task AddProductDocumentAsync(ProductDocument document, CancellationToken cancellationToken)
    {
        await commonDbContext.ProductDocuments.AddAsync(document, cancellationToken);
    }

    public Task<ProductDocument?> GetProductDocumentByIdAsync(Guid productId, Guid documentId, CancellationToken cancellationToken)
    {
        return commonDbContext.ProductDocuments
            .FirstOrDefaultAsync(x => x.Id == documentId && x.ProductId == productId && !x.IsDeleted, cancellationToken);
    }

    public Task UpdateProductDocumentAsync(ProductDocument document, CancellationToken cancellationToken)
    {
        commonDbContext.ProductDocuments.Update(document);
        return Task.CompletedTask;
    }

    public Task<List<ProductDocument>> GetProductDocumentsAsync(Guid productId, CancellationToken cancellationToken)
    {
        return commonDbContext.ProductDocuments
            .Where(x => x.ProductId == productId && !x.IsDeleted)
            .OrderByDescending(x => x.CreatedOnUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<RentalDurationMaster>> GetRentalDurationMastersAsync(bool activeOnly, CancellationToken cancellationToken)
    {
        var query = commonDbContext.RentalDurationMasters.Where(x => !x.IsDeleted);
        if (activeOnly)
            query = query.Where(x => x.IsActive);

        var rows = await query
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.DurationDays)
            .ToListAsync(cancellationToken);

        if (rows.Count > 0)
            return rows;

        var legacy = dbContext.RentalDurationMasters.Where(x => !x.IsDeleted);
        if (activeOnly)
            legacy = legacy.Where(x => x.IsActive);

        return await legacy
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.DurationDays)
            .ToListAsync(cancellationToken);
    }

    public async Task<RentalDurationMaster?> GetRentalDurationMasterByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await commonDbContext.RentalDurationMasters
            .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted, cancellationToken);
        if (row is not null)
            return row;

        return await dbContext.RentalDurationMasters
            .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted, cancellationToken);
    }

    public async Task AddRentalDurationMasterAsync(RentalDurationMaster entity, CancellationToken cancellationToken)
    {
        await commonDbContext.RentalDurationMasters.AddAsync(entity, cancellationToken);

        var legacy = await FindLegacyRentalDurationMasterAsync(entity.Id, entity.DurationDays, cancellationToken);
        if (legacy is null)
        {
            await dbContext.RentalDurationMasters.AddAsync(CloneRentalDurationMaster(entity), cancellationToken);
            return;
        }

        CopyRentalDurationMasterValues(entity, legacy);
    }

    public async Task UpdateRentalDurationMasterAsync(RentalDurationMaster entity, CancellationToken cancellationToken)
    {
        var entry = commonDbContext.Entry(entity);
        // Prefer original duration_days so day-value edits still find the vendor twin row
        // when common/vendor were seeded with different UUIDs.
        var lookupDays = entry.State != EntityState.Detached
            ? entry.Property(x => x.DurationDays).OriginalValue
            : entity.DurationDays;

        if (entry.State == EntityState.Detached)
            commonDbContext.RentalDurationMasters.Update(entity);

        var legacy = await FindLegacyRentalDurationMasterAsync(entity.Id, lookupDays, cancellationToken);
        if (legacy is null && lookupDays != entity.DurationDays)
        {
            legacy = await FindLegacyRentalDurationMasterAsync(entity.Id, entity.DurationDays, cancellationToken);
        }

        if (legacy is null)
        {
            await dbContext.RentalDurationMasters.AddAsync(CloneRentalDurationMaster(entity), cancellationToken);
            return;
        }

        CopyRentalDurationMasterValues(entity, legacy);
    }

    public async Task DeleteRentalDurationMasterAsync(Guid id, CancellationToken cancellationToken)
    {
        var entity = await commonDbContext.RentalDurationMasters
            .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted, cancellationToken);
        if (entity is not null)
        {
            entity.IsDeleted = true;
            entity.DeletedAt = DateTimeOffset.UtcNow;
            entity.IsActive = false;
        }

        var legacy = await FindLegacyRentalDurationMasterAsync(
            id,
            entity?.DurationDays,
            cancellationToken);
        if (legacy is not null && !legacy.IsDeleted)
        {
            legacy.IsDeleted = true;
            legacy.DeletedAt = DateTimeOffset.UtcNow;
            legacy.IsActive = false;
        }
    }

    /// <summary>
    /// Vendor DB was seeded with different UUIDs than common for the same duration_days.
    /// Prefer Id match; fall back to non-deleted duration_days so dual-write updates (not inserts).
    /// </summary>
    private async Task<RentalDurationMaster?> FindLegacyRentalDurationMasterAsync(
        Guid id,
        int? durationDays,
        CancellationToken cancellationToken)
    {
        var byId = await dbContext.RentalDurationMasters
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (byId is not null)
            return byId;

        if (durationDays is null or <= 0)
            return null;

        return await dbContext.RentalDurationMasters
            .FirstOrDefaultAsync(x => !x.IsDeleted && x.DurationDays == durationDays, cancellationToken);
    }

    private static RentalDurationMaster CloneRentalDurationMaster(RentalDurationMaster source) =>
        new()
        {
            Id = source.Id,
            DurationLabel = source.DurationLabel,
            DurationDays = source.DurationDays,
            BillingCycles = source.BillingCycles,
            SortOrder = source.SortOrder,
            IsActive = source.IsActive,
            CreatedOnUtc = source.CreatedOnUtc,
            ModifiedOnUtc = source.ModifiedOnUtc,
            IsDeleted = source.IsDeleted,
            DeletedAt = source.DeletedAt,
            DeletedBy = source.DeletedBy,
        };

    private static void CopyRentalDurationMasterValues(RentalDurationMaster source, RentalDurationMaster destination)
    {
        destination.DurationLabel = source.DurationLabel;
        destination.DurationDays = source.DurationDays;
        destination.BillingCycles = source.BillingCycles;
        destination.SortOrder = source.SortOrder;
        destination.IsActive = source.IsActive;
        destination.CreatedOnUtc = source.CreatedOnUtc;
        destination.ModifiedOnUtc = source.ModifiedOnUtc;
        destination.IsDeleted = source.IsDeleted;
        destination.DeletedAt = source.DeletedAt;
        destination.DeletedBy = source.DeletedBy;
    }

    public async Task<List<RentalDurationIcon>> GetRentalDurationIconsAsync(bool activeOnly, CancellationToken cancellationToken)
    {
        var query = commonDbContext.RentalDurationIcons.Where(x => !x.IsDeleted);
        if (activeOnly)
            query = query.Where(x => x.IsActive);

        var rows = await query
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.Name)
            .ToListAsync(cancellationToken);

        if (rows.Count > 0)
            return rows;

        var legacy = dbContext.RentalDurationIcons.Where(x => !x.IsDeleted);
        if (activeOnly)
            legacy = legacy.Where(x => x.IsActive);

        return await legacy
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<RentalDurationIcon?> GetRentalDurationIconByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await commonDbContext.RentalDurationIcons
            .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted, cancellationToken);
        if (row is not null)
            return row;

        return await dbContext.RentalDurationIcons
            .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted, cancellationToken);
    }

    public async Task AddRentalDurationIconAsync(RentalDurationIcon entity, CancellationToken cancellationToken)
    {
        await commonDbContext.RentalDurationIcons.AddAsync(entity, cancellationToken);

        var legacy = await dbContext.RentalDurationIcons
            .FirstOrDefaultAsync(x => x.Id == entity.Id, cancellationToken);
        if (legacy is null)
        {
            await dbContext.RentalDurationIcons.AddAsync(CloneRentalDurationIcon(entity), cancellationToken);
            return;
        }

        CopyRentalDurationIconValues(entity, legacy);
    }

    public async Task UpdateRentalDurationIconAsync(RentalDurationIcon entity, CancellationToken cancellationToken)
    {
        if (commonDbContext.Entry(entity).State == EntityState.Detached)
            commonDbContext.RentalDurationIcons.Update(entity);

        var legacy = await dbContext.RentalDurationIcons
            .FirstOrDefaultAsync(x => x.Id == entity.Id, cancellationToken);
        if (legacy is null)
        {
            await dbContext.RentalDurationIcons.AddAsync(CloneRentalDurationIcon(entity), cancellationToken);
            return;
        }

        CopyRentalDurationIconValues(entity, legacy);
    }

    public async Task DeleteRentalDurationIconAsync(Guid id, CancellationToken cancellationToken)
    {
        var entity = await commonDbContext.RentalDurationIcons
            .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted, cancellationToken);
        if (entity is not null)
        {
            entity.IsDeleted = true;
            entity.DeletedAt = DateTimeOffset.UtcNow;
            entity.IsActive = false;
        }

        var legacy = await dbContext.RentalDurationIcons
            .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted, cancellationToken);
        if (legacy is not null)
        {
            legacy.IsDeleted = true;
            legacy.DeletedAt = DateTimeOffset.UtcNow;
            legacy.IsActive = false;
        }
    }

    public async Task ClearRentalDurationIconAssignmentsAsync(Guid iconId, CancellationToken cancellationToken)
    {
        await ClearIconAssignmentsAsync(commonDbContext, iconId, cancellationToken);
        await ClearIconAssignmentsAsync(dbContext, iconId, cancellationToken);
    }

    private static async Task ClearIconAssignmentsAsync(
        ApplicationDbContext db,
        Guid iconId,
        CancellationToken cancellationToken)
    {
        var plans = await db.Set<ProductRentalPricingPlan>()
            .Where(p => p.RentalDurationIconId == iconId)
            .ToListAsync(cancellationToken);

        foreach (var plan in plans)
        {
            plan.RentalDurationIconId = null;
            plan.IconUrl = null;
            plan.IconThumbnailUrl = null;
            plan.ValueTier = null;
            plan.IconName = null;
        }
    }

    private static RentalDurationIcon CloneRentalDurationIcon(RentalDurationIcon source) =>
        new()
        {
            Id = source.Id,
            Name = source.Name,
            ValueTier = source.ValueTier,
            ImageUrl = source.ImageUrl,
            ThumbnailUrl = source.ThumbnailUrl,
            SortOrder = source.SortOrder,
            IsActive = source.IsActive,
            CreatedOnUtc = source.CreatedOnUtc,
            ModifiedOnUtc = source.ModifiedOnUtc,
            IsDeleted = source.IsDeleted,
            DeletedAt = source.DeletedAt,
            DeletedBy = source.DeletedBy,
        };

    private static void CopyRentalDurationIconValues(RentalDurationIcon source, RentalDurationIcon destination)
    {
        destination.Name = source.Name;
        destination.ValueTier = source.ValueTier;
        destination.ImageUrl = source.ImageUrl;
        destination.ThumbnailUrl = source.ThumbnailUrl;
        destination.SortOrder = source.SortOrder;
        destination.IsActive = source.IsActive;
        destination.CreatedOnUtc = source.CreatedOnUtc;
        destination.ModifiedOnUtc = source.ModifiedOnUtc;
        destination.IsDeleted = source.IsDeleted;
        destination.DeletedAt = source.DeletedAt;
        destination.DeletedBy = source.DeletedBy;
    }

    public Task<VendorProductListing?> GetVendorProductListingByIdAsync(Guid vendorId, Guid listingId, CancellationToken cancellationToken)
    {
        return dbContext.VendorProductListings
            .FirstOrDefaultAsync(x => x.Id == listingId && x.VendorId == vendorId && !x.IsDeleted, cancellationToken);
    }

    public Task<VendorListingPriceOverride?> GetVendorListingPriceOverrideAsync(Guid listingId, CancellationToken cancellationToken)
    {
        return dbContext.VendorListingPriceOverrides
            .AsNoTracking()
            .Include(x => x.Variants)
            .FirstOrDefaultAsync(x => x.VendorProductListingId == listingId, cancellationToken);
    }

    public async Task<HashSet<Guid>> GetListingIdsWithCustomVendorPricingAsync(
        IReadOnlyCollection<Guid> listingIds,
        CancellationToken cancellationToken)
    {
        if (listingIds.Count == 0)
            return [];

        var ids = await dbContext.VendorListingPriceOverrides
            .AsNoTracking()
            .Where(x => listingIds.Contains(x.VendorProductListingId) && x.IsCustomPricing)
            .Select(x => x.VendorProductListingId)
            .ToListAsync(cancellationToken);
        return ids.ToHashSet();
    }

    public async Task UpsertVendorListingPriceOverrideAsync(VendorListingPriceOverride row, CancellationToken cancellationToken)
    {
        var existing = await dbContext.VendorListingPriceOverrides
            .Include(x => x.Variants)
            .FirstOrDefaultAsync(x => x.VendorProductListingId == row.VendorProductListingId, cancellationToken);

        if (existing is null)
        {
            foreach (var variant in row.Variants)
                variant.VendorListingPriceOverrideId = row.Id;
            await dbContext.VendorListingPriceOverrides.AddAsync(row, cancellationToken);
            return;
        }

        existing.IsCustomPricing = row.IsCustomPricing;
        existing.DailyRent = row.DailyRent;
        existing.SecurityDeposit = row.SecurityDeposit;
        existing.BuyPrice = row.BuyPrice;
        existing.VendorDailyRent = row.VendorDailyRent;
        existing.VendorBuyPrice = row.VendorBuyPrice;
        existing.ModifiedOnUtc = DateTime.UtcNow;

        var previous = existing.Variants.ToList();
        existing.Variants.Clear();
        dbContext.VendorListingVariantPriceOverrides.RemoveRange(previous);
        foreach (var variant in row.Variants)
        {
            variant.VendorListingPriceOverrideId = existing.Id;
            existing.Variants.Add(variant);
        }
    }

    public Task<VendorProductListing?> GetVendorProductListingByVendorProductAsync(Guid vendorId, Guid productId, CancellationToken cancellationToken)
    {
        return dbContext.VendorProductListings
            .FirstOrDefaultAsync(x => x.VendorId == vendorId && x.ProductId == productId, cancellationToken);
    }

    public async Task AddVendorProductListingAsync(VendorProductListing listing, CancellationToken cancellationToken)
    {
        await dbContext.VendorProductListings.AddAsync(listing, cancellationToken);
    }

    public Task UpdateVendorProductListingAsync(VendorProductListing listing, CancellationToken cancellationToken)
    {
        var entry = dbContext.Entry(listing);
        if (entry.State == EntityState.Detached)
        {
            dbContext.VendorProductListings.Update(listing);
        }
        // Already tracked: property mutations are enough — Update() would mark the whole graph Modified.
        return Task.CompletedTask;
    }

    public async Task DeleteVendorProductListingAsync(Guid vendorId, Guid listingId, CancellationToken cancellationToken)
    {
        var listing = await dbContext.VendorProductListings
            .FirstOrDefaultAsync(x => x.Id == listingId && x.VendorId == vendorId && !x.IsDeleted, cancellationToken);

        if (listing is not null)
        {
            listing.IsDeleted = true;
            listing.DeletedAt = DateTimeOffset.UtcNow;
            listing.DeletedBy = vendorId;
            dbContext.VendorProductListings.Update(listing);
        }
    }

    public Task<List<VendorProductListing>> GetVendorProductListingsAsync(Guid vendorId, CancellationToken cancellationToken)
    {
        return dbContext.VendorProductListings
            .Where(x => x.VendorId == vendorId && !x.IsDeleted)
            .OrderByDescending(x => x.CreatedOnUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<HashSet<Guid>> GetChemicalProductIdsAsync(List<Guid> productIds, CancellationToken cancellationToken)
    {
        if (productIds.Count == 0) return [];

        // Prefer common portal catalog (source of truth), then vendor DB, then chemical categories.
        var fromCommonCp = await commonDbContext.ChemicalProperties
            .Where(cp => productIds.Contains(cp.ProductId))
            .Select(cp => cp.ProductId)
            .ToListAsync(cancellationToken);

        var fromVendorCp = await dbContext.ChemicalProperties
            .Where(cp => productIds.Contains(cp.ProductId))
            .Select(cp => cp.ProductId)
            .ToListAsync(cancellationToken);

        var fromChemicalCategories = await commonDbContext.Products
            .Where(p => productIds.Contains(p.Id) && !p.IsDeleted)
            .Join(
                commonDbContext.ProductCategories.Where(c => c.IsChemical && !c.IsDeleted),
                p => p.CategoryId,
                c => c.Id,
                (p, _) => p.Id)
            .ToListAsync(cancellationToken);

        if (fromChemicalCategories.Count == 0)
        {
            fromChemicalCategories = await dbContext.Products
                .Where(p => productIds.Contains(p.Id) && !p.IsDeleted)
                .Join(
                    dbContext.ProductCategories.Where(c => c.IsChemical && !c.IsDeleted),
                    p => p.CategoryId,
                    c => c.Id,
                    (p, _) => p.Id)
                .ToListAsync(cancellationToken);
        }

        return [.. fromCommonCp.Concat(fromVendorCp).Concat(fromChemicalCategories)];
    }

    public async Task AddVendorProductImageAsync(VendorProductImage image, CancellationToken cancellationToken)
    {
        await dbContext.VendorProductImages.AddAsync(image, cancellationToken);
    }

    public Task<VendorProductImage?> GetVendorProductImageByIdAsync(Guid vendorId, Guid listingId, Guid imageId, CancellationToken cancellationToken)
    {
        return dbContext.VendorProductImages
            .Where(x => x.Id == imageId && x.VendorProductListingId == listingId && !x.IsDeleted)
            .Join(
                dbContext.VendorProductListings.Where(l => l.VendorId == vendorId && !l.IsDeleted),
                img => img.VendorProductListingId,
                listing => listing.Id,
                (img, _) => img)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task UpdateVendorProductImageAsync(VendorProductImage image, CancellationToken cancellationToken)
    {
        dbContext.VendorProductImages.Update(image);
        return Task.CompletedTask;
    }

    public Task<List<VendorProductImage>> GetVendorProductImagesByListingIdsAsync(
        IReadOnlyList<Guid> listingIds,
        CancellationToken cancellationToken)
    {
        if (listingIds.Count == 0)
            return Task.FromResult(new List<VendorProductImage>());

        return dbContext.VendorProductImages
            .Where(x => listingIds.Contains(x.VendorProductListingId) && !x.IsDeleted)
            .OrderByDescending(x => x.IsPrimary)
            .ThenBy(x => x.DisplayOrder)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<ProductImage>> GetProductImagesByProductIdsAsync(
        IReadOnlyList<Guid> productIds,
        CancellationToken cancellationToken)
    {
        if (productIds.Count == 0)
            return [];

        var fromCommon = await commonDbContext.ProductImages
            .Where(x => productIds.Contains(x.ProductId) && !x.IsDeleted)
            .OrderByDescending(x => x.IsPrimary)
            .ThenBy(x => x.DisplayOrder)
            .ToListAsync(cancellationToken);
        if (fromCommon.Count > 0)
            return fromCommon;

        return await dbContext.ProductImages
            .Where(x => productIds.Contains(x.ProductId) && !x.IsDeleted)
            .OrderByDescending(x => x.IsPrimary)
            .ThenBy(x => x.DisplayOrder)
            .ToListAsync(cancellationToken);
    }

    public Task<List<VendorProductImage>> GetVendorProductImagesAsync(Guid listingId, CancellationToken cancellationToken)
    {
        return dbContext.VendorProductImages
            .Where(x => x.VendorProductListingId == listingId && !x.IsDeleted)
            .OrderBy(x => x.DisplayOrder)
            .ToListAsync(cancellationToken);
    }

    public Task<List<VendorProductImage>> GetVendorProductImagesMissingThumbnailsAsync(int limit, CancellationToken cancellationToken)
    {
        var take = Math.Clamp(limit, 1, 500);
        return dbContext.VendorProductImages
            .Where(x => !x.IsDeleted && (x.ThumbnailUrl == null || x.ThumbnailUrl == ""))
            .OrderBy(x => x.CreatedOnUtc)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public Task<List<VendorProductImage>> GetVendorProductImagesForFittedThumbnailRebuildAsync(
        int limit,
        DateTime modifiedBeforeUtc,
        CancellationToken cancellationToken)
    {
        var take = Math.Clamp(limit, 1, 500);
        return dbContext.VendorProductImages
            .Where(x => !x.IsDeleted && (x.ModifiedOnUtc == null || x.ModifiedOnUtc < modifiedBeforeUtc))
            .OrderBy(x => x.CreatedOnUtc)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task AddVendorProductDocumentAsync(VendorProductDocument document, CancellationToken cancellationToken)
    {
        await dbContext.VendorProductDocuments.AddAsync(document, cancellationToken);
    }

    public Task<VendorProductDocument?> GetVendorProductDocumentByIdAsync(Guid vendorId, Guid listingId, Guid documentId, CancellationToken cancellationToken)
    {
        return dbContext.VendorProductDocuments
            .Where(x => x.Id == documentId && x.VendorProductListingId == listingId && !x.IsDeleted)
            .Join(
                dbContext.VendorProductListings.Where(l => l.VendorId == vendorId && !l.IsDeleted),
                doc => doc.VendorProductListingId,
                listing => listing.Id,
                (doc, _) => doc)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task UpdateVendorProductDocumentAsync(VendorProductDocument document, CancellationToken cancellationToken)
    {
        dbContext.VendorProductDocuments.Update(document);
        return Task.CompletedTask;
    }

    public Task<List<VendorProductDocument>> GetVendorProductDocumentsAsync(Guid listingId, CancellationToken cancellationToken)
    {
        return dbContext.VendorProductDocuments
            .Where(x => x.VendorProductListingId == listingId && !x.IsDeleted)
            .OrderByDescending(x => x.CreatedOnUtc)
            .ToListAsync(cancellationToken);
    }

    public Task<VendorInventory?> GetVendorInventoryByListingIdAsync(Guid listingId, CancellationToken cancellationToken)
    {
        return dbContext.VendorInventory
            .FirstOrDefaultAsync(x => x.VendorProductListingId == listingId && !x.IsDeleted, cancellationToken);
    }

    public async Task<List<VendorInventory>> GetVendorInventoriesByListingIdsAsync(
        IReadOnlyList<Guid> listingIds,
        CancellationToken cancellationToken)
    {
        if (listingIds.Count == 0) return [];
        return await dbContext.VendorInventory
            .AsNoTracking()
            .Where(x => listingIds.Contains(x.VendorProductListingId) && !x.IsDeleted)
            .ToListAsync(cancellationToken);
    }

    public async Task UpsertVendorInventoryAsync(VendorInventory inventory, CancellationToken cancellationToken)
    {
        var entry = dbContext.Entry(inventory);
        if (entry.State != EntityState.Detached)
        {
            // Already tracked (loaded earlier): caller mutated quantities — do not call Update().
            return;
        }

        // Pre-assigned Ids are common (Guid.CreateVersion7). Never Update() a row that is not in the DB yet.
        var exists = inventory.Id != Guid.Empty && await dbContext.VendorInventory
            .AsNoTracking()
            .AnyAsync(x => x.Id == inventory.Id, cancellationToken);

        if (!exists && inventory.Id != Guid.Empty)
        {
            exists = await dbContext.VendorInventory
                .AsNoTracking()
                .AnyAsync(x => x.VendorProductListingId == inventory.VendorProductListingId && !x.IsDeleted, cancellationToken);
        }

        if (exists)
        {
            var tracked = await dbContext.VendorInventory
                .FirstOrDefaultAsync(x =>
                    x.Id == inventory.Id ||
                    (x.VendorProductListingId == inventory.VendorProductListingId && !x.IsDeleted),
                    cancellationToken);
            if (tracked is not null)
            {
                tracked.TotalQuantity = inventory.TotalQuantity;
                tracked.AvailableQuantity = inventory.AvailableQuantity;
                tracked.ReservedQuantity = inventory.ReservedQuantity;
                tracked.RentedQuantity = inventory.RentedQuantity;
                tracked.BlockedQuantity = inventory.BlockedQuantity;
                return;
            }
        }

        if (inventory.Id == Guid.Empty)
        {
            inventory.Id = Guid.CreateVersion7();
        }

        await dbContext.VendorInventory.AddAsync(inventory, cancellationToken);
    }

    public Task<List<VendorVariantInventory>> GetVariantInventoryByListingIdAsync(Guid listingId, CancellationToken cancellationToken)
    {
        return dbContext.VendorVariantInventories
            .Include(x => x.ProductVariant)
            .Where(x => x.VendorProductListingId == listingId)
            .OrderBy(x => x.ProductVariant.SizeValue)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<VendorVariantInventory>> GetVariantInventoriesByListingIdsAsync(
        IReadOnlyList<Guid> listingIds,
        CancellationToken cancellationToken)
    {
        if (listingIds.Count == 0) return [];
        return await dbContext.VendorVariantInventories
            .AsNoTracking()
            .Include(x => x.ProductVariant)
            .Where(x => listingIds.Contains(x.VendorProductListingId))
            .OrderBy(x => x.ProductVariant.SizeValue)
            .ToListAsync(cancellationToken);
    }

    public async Task UpsertVariantInventoryAsync(VendorVariantInventory item, CancellationToken cancellationToken)
    {
        var entry = dbContext.Entry(item);
        if (entry.State != EntityState.Detached)
        {
            // Included ProductVariant must stay Unchanged — never cascade an UPDATE to catalog rows.
            var variantEntry = entry.Reference(x => x.ProductVariant).TargetEntry;
            if (variantEntry is { State: EntityState.Modified or EntityState.Added })
            {
                variantEntry.State = EntityState.Unchanged;
            }

            return;
        }

        // Detached graphs: strip navigations so Update/Add cannot mark ProductVariant Modified.
        item.ProductVariant = null!;
        item.VendorProductListing = null!;

        // New instances often already have an Id (CreateVersion7). Calling Update() would
        // emit UPDATE … WHERE id = @id and hit DbUpdateConcurrencyException (0 rows).
        var existing = await dbContext.VendorVariantInventories
            .FirstOrDefaultAsync(
                x => x.VendorProductListingId == item.VendorProductListingId
                     && x.ProductVariantId == item.ProductVariantId,
                cancellationToken);

        if (existing is not null)
        {
            existing.TotalQuantity = item.TotalQuantity;
            existing.AvailableQuantity = item.AvailableQuantity;
            existing.ReservedQuantity = item.ReservedQuantity;
            return;
        }

        if (item.Id == Guid.Empty)
        {
            item.Id = Guid.CreateVersion7();
        }

        await dbContext.VendorVariantInventories.AddAsync(item, cancellationToken);
    }

    public void DiscardTrackedProductVariantChanges()
    {
        foreach (var entry in dbContext.ChangeTracker.Entries<ProductVariant>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted)
            {
                entry.State = EntityState.Unchanged;
            }
        }
    }


    public async Task AddVendorProductAssetAsync(VendorProductAsset asset, CancellationToken cancellationToken)
    {
        await dbContext.VendorProductAssets.AddAsync(asset, cancellationToken);
    }

    public Task<VendorProductAsset?> GetVendorProductAssetByIdAsync(Guid assetId, CancellationToken cancellationToken)
    {
        return dbContext.VendorProductAssets
            .FirstOrDefaultAsync(x => x.Id == assetId && !x.IsDeleted, cancellationToken);
    }

    public Task<VendorProductAsset?> GetVendorProductAssetByTagAsync(Guid listingId, string assetTag, CancellationToken cancellationToken)
    {
        var normalized = assetTag.Trim().ToLowerInvariant();
        return dbContext.VendorProductAssets
            .FirstOrDefaultAsync(x => x.VendorProductListingId == listingId && x.AssetTag.ToLower() == normalized && !x.IsDeleted, cancellationToken);
    }

    public Task<VendorProductAsset?> GetVendorProductAssetByTagGlobalAsync(Guid vendorId, string assetTag, CancellationToken cancellationToken)
    {
        var normalized = assetTag.Trim().ToLowerInvariant();
        return dbContext.VendorProductAssets
            .Include(x => x.VendorProductListing)
            .FirstOrDefaultAsync(x => x.CreatedBy == vendorId && x.AssetTag.ToLower() == normalized && !x.IsDeleted, cancellationToken);
    }

    public Task<List<VendorProductAsset>> GetVendorProductAssetsAsync(Guid listingId, CancellationToken cancellationToken)
    {
        return dbContext.VendorProductAssets
            .Include(x => x.ProductVariant)
            .Where(x => x.VendorProductListingId == listingId && !x.IsDeleted)
            .OrderBy(x => x.AssetTag)
            .ToListAsync(cancellationToken);
    }

    public Task UpdateVendorProductAssetAsync(VendorProductAsset asset, CancellationToken cancellationToken)
    {
        dbContext.VendorProductAssets.Update(asset);
        return Task.CompletedTask;
    }

    public async Task AddVendorInventoryMovementAsync(VendorInventoryMovement movement, CancellationToken cancellationToken)
    {
        await dbContext.VendorInventoryMovements.AddAsync(movement, cancellationToken);
    }

    public Task<List<VendorInventoryMovement>> GetVendorInventoryMovementsAsync(Guid inventoryId, CancellationToken cancellationToken)
    {
        return dbContext.VendorInventoryMovements
            .Where(x => x.VendorInventoryId == inventoryId && !x.IsDeleted)
            .OrderByDescending(x => x.EventAt)
            .ToListAsync(cancellationToken);
    }

    public Task<VendorNotificationPreference?> GetVendorNotificationPreferenceAsync(Guid vendorId, CancellationToken cancellationToken)
    {
        return dbContext.VendorNotificationPreferences
            .FirstOrDefaultAsync(x => x.VendorId == vendorId && !x.IsDeleted, cancellationToken);
    }

    public async Task UpsertVendorNotificationPreferenceAsync(VendorNotificationPreference preference, CancellationToken cancellationToken)
    {
        if (preference.Id == Guid.Empty)
        {
            await dbContext.VendorNotificationPreferences.AddAsync(preference, cancellationToken);
            return;
        }

        dbContext.VendorNotificationPreferences.Update(preference);
    }

    public async Task AddVendorNotificationAsync(VendorNotification notification, CancellationToken cancellationToken)
    {
        // The vendor list sorts by SentAt. A null SentAt sorts first in Postgres (DESC), so older
        // notifications without a sent time would float above newer ones. Always stamp it.
        notification.SentAt ??= DateTimeOffset.UtcNow;
        await dbContext.VendorNotifications.AddAsync(notification, cancellationToken);
    }

    public Task<VendorNotification?> GetVendorNotificationByIdAsync(Guid vendorId, Guid notificationId, CancellationToken cancellationToken)
    {
        return dbContext.VendorNotifications
            .FirstOrDefaultAsync(x => x.Id == notificationId && x.VendorId == vendorId && !x.IsDeleted, cancellationToken);
    }

    public Task UpdateVendorNotificationAsync(VendorNotification notification, CancellationToken cancellationToken)
    {
        dbContext.VendorNotifications.Update(notification);
        return Task.CompletedTask;
    }

    public Task<List<VendorNotification>> GetVendorNotificationsAsync(Guid vendorId, CancellationToken cancellationToken)
    {
        return dbContext.VendorNotifications
            .Where(x => x.VendorId == vendorId && !x.IsDeleted)
            .OrderByDescending(x => x.SentAt)
            .ThenByDescending(x => x.CreatedOnUtc)
            .ToListAsync(cancellationToken);
    }

    public Task<int> GetUnreadNotificationCountAsync(Guid vendorId, CancellationToken cancellationToken)
    {
        return dbContext.VendorNotifications
            .CountAsync(x => x.VendorId == vendorId && !x.IsDeleted && x.ReadAt == null, cancellationToken);
    }

    public async Task<VendorNotificationListResult> SearchVendorNotificationSummariesAsync(
        Guid vendorId,
        bool unreadOnly,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);
        var query = dbContext.VendorNotifications
            .AsNoTracking()
            .Where(x => x.VendorId == vendorId && !x.IsDeleted);
        var unreadCount = await query.CountAsync(x => x.ReadAt == null, cancellationToken);
        if (unreadOnly)
            query = query.Where(x => x.ReadAt == null);

        var totalCount = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(x => x.SentAt)
            .ThenByDescending(x => x.CreatedOnUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new VendorNotificationListResult
        {
            Items = rows.ConvertAll(x => new VendorNotificationDto(
                x.Id.ToString(),
                x.VendorId.ToString(),
                x.NotificationType,
                x.Title,
                x.Message,
                x.Channel,
                x.Status,
                x.SentAt,
                x.ReadAt,
                x.RelatedOrderId?.ToString())),
            TotalCount = totalCount,
            UnreadCount = unreadCount,
            Page = page,
            PageSize = pageSize,
        };
    }

    public async Task<HashSet<string>> GetExistingVendorExpiringNotificationTitlesAsync(
        Guid vendorId,
        IReadOnlyCollection<string> titles,
        CancellationToken cancellationToken)
    {
        if (titles.Count == 0)
            return [];

        var existing = await dbContext.VendorNotifications
            .AsNoTracking()
            .Where(x =>
                x.VendorId == vendorId &&
                !x.IsDeleted &&
                x.NotificationType == "order_expiring_soon" &&
                titles.Contains(x.Title))
            .Select(x => x.Title)
            .ToListAsync(cancellationToken);
        return existing.ToHashSet(StringComparer.Ordinal);
    }

    public async Task<VendorDashboardSummaryDto> GetVendorDashboardCatalogAsync(
        Guid vendorId,
        CancellationToken cancellationToken)
    {
        var profile = await GetVendorProfileAsync(vendorId, cancellationToken);
        var docs = await GetVendorDocumentsAsync(vendorId, cancellationToken);
        var banks = await GetVendorBankAccountsAsync(vendorId, cancellationToken);
        var listings = await GetVendorProductListingsAsync(vendorId, cancellationToken);
        var listingIds = listings.ConvertAll(l => l.Id);
        var inventories = await GetVendorInventoriesByListingIdsAsync(listingIds, cancellationToken);
        var unread = await GetUnreadNotificationCountAsync(vendorId, cancellationToken);
        var recent = await dbContext.VendorNotifications
            .AsNoTracking()
            .Where(x => x.VendorId == vendorId && !x.IsDeleted)
            .OrderByDescending(x => x.SentAt)
            .ThenByDescending(x => x.CreatedOnUtc)
            .Take(5)
            .ToListAsync(cancellationToken);

        var approvedDocs = docs.Count(d => string.Equals(d.VerificationStatus, "approved", StringComparison.OrdinalIgnoreCase));
        var rejectedDocs = docs.Count(d => string.Equals(d.VerificationStatus, "rejected", StringComparison.OrdinalIgnoreCase));
        var approvedBanks = banks.Count(b => string.Equals(b.VerificationStatus, "approved", StringComparison.OrdinalIgnoreCase));
        var rejectedBanks = banks.Count(b => string.Equals(b.VerificationStatus, "rejected", StringComparison.OrdinalIgnoreCase));
        var verified = docs.Count > 0 && approvedDocs == docs.Count && approvedBanks > 0;
        var verificationMessage = verified
            ? "All documents and bank details have been approved."
            : rejectedDocs > 0 || rejectedBanks > 0
                ? "Some verifications were rejected. Please review and resubmit from onboarding."
                : $"Approved documents: {approvedDocs}/{docs.Count}. Approved bank accounts: {approvedBanks}/{banks.Count}.";

        var inventoryByListing = inventories
            .GroupBy(i => i.VendorProductListingId)
            .ToDictionary(g => g.Key, g => g.First());
        var productIds = listings.Select(l => l.ProductId).Distinct().ToList();
        var products = await commonDbContext.Products
            .AsNoTracking()
            .Where(p => productIds.Contains(p.Id) && !p.IsDeleted)
            .ToListAsync(cancellationToken);
        if (products.Count == 0 && productIds.Count > 0)
        {
            products = await dbContext.Products
                .AsNoTracking()
                .Where(p => productIds.Contains(p.Id) && !p.IsDeleted)
                .ToListAsync(cancellationToken);
        }

        var categoryIds = products.Select(p => p.CategoryId).Distinct().ToList();
        var categories = await commonDbContext.ProductCategories
            .AsNoTracking()
            .Where(c => categoryIds.Contains(c.Id) && !c.IsDeleted)
            .ToListAsync(cancellationToken);
        if (categories.Count == 0 && categoryIds.Count > 0)
        {
            categories = await dbContext.ProductCategories
                .AsNoTracking()
                .Where(c => categoryIds.Contains(c.Id) && !c.IsDeleted)
                .ToListAsync(cancellationToken);
        }

        var productMap = products.ToDictionary(p => p.Id);
        var categoryMap = categories.ToDictionary(c => c.Id);
        var topListings = listings
            .Select(l =>
            {
                var stock = inventoryByListing.TryGetValue(l.Id, out var inv)
                    ? inv.TotalQuantity
                    : l.AvailableQuantity;
                productMap.TryGetValue(l.ProductId, out var product);
                var categoryName = product != null && categoryMap.TryGetValue(product.CategoryId, out var cat)
                    ? cat.CategoryName
                    : "N/A";
                return new VendorDashboardListingDto
                {
                    Id = l.Id.ToString(),
                    Title = l.ListingTitle,
                    Category = categoryName,
                    DailyRent = product?.DailyRent ?? l.DailyRent,
                    Stock = stock,
                    Status = l.ListingStatus,
                };
            })
            .OrderByDescending(x => x.Stock)
            .Take(4)
            .ToList();

        return new VendorDashboardSummaryDto
        {
            OwnerName = profile?.OwnerName ?? string.Empty,
            BusinessName = profile?.BusinessName ?? string.Empty,
            IsVerified = verified,
            VerificationMessage = verificationMessage,
            TotalListings = listings.Count,
            ActiveListings = listings.Count(l =>
            {
                var s = l.ListingStatus.Trim().ToLowerInvariant();
                return s is "approved" or "active";
            }),
            InventoryUnits = inventories.Sum(i => i.TotalQuantity),
            UnreadNotifications = unread,
            RecentActivity = recent.ConvertAll(n => new VendorDashboardActivityDto
            {
                Id = n.Id.ToString(),
                Title = n.Title,
                Message = n.Message,
                Timestamp = (n.SentAt ?? n.CreatedOnUtc).ToString("O"),
                NotificationType = n.NotificationType,
                Read = n.ReadAt != null || string.Equals(n.Status, "read", StringComparison.OrdinalIgnoreCase),
            }),
            TopListings = topListings,
        };
    }

    private async Task<List<ProductVariant>> LoadActiveProductVariantsAsync(
        IReadOnlyList<Guid> productIds,
        CancellationToken cancellationToken)
    {
        if (productIds.Count == 0) return [];
        var rows = await commonDbContext.Set<ProductVariant>()
            .AsNoTracking()
            .Where(v => productIds.Contains(v.ProductId) && v.IsActive)
            .ToListAsync(cancellationToken);
        if (rows.Count == 0)
        {
            rows = await dbContext.Set<ProductVariant>()
                .AsNoTracking()
                .Where(v => productIds.Contains(v.ProductId) && v.IsActive)
                .ToListAsync(cancellationToken);
        }

        return rows;
    }

    private static List<VendorListingChemicalSizeDto> BuildChemicalSizes(
        Guid productId,
        List<VendorVariantInventory>? stocks,
        IReadOnlyDictionary<Guid, List<ProductVariant>> catalogByProduct,
        IReadOnlyDictionary<Guid, decimal>? vendorPriceOverrides = null)
    {
        var stockByVariant = (stocks ?? [])
            .GroupBy(s => s.ProductVariantId)
            .ToDictionary(g => g.Key, g => g.First());

        if (catalogByProduct.TryGetValue(productId, out var catalog) && catalog.Count > 0)
        {
            return catalog
                .Select(variant => ToChemicalSize(variant, stockByVariant.GetValueOrDefault(variant.Id), vendorPriceOverrides))
                .ToList();
        }

        return (stocks ?? [])
            .Where(s => s.ProductVariant is not null)
            .OrderBy(s => s.ProductVariant.SizeValue)
            .Select(s => ToChemicalSize(s.ProductVariant, s, vendorPriceOverrides))
            .ToList();
    }

    private static VendorListingChemicalSizeDto ToChemicalSize(
        ProductVariant variant,
        VendorVariantInventory? stock,
        IReadOnlyDictionary<Guid, decimal>? vendorPriceOverrides)
        => new()
        {
            VariantId = variant.Id.ToString(),
            Label = SizeFormatting.Format(variant.SizeValue, variant.SizeUnit),
            Sku = variant.Sku ?? string.Empty,
            SizeValue = variant.SizeValue,
            SizeUnit = variant.SizeUnit ?? string.Empty,
            BuyPrice = variant.BuyPrice,
            VendorPrice = vendorPriceOverrides != null && vendorPriceOverrides.TryGetValue(variant.Id, out var payout)
                ? payout
                : variant.VendorPrice,
            TotalQuantity = stock?.TotalQuantity ?? 0,
            AvailableQuantity = stock?.AvailableQuantity ?? 0,
            ReservedQuantity = stock?.ReservedQuantity ?? 0,
        };

    private readonly record struct StockUnits(int Total, int Available, int Reserved, int Rented, int Blocked);

    private static StockUnits SumStockUnits(
        IEnumerable<VendorProductListing> rows,
        IReadOnlyDictionary<Guid, VendorInventory> flatByListing,
        IReadOnlyDictionary<Guid, List<VendorVariantInventory>> variantByListing,
        bool useVariantQuantities)
    {
        var total = 0;
        var available = 0;
        var reserved = 0;
        var rented = 0;
        var blocked = 0;
        foreach (var row in rows)
        {
            flatByListing.TryGetValue(row.Id, out var flat);
            if (useVariantQuantities
                && variantByListing.TryGetValue(row.Id, out var variants)
                && variants.Count > 0)
            {
                total += variants.Sum(v => v.TotalQuantity);
                available += variants.Sum(v => v.AvailableQuantity);
            }
            else
            {
                total += flat?.TotalQuantity ?? row.AvailableQuantity;
                available += flat?.AvailableQuantity ?? row.AvailableQuantity;
            }

            reserved += flat?.ReservedQuantity ?? 0;
            rented += flat?.RentedQuantity ?? 0;
            blocked += flat?.BlockedQuantity ?? 0;
        }

        return new StockUnits(total, available, reserved, rented, blocked);
    }

    private static VendorListingStockUnitsDto ToStockUnitsDto(StockUnits units) => new()
    {
        TotalUnits = units.Total,
        AvailableUnits = units.Available,
        ReservedUnits = units.Reserved,
        RentedUnits = units.Rented,
        BlockedUnits = units.Blocked,
    };

    public async Task<VendorListingListResult> SearchVendorListingSummariesAsync(
        Guid vendorId,
        string? search,
        string? status,
        bool? isChemical,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);
        var listings = await GetVendorProductListingsAsync(vendorId, cancellationToken);
        var productIds = listings.Select(l => l.ProductId).Distinct().ToList();
        var products = await commonDbContext.Products
            .AsNoTracking()
            .Where(p => productIds.Contains(p.Id) && !p.IsDeleted)
            .ToListAsync(cancellationToken);
        if (products.Count == 0 && productIds.Count > 0)
        {
            products = await dbContext.Products
                .AsNoTracking()
                .Where(p => productIds.Contains(p.Id) && !p.IsDeleted)
                .ToListAsync(cancellationToken);
        }

        var categoryIds = products.Select(p => p.CategoryId).Distinct().ToList();
        var categories = await commonDbContext.ProductCategories
            .AsNoTracking()
            .Where(c => categoryIds.Contains(c.Id) && !c.IsDeleted)
            .ToListAsync(cancellationToken);
        if (categories.Count == 0 && categoryIds.Count > 0)
        {
            categories = await dbContext.ProductCategories
                .AsNoTracking()
                .Where(c => categoryIds.Contains(c.Id) && !c.IsDeleted)
                .ToListAsync(cancellationToken);
        }

        var chemicalIds = await GetChemicalProductIdsAsync(productIds, cancellationToken);
        var productMap = products.ToDictionary(p => p.Id);
        var categoryMap = categories.ToDictionary(c => c.Id);

        IEnumerable<VendorProductListing> filtered = listings;
        var q = search?.Trim() ?? string.Empty;
        if (!string.IsNullOrEmpty(q))
        {
            filtered = filtered.Where(l =>
            {
                productMap.TryGetValue(l.ProductId, out var product);
                var categoryName = product != null && categoryMap.TryGetValue(product.CategoryId, out var cat)
                    ? cat.CategoryName
                    : "";
                return l.ListingTitle.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                       (product?.ProductName ?? "").Contains(q, StringComparison.OrdinalIgnoreCase) ||
                       categoryName.Contains(q, StringComparison.OrdinalIgnoreCase);
            });
        }

        var afterSearch = filtered.ToList();
        var equipmentRows = afterSearch.Where(l => !chemicalIds.Contains(l.ProductId)).ToList();
        var chemicalRows = afterSearch.Where(l => chemicalIds.Contains(l.ProductId)).ToList();
        var equipmentCount = equipmentRows.Count;
        var chemicalCount = chemicalRows.Count;
        var scoped = isChemical is null
            ? afterSearch
            : isChemical.Value ? chemicalRows : equipmentRows;
        var activeCount = scoped.Count(l => NormalizeListingStatus(l.ListingStatus) == "active");
        var inactiveCount = scoped.Count(l => NormalizeListingStatus(l.ListingStatus) == "inactive");
        var draftCount = scoped.Count(l => NormalizeListingStatus(l.ListingStatus) == "draft");

        IEnumerable<VendorProductListing> statusFiltered = afterSearch;
        if (!string.IsNullOrWhiteSpace(status) &&
            !string.Equals(status, "all", StringComparison.OrdinalIgnoreCase))
        {
            var wanted = NormalizeListingStatus(status);
            statusFiltered = afterSearch.Where(l => NormalizeListingStatus(l.ListingStatus) == wanted);
        }

        var afterSearchAndStatus = statusFiltered.ToList();
        var list = isChemical is null
            ? afterSearchAndStatus
            : afterSearchAndStatus.Where(l => chemicalIds.Contains(l.ProductId) == isChemical.Value).ToList();
        var stockListingIds = equipmentRows.Select(l => l.Id).Concat(chemicalRows.Select(l => l.Id)).Distinct().ToList();
        var stockInventories = await GetVendorInventoriesByListingIdsAsync(stockListingIds, cancellationToken);
        var stockByListing = stockInventories
            .GroupBy(i => i.VendorProductListingId)
            .ToDictionary(g => g.Key, g => g.First());
        var chemicalVariantRows = await GetVariantInventoriesByListingIdsAsync(
            chemicalRows.Select(l => l.Id).ToList(),
            cancellationToken);
        var chemicalVariantsByListing = chemicalVariantRows
            .GroupBy(v => v.VendorProductListingId)
            .ToDictionary(g => g.Key, g => g.ToList());
        var equipmentStock = SumStockUnits(equipmentRows, stockByListing, chemicalVariantsByListing, useVariantQuantities: false);
        var chemicalStock = SumStockUnits(chemicalRows, stockByListing, chemicalVariantsByListing, useVariantQuantities: true);
        var pageRows = list.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        var pageIds = pageRows.ConvertAll(l => l.Id);
        var inventoryByListing = stockByListing;
        var variantByListing = chemicalVariantsByListing;
        var listingImages = await GetVendorProductImagesByListingIdsAsync(pageIds, cancellationToken);
        var imagesByListing = listingImages
            .GroupBy(i => i.VendorProductListingId)
            .ToDictionary(g => g.Key, g => g.ToList());
        var priceOverrides = await dbContext.VendorListingPriceOverrides
            .AsNoTracking()
            .Include(x => x.Variants)
            .Where(x => pageIds.Contains(x.VendorProductListingId) && x.IsCustomPricing)
            .ToListAsync(cancellationToken);
        var priceOverrideByListing = priceOverrides.ToDictionary(x => x.VendorProductListingId);
        var pageProductIds = pageRows.Select(l => l.ProductId).Distinct().ToList();
        var chemicalPageProductIds = pageRows
            .Where(l => chemicalIds.Contains(l.ProductId))
            .Select(l => l.ProductId)
            .Distinct()
            .ToList();
        var catalogVariants = await LoadActiveProductVariantsAsync(chemicalPageProductIds, cancellationToken);
        var catalogVariantsByProduct = catalogVariants
            .GroupBy(v => v.ProductId)
            .ToDictionary(g => g.Key, g => g.OrderBy(v => v.SizeValue).ToList());
        var productImages = await GetProductImagesByProductIdsAsync(pageProductIds, cancellationToken);
        var imagesByProduct = productImages
            .GroupBy(i => i.ProductId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var items = pageRows.ConvertAll(l =>
        {
            productMap.TryGetValue(l.ProductId, out var product);
            var categoryName = product != null && categoryMap.TryGetValue(product.CategoryId, out var cat)
                ? cat.CategoryName
                : "";
            var isChem = chemicalIds.Contains(l.ProductId);
            var inv = inventoryByListing.GetValueOrDefault(l.Id);
            var variants = variantByListing.GetValueOrDefault(l.Id);
            var total = isChem && variants is { Count: > 0 }
                ? variants.Sum(v => v.TotalQuantity)
                : inv?.TotalQuantity ?? l.AvailableQuantity;
            var available = isChem && variants is { Count: > 0 }
                ? variants.Sum(v => v.AvailableQuantity)
                : inv?.AvailableQuantity ?? l.AvailableQuantity;
            var listingImage = imagesByListing.GetValueOrDefault(l.Id)?
                .FirstOrDefault(i =>
                    !string.IsNullOrWhiteSpace(i.ImageUrl) ||
                    !string.IsNullOrWhiteSpace(i.ThumbnailUrl));
            var productImage = listingImage is null
                ? imagesByProduct.GetValueOrDefault(l.ProductId)?
                    .FirstOrDefault(i =>
                        !string.IsNullOrWhiteSpace(i.ImageUrl) ||
                        !string.IsNullOrWhiteSpace(i.ThumbnailUrl))
                : null;
            string? primaryImageUrl;
            string? primaryThumbnailUrl;
            if (listingImage is not null)
            {
                primaryImageUrl = listingImage.ImageUrl;
                primaryThumbnailUrl = listingImage.ThumbnailUrl;
            }
            else if (productImage is not null)
            {
                primaryImageUrl = productImage.ImageUrl;
                primaryThumbnailUrl = productImage.ThumbnailUrl;
            }
            else
            {
                primaryImageUrl = null;
                primaryThumbnailUrl = null;
            }
            priceOverrideByListing.TryGetValue(l.Id, out var vendorPrice);
            var hasCustomVendorPrice = vendorPrice is { IsCustomPricing: true };
            return new VendorListingSummaryDto
            {
                Id = l.Id.ToString(),
                ProductId = l.ProductId.ToString(),
                ListingTitle = l.ListingTitle,
                ProductName = product?.ProductName ?? l.ListingTitle,
                CategoryName = string.IsNullOrWhiteSpace(categoryName) ? "N/A" : categoryName,
                DailyRent = product?.DailyRent ?? l.DailyRent,
                WeeklyRent = product?.WeeklyRent ?? l.WeeklyRent,
                MonthlyRent = product?.MonthlyRent ?? l.MonthlyRent,
                SecurityDeposit = product?.SecurityDeposit ?? l.SecurityDeposit,
                AvailableQuantity = available,
                TotalQuantity = total,
                ReservedQuantity = inv?.ReservedQuantity ?? 0,
                RentedQuantity = inv?.RentedQuantity ?? 0,
                BlockedQuantity = inv?.BlockedQuantity ?? 0,
                ListingStatus = l.ListingStatus,
                IsChemical = isChem,
                PrimaryImageUrl = ResolveStoredFileUrl(primaryImageUrl),
                PrimaryThumbnailUrl = ResolveStoredFileUrl(primaryThumbnailUrl),
                BrandName = product?.BrandName,
                ModelName = product?.ModelName,
                HasCustomVendorPricing = hasCustomVendorPrice,
                VendorDailyRent = hasCustomVendorPrice && vendorPrice!.VendorDailyRent.HasValue
                    ? vendorPrice.VendorDailyRent.Value
                    : product?.VendorDailyRent ?? 0m,
                VendorBuyPrice = hasCustomVendorPrice && vendorPrice!.VendorBuyPrice.HasValue
                    ? vendorPrice.VendorBuyPrice
                    : product?.VendorBuyPrice,
                VariantPayouts = hasCustomVendorPrice
                    ? vendorPrice!.Variants.Select(v => new VendorListingVariantPayoutDto
                    {
                        VariantId = v.ProductVariantId.ToString(),
                        VendorPrice = v.VendorPrice,
                    }).ToList()
                    : [],
                ChemicalSizes = isChem
                    ? BuildChemicalSizes(
                        l.ProductId,
                        variants,
                        catalogVariantsByProduct,
                        hasCustomVendorPrice
                            ? vendorPrice!.Variants
                                .GroupBy(v => v.ProductVariantId)
                                .ToDictionary(g => g.Key, g => g.Last().VendorPrice)
                            : null)
                    : [],
            };
        });

        return new VendorListingListResult
        {
            Items = items,
            TotalCount = list.Count,
            Page = page,
            PageSize = pageSize,
            TotalUnits = equipmentStock.Total + chemicalStock.Total,
            AvailableUnits = equipmentStock.Available + chemicalStock.Available,
            ReservedUnits = equipmentStock.Reserved + chemicalStock.Reserved,
            RentedUnits = equipmentStock.Rented + chemicalStock.Rented,
            BlockedUnits = equipmentStock.Blocked + chemicalStock.Blocked,
            EquipmentCount = equipmentCount,
            ChemicalCount = chemicalCount,
            ActiveCount = activeCount,
            InactiveCount = inactiveCount,
            DraftCount = draftCount,
            EquipmentStock = ToStockUnitsDto(equipmentStock),
            ChemicalStock = ToStockUnitsDto(chemicalStock),
        };
    }

    private string? ResolveStoredFileUrl(string? storedFileReference)
    {
        if (string.IsNullOrWhiteSpace(storedFileReference)) return null;
        return fileUrlResolver.Resolve(storedFileReference);
    }

    private static string NormalizeListingStatus(string status)
    {
        var normalized = status.Trim().ToLowerInvariant();
        if (normalized is "approved" or "active") return "active";
        if (normalized is "inactive" or "blocked" or "rejected") return "inactive";
        if (normalized is "draft" or "pending" or "under_review" or "submitted") return "draft";
        return normalized;
    }

    public Task<VendorPushSubscription?> GetVendorPushSubscriptionAsync(Guid vendorId, CancellationToken cancellationToken)
    {
        return dbContext.VendorPushSubscriptions
            .FirstOrDefaultAsync(x => x.VendorId == vendorId && !x.IsDeleted, cancellationToken);
    }

    public async Task UpsertVendorPushSubscriptionAsync(VendorPushSubscription subscription, CancellationToken cancellationToken)
    {
        var existing = await dbContext.VendorPushSubscriptions
            .FirstOrDefaultAsync(x => x.VendorId == subscription.VendorId && !x.IsDeleted, cancellationToken);

        if (existing != null)
        {
            existing.Endpoint = subscription.Endpoint;
            existing.P256DH = subscription.P256DH;
            existing.Auth = subscription.Auth;
            dbContext.VendorPushSubscriptions.Update(existing);
        }
        else
        {
            await dbContext.VendorPushSubscriptions.AddAsync(subscription, cancellationToken);
        }
    }

    public async Task DeleteVendorPushSubscriptionAsync(Guid vendorId, CancellationToken cancellationToken)
    {
        var subscription = await dbContext.VendorPushSubscriptions
            .FirstOrDefaultAsync(x => x.VendorId == vendorId && !x.IsDeleted, cancellationToken);

        if (subscription != null)
        {
            subscription.IsDeleted = true;
            subscription.DeletedAt = DateTimeOffset.UtcNow;
            dbContext.VendorPushSubscriptions.Update(subscription);
        }
    }

    public Task<AdminUser?> GetAdminUserByIdAsync(Guid adminUserId, CancellationToken cancellationToken)
    {
        return adminDbContext.AdminUsers
            .Include(x => x.AdminRole)
            .FirstOrDefaultAsync(x => x.Id == adminUserId && !x.IsDeleted, cancellationToken);
    }

    public Task<AdminUser?> GetAdminUserByEmailAsync(string email, CancellationToken cancellationToken)
    {
        var normalized = email.Trim().ToLowerInvariant();
        return adminDbContext.AdminUsers
            .Include(x => x.AdminRole)
            .FirstOrDefaultAsync(x => x.Email == normalized && !x.IsDeleted, cancellationToken);
    }

    public Task<AdminUser?> GetAdminUserByPhoneAsync(string phoneNumber, CancellationToken cancellationToken)
    {
        var normalized = IndianMobilePhone.NormalizeDigits(phoneNumber);
        if (string.IsNullOrEmpty(normalized))
            return Task.FromResult<AdminUser?>(null);

        return adminDbContext.AdminUsers
            .Include(x => x.AdminRole)
            .FirstOrDefaultAsync(x => x.Phone == normalized && !x.IsDeleted, cancellationToken);
    }

    public async Task AddAdminUserAsync(AdminUser adminUser, CancellationToken cancellationToken)
    {
        await adminDbContext.AdminUsers.AddAsync(adminUser, cancellationToken);
    }

    public Task UpdateAdminUserAsync(AdminUser adminUser, CancellationToken cancellationToken)
    {
        adminDbContext.AdminUsers.Update(adminUser);
        return Task.CompletedTask;
    }

    public Task<List<AdminUser>> GetAdminUsersAsync(CancellationToken cancellationToken)
    {
        return adminDbContext.AdminUsers
            .Include(x => x.AdminRole)
            .Where(x => !x.IsDeleted)
            .OrderBy(x => x.FullName)
            .ToListAsync(cancellationToken);
    }

    public async Task<(List<AdminUser> Items, int TotalCount)> SearchAdminUsersPagedAsync(
        string? searchTerm,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var filtered = adminDbContext.AdminUsers.AsNoTracking().Where(x => !x.IsDeleted);

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = $"%{searchTerm.Trim()}%";
            filtered = filtered.Where(x =>
                EF.Functions.ILike(x.FullName, term)
                || EF.Functions.ILike(x.Email, term)
                || EF.Functions.ILike(x.Role, term)
                || (x.AdminRole != null && (
                    EF.Functions.ILike(x.AdminRole.Code, term)
                    || EF.Functions.ILike(x.AdminRole.Name, term))));
        }

        var totalCount = await filtered.CountAsync(cancellationToken);
        var items = await filtered
            .Include(x => x.AdminRole)
            .OrderBy(x => x.FullName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public Task<int> CountActiveSuperAdminsAsync(CancellationToken cancellationToken)
    {
        return adminDbContext.AdminUsers
            .CountAsync(x => !x.IsDeleted
                && x.IsActive
                && x.Role == SuperAdminRules.RoleCode, cancellationToken);
    }

    public async Task<List<string>> GetAdminPermissionCodesAsync(Guid adminUserId, CancellationToken cancellationToken)
    {
        var admin = await adminDbContext.AdminUsers
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == adminUserId && !x.IsDeleted, cancellationToken);
        if (admin is null) return [];

        if (admin.Role == "super_admin" || admin.AdminRole?.Code == "super_admin")
        {
            return AdminPermissions.AllCodes.ToList();
        }

        if (admin.RoleId is Guid roleId)
        {
            var roleCodes = await GetPermissionCodesForRoleAsync(roleId, cancellationToken);
            if (string.Equals(admin.Role, SuperAdminRules.RoleCode, StringComparison.OrdinalIgnoreCase))
            {
                return AdminPermissions.AllCodes
                    .Union(roleCodes, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            return roleCodes;
        }

        // Legacy fallback: map string role via seeded system matrix
        if (AdminPermissions.SystemRolePermissions.TryGetValue(admin.Role, out var codes))
            return codes.ToList();
        return [];
    }

    public async Task<string?> GetAdminRoleCodeAsync(Guid adminUserId, CancellationToken cancellationToken)
    {
        var admin = await adminDbContext.AdminUsers
            .AsNoTracking()
            .Include(x => x.AdminRole)
            .FirstOrDefaultAsync(x => x.Id == adminUserId && !x.IsDeleted, cancellationToken);
        if (admin is null) return null;
        return admin.AdminRole?.Code ?? admin.Role;
    }

    public Task<List<AdminRole>> GetAdminRolesAsync(CancellationToken cancellationToken) =>
        adminDbContext.AdminRoles
            .Where(x => !x.IsDeleted)
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

    public Task<AdminRole?> GetAdminRoleByIdAsync(Guid roleId, CancellationToken cancellationToken) =>
        adminDbContext.AdminRoles
            .Include(x => x.RolePermissions)
            .FirstOrDefaultAsync(x => x.Id == roleId && !x.IsDeleted, cancellationToken);

    public Task<AdminRole?> GetAdminRoleByCodeAsync(string code, CancellationToken cancellationToken)
    {
        var normalized = code.Trim().ToLowerInvariant();
        return adminDbContext.AdminRoles
            .FirstOrDefaultAsync(x => x.Code == normalized && !x.IsDeleted, cancellationToken);
    }

    public async Task AddAdminRoleAsync(AdminRole role, CancellationToken cancellationToken) =>
        await adminDbContext.AdminRoles.AddAsync(role, cancellationToken);

    public Task UpdateAdminRoleAsync(AdminRole role, CancellationToken cancellationToken)
    {
        adminDbContext.AdminRoles.Update(role);
        return Task.CompletedTask;
    }

    public async Task<List<AdminPermission>> GetAdminPermissionsAsync(CancellationToken cancellationToken)
    {
        var existing = await adminDbContext.AdminPermissions
            .OrderBy(x => x.Category)
            .ThenBy(x => x.Name)
            .ToListAsync(cancellationToken);

        var existingCodes = existing.Select(x => x.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = AdminPermissions.Catalog
            .Where(c => !existingCodes.Contains(c.Code))
            .ToList();

        if (missing.Count > 0)
        {
            foreach (var (code, name, category, desc) in missing)
            {
                var perm = new AdminPermission
                {
                    Id = Guid.NewGuid(),
                    Code = code,
                    Name = name,
                    Category = category,
                    Description = desc
                };
                await adminDbContext.AdminPermissions.AddAsync(perm, cancellationToken);
                existing.Add(perm);
            }
            await adminDbContext.SaveChangesAsync(cancellationToken);
        }

        foreach (var (roleCode, expectedCodes) in AdminPermissions.SystemRolePermissions)
        {
            var role = await adminDbContext.AdminRoles
                .FirstOrDefaultAsync(r => r.Code == roleCode, cancellationToken);
            if (role is null) continue;

            var existingRolePermIds = await adminDbContext.AdminRolePermissions
                .Where(rp => rp.RoleId == role.Id)
                .Select(rp => rp.PermissionId)
                .ToListAsync(cancellationToken);

            var existingRolePermSet = existingRolePermIds.ToHashSet();
            var expectedPermIds = existing
                .Where(p => expectedCodes.Contains(p.Code, StringComparer.OrdinalIgnoreCase))
                .Select(p => p.Id)
                .ToList();

            var missingForRole = expectedPermIds
                .Where(pid => !existingRolePermSet.Contains(pid))
                .ToList();

            if (missingForRole.Count > 0)
            {
                foreach (var pid in missingForRole)
                {
                    await adminDbContext.AdminRolePermissions.AddAsync(new AdminRolePermission
                    {
                        RoleId = role.Id,
                        PermissionId = pid
                    }, cancellationToken);
                }
                await adminDbContext.SaveChangesAsync(cancellationToken);
            }
        }

        return existing.OrderBy(x => x.Category).ThenBy(x => x.Name).ToList();
    }

    public async Task SetAdminRolePermissionsAsync(Guid roleId, IReadOnlyList<Guid> permissionIds, CancellationToken cancellationToken)
    {
        var existing = await adminDbContext.AdminRolePermissions
            .Where(x => x.RoleId == roleId)
            .ToListAsync(cancellationToken);
        adminDbContext.AdminRolePermissions.RemoveRange(existing);
        foreach (var pid in permissionIds.Distinct())
        {
            await adminDbContext.AdminRolePermissions.AddAsync(new AdminRolePermission
            {
                RoleId = roleId,
                PermissionId = pid
            }, cancellationToken);
        }
    }

    public async Task<List<string>> GetPermissionCodesForRoleAsync(Guid roleId, CancellationToken cancellationToken)
    {
        var role = await adminDbContext.AdminRoles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == roleId, cancellationToken);
        if (role?.Code == "super_admin")
        {
            return AdminPermissions.AllCodes.ToList();
        }

        return await adminDbContext.AdminRolePermissions
            .AsNoTracking()
            .Where(x => x.RoleId == roleId)
            .Join(adminDbContext.AdminPermissions, rp => rp.PermissionId, p => p.Id, (_, p) => p.Code)
            .ToListAsync(cancellationToken);
    }

    public async Task AddImpersonationExchangeAsync(AdminImpersonationExchange exchange, CancellationToken cancellationToken) =>
        await adminDbContext.AdminImpersonationExchanges.AddAsync(exchange, cancellationToken);

    public Task<AdminImpersonationExchange?> GetImpersonationExchangeByCodeHashAsync(string codeHash, CancellationToken cancellationToken) =>
        adminDbContext.AdminImpersonationExchanges
            .FirstOrDefaultAsync(x => x.CodeHash == codeHash, cancellationToken);

    public Task UpdateImpersonationExchangeAsync(AdminImpersonationExchange exchange, CancellationToken cancellationToken)
    {
        adminDbContext.AdminImpersonationExchanges.Update(exchange);
        return Task.CompletedTask;
    }

    public async Task AddAdminAuditLogAsync(AdminAuditLog auditLog, CancellationToken cancellationToken)
    {
        await adminDbContext.AdminAuditLogs.AddAsync(auditLog, cancellationToken);
    }

    public Task<List<AdminAuditLog>> GetAdminAuditLogsAsync(Guid? adminId, CancellationToken cancellationToken)
    {
        var query = adminDbContext.AdminAuditLogs
            .Include(x => x.AdminUser)
            .Where(x => !x.IsDeleted)
            .AsQueryable();

        if (adminId.HasValue && adminId.Value != Guid.Empty)
        {
            query = query.Where(x => x.AdminId == adminId.Value);
        }

        return query
            .OrderByDescending(x => x.CreatedOnUtc)
            .ToListAsync(cancellationToken);
    }

    public Task<int> CountPendingVendorsAsync(CancellationToken cancellationToken)
    {
        return dbContext.Vendors
            .AsNoTracking()
            .Where(v => !v.IsDeleted && v.AccountStatus.ToLower() == "pending")
            .CountAsync(cancellationToken);
    }

    public Task<int> CountListingPricingAlertsAsync(CancellationToken cancellationToken)
    {
        return adminDbContext.AdminAuditLogs
            .AsNoTracking()
            .Where(x => !x.IsDeleted && (
                x.ActionType.ToLower() == "vendor.listing.created" ||
                x.ActionType.ToLower() == "vendor.listing.updated"))
            .CountAsync(cancellationToken);
    }

    public Task<int> CountAdminAuditLogsAsync(CancellationToken cancellationToken)
    {
        return adminDbContext.AdminAuditLogs
            .AsNoTracking()
            .Where(x => !x.IsDeleted)
            .CountAsync(cancellationToken);
    }

    public async Task<List<AdminAlertPendingVendorRow>> SearchPendingVendorAlertsAsync(
        int take,
        CancellationToken cancellationToken)
    {
        var limit = Math.Clamp(take, 1, 200);
        return await dbContext.Vendors
            .AsNoTracking()
            .Where(v => !v.IsDeleted && v.AccountStatus.ToLower() == "pending")
            .OrderByDescending(v => v.CreatedOnUtc)
            .Take(limit)
            .Select(v => new AdminAlertPendingVendorRow(
                v.Id.ToString(),
                v.Email,
                v.AccountStatus,
                v.Profile != null && !v.Profile.IsDeleted ? v.Profile.BusinessName : null,
                v.Profile != null && !v.Profile.IsDeleted ? v.Profile.OwnerName : null,
                v.CreatedOnUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<AdminAlertAuditLogPage> SearchAdminAlertAuditLogsAsync(
        string kind,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var safePage = Math.Max(1, page);
        var safePageSize = Math.Clamp(pageSize, 1, 200);
        var filter = (kind ?? "all").Trim().ToLowerInvariant();

        var query = adminDbContext.AdminAuditLogs
            .AsNoTracking()
            .Where(x => !x.IsDeleted);

        if (filter == "listing")
        {
            query = query.Where(x =>
                x.ActionType.ToLower() == "vendor.listing.created" ||
                x.ActionType.ToLower() == "vendor.listing.updated");
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var rows = await query
            .Include(x => x.AdminUser)
            .OrderByDescending(x => x.CreatedOnUtc)
            .Skip((safePage - 1) * safePageSize)
            .Take(safePageSize)
            .ToListAsync(cancellationToken);

        return new AdminAlertAuditLogPage
        {
            TotalCount = totalCount,
            Items = rows.Select(x => new AdminAuditLogDto(
                x.Id.ToString(),
                x.AdminId.ToString(),
                x.AdminUser?.FullName,
                x.AdminUser?.Email,
                x.ActionType,
                x.EntityType,
                x.EntityId?.ToString(),
                x.OldValue,
                x.NewValue,
                x.Notes,
                x.CreatedOnUtc.ToSafeDateTimeOffset())).ToList(),
        };
    }

    public async Task<AdminDashboardVendorSnapshot> GetAdminDashboardVendorSnapshotAsync(
        int pendingTake,
        CancellationToken cancellationToken)
    {
        var limit = Math.Clamp(pendingTake, 1, 20);

        var statusCounts = await dbContext.Vendors
            .AsNoTracking()
            .Where(v => !v.IsDeleted)
            .GroupBy(v => v.AccountStatus.ToLower())
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var pendingVendors = await dbContext.Vendors
            .AsNoTracking()
            .Where(v => !v.IsDeleted && v.AccountStatus.ToLower() == "pending")
            .OrderByDescending(v => v.CreatedOnUtc)
            .Take(limit)
            .Select(v => new AdminDashboardPendingVendorRow(
                v.Id.ToString(),
                v.Email,
                v.RegistrationStage,
                v.IsEmailVerified))
            .ToListAsync(cancellationToken);

        return new AdminDashboardVendorSnapshot
        {
            TotalVendorCount = statusCounts.Sum(x => x.Count),
            PendingVendorCount = statusCounts.FirstOrDefault(x => x.Status == "pending")?.Count ?? 0,
            ActiveVendorCount = statusCounts.FirstOrDefault(x => x.Status == "active")?.Count ?? 0,
            PendingVendors = pendingVendors,
        };
    }

    public async Task<AdminDashboardAuditSnapshot> GetAdminDashboardAuditSnapshotAsync(
        DateTime sinceUtc,
        int take,
        CancellationToken cancellationToken)
    {
        var limit = Math.Clamp(take, 1, 20);
        var query = adminDbContext.AdminAuditLogs
            .AsNoTracking()
            .Where(x => !x.IsDeleted && x.CreatedOnUtc >= sinceUtc);

        var count = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(x => x.CreatedOnUtc)
            .Take(limit)
            .Select(x => new AdminDashboardAuditLogRow(
                x.Id.ToString(),
                x.ActionType,
                x.AdminUser != null ? x.AdminUser.FullName : null,
                x.AdminUser != null ? x.AdminUser.Email : null,
                x.AdminId.ToString(),
                x.EntityType))
            .ToListAsync(cancellationToken);

        return new AdminDashboardAuditSnapshot
        {
            AuditEventCountLast7Days = count,
            RecentAuditLogs = rows,
        };
    }

    public async Task<AdminAuditLogListResult> SearchAdminAuditLogSummariesAsync(
        AdminAuditLogListQuerySpec spec,
        CancellationToken cancellationToken)
    {
        var page = Math.Max(1, spec.Page);
        var pageSize = Math.Clamp(spec.PageSize, 1, 100);
        var search = spec.Search?.Trim() ?? string.Empty;
        Guid? adminId = Guid.TryParse(spec.AdminUserId, out var parsed) && parsed != Guid.Empty
            ? parsed
            : null;

        var actorRows = await adminDbContext.AdminAuditLogs
            .AsNoTracking()
            .Where(x => !x.IsDeleted)
            .Select(x => new
            {
                x.AdminId,
                FullName = x.AdminUser != null ? x.AdminUser.FullName : null,
                Email = x.AdminUser != null ? x.AdminUser.Email : null,
            })
            .Distinct()
            .ToListAsync(cancellationToken);

        var actors = actorRows
            .GroupBy(x => x.AdminId)
            .OrderBy(g => g.First().FullName ?? g.First().Email ?? g.Key.ToString())
            .Select(g =>
            {
                var row = g.First();
                var label = !string.IsNullOrWhiteSpace(row.FullName)
                    ? row.FullName
                    : !string.IsNullOrWhiteSpace(row.Email)
                        ? row.Email!
                        : g.Key.ToString();
                return new AdminAuditLogActorOption(g.Key.ToString(), label);
            })
            .ToList();

        var query = adminDbContext.AdminAuditLogs
            .AsNoTracking()
            .Where(x => !x.IsDeleted);

        if (adminId.HasValue)
        {
            query = query.Where(x => x.AdminId == adminId.Value);
        }

        if (!string.IsNullOrEmpty(search))
        {
            var s = search.ToLower();
            query = query.Where(x =>
                x.ActionType.ToLower().Contains(s) ||
                x.EntityType.ToLower().Contains(s));
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(x => x.CreatedOnUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new AdminAuditLogListRow(
                x.Id.ToString(),
                x.ActionType,
                x.EntityType,
                x.AdminId.ToString(),
                x.AdminUser != null ? x.AdminUser.FullName : null,
                x.AdminUser != null ? x.AdminUser.Email : null,
                x.OldValue,
                x.NewValue))
            .ToListAsync(cancellationToken);

        return new AdminAuditLogListResult
        {
            Items = items,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize,
            Actors = actors,
        };
    }

    public Task<PasswordResetToken?> GetPasswordResetTokenAsync(string token, CancellationToken cancellationToken)
    {
        return adminDbContext.PasswordResetTokens
            .FirstOrDefaultAsync(x => x.Token == token, cancellationToken);
    }

    public async Task AddPasswordResetTokenAsync(PasswordResetToken token, CancellationToken cancellationToken)
    {
        await adminDbContext.PasswordResetTokens.AddAsync(token, cancellationToken);
    }

    public async Task MarkPasswordResetTokenAsUsedAsync(string token, CancellationToken cancellationToken)
    {
        var resetToken = await adminDbContext.PasswordResetTokens
            .FirstOrDefaultAsync(x => x.Token == token, cancellationToken);
        
        if (resetToken != null)
        {
            resetToken.IsUsed = true;
            resetToken.UsedAt = DateTimeOffset.UtcNow;
            adminDbContext.PasswordResetTokens.Update(resetToken);
        }
    }

    public Task<RefreshToken?> GetRefreshTokenAsync(string token, CancellationToken cancellationToken)
    {
        return adminDbContext.RefreshTokens
            .FirstOrDefaultAsync(x => x.Token == token, cancellationToken);
    }

    public async Task AddRefreshTokenAsync(RefreshToken token, CancellationToken cancellationToken)
    {
        await adminDbContext.RefreshTokens.AddAsync(token, cancellationToken);
    }

    public Task UpdateRefreshTokenAsync(RefreshToken token, CancellationToken cancellationToken)
    {
        adminDbContext.RefreshTokens.Update(token);
        return Task.CompletedTask;
    }

    public async Task RevokeRefreshTokensForUserAsync(string userId, CancellationToken cancellationToken)
    {
        var tokens = await adminDbContext.RefreshTokens
            .Where(x => x.UserId == userId && !x.IsRevoked)
            .ToListAsync(cancellationToken);
        foreach (var token in tokens)
            token.IsRevoked = true;
    }

    public async Task AddSupportTicketAsync(SupportTicket ticket, CancellationToken cancellationToken)
    {
        await dbContext.SupportTickets.AddAsync(ticket, cancellationToken);
    }

    public Task<SupportTicket?> GetSupportTicketByIdAsync(Guid ticketId, CancellationToken cancellationToken)
    {
        return dbContext.SupportTickets
            .Include(x => x.Messages)
            .Include(x => x.Vendor)!
                .ThenInclude(v => v!.Profile)
            .FirstOrDefaultAsync(x => x.Id == ticketId && !x.IsDeleted, cancellationToken);
    }

    public Task<List<SupportTicket>> GetSupportTicketsByVendorIdAsync(Guid vendorId, CancellationToken cancellationToken)
    {
        return dbContext.SupportTickets
            .Include(x => x.Messages)
            .Where(x => x.VendorId == vendorId && !x.IsDeleted)
            .OrderByDescending(x => x.CreatedOnUtc)
            .ToListAsync(cancellationToken);
    }

    public Task<List<SupportTicket>> GetSupportTicketsAsync(CancellationToken cancellationToken)
    {
        return dbContext.SupportTickets
            .Include(x => x.Vendor)!
                .ThenInclude(v => v!.Profile)
            .Include(x => x.Messages)
            .Where(x => !x.IsDeleted)
            .OrderByDescending(x => x.CreatedOnUtc)
            .ToListAsync(cancellationToken);
    }

    public async Task<(List<SupportTicket> Items, int TotalCount)> SearchSupportTicketsForAdminPagedAsync(
        string? searchTerm,
        string? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken,
        bool unreadOnly = false)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = dbContext.SupportTickets.AsNoTracking().Where(t => !t.IsDeleted);

        if (unreadOnly)
        {
            query = query.Where(t =>
                t.Status.ToLower() != "closed"
                && t.Messages.Any(m =>
                    !m.IsDeleted
                    && !m.IsRead
                    && (m.SenderType == "Vendor" || m.SenderType == "AI")));
        }

        var statusKey = status?.Trim().ToLowerInvariant();
        if (statusKey is "open")
            query = query.Where(t => t.Status.ToLower() == "open");
        else if (statusKey is "in progress")
            query = query.Where(t => t.Status.ToLower() == "in progress");
        else if (statusKey is "done")
            query = query.Where(t => t.Status.ToLower() == "closed" || t.Status.ToLower() == "resolved");

        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = $"%{searchTerm.Trim()}%";
            query = query.Where(t =>
                EF.Functions.ILike(t.TicketNumber, term)
                || EF.Functions.ILike(t.Subject, term)
                || (t.Vendor != null && EF.Functions.ILike(t.Vendor.Email, term))
                || (t.Vendor != null && t.Vendor.Profile != null && EF.Functions.ILike(t.Vendor.Profile.BusinessName, term)));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var pageIds = await query
            .Select(t => new
            {
                t.Id,
                Unread = t.Status.ToLower() == "closed"
                    ? 0
                    : t.Messages.Count(m =>
                        !m.IsDeleted
                        && !m.IsRead
                        && (m.SenderType == "Vendor" || m.SenderType == "AI")),
                LastAt = t.Messages
                    .Where(m => !m.IsDeleted)
                    .Select(m => (DateTime?)m.CreatedOnUtc)
                    .Max() ?? t.ModifiedOnUtc ?? t.CreatedOnUtc
            })
            .OrderByDescending(x => x.Unread > 0)
            .ThenByDescending(x => x.LastAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);

        var items = pageIds.Count == 0
            ? []
            : await dbContext.SupportTickets
                .AsNoTracking()
                .Include(t => t.Vendor)!
                    .ThenInclude(v => v!.Profile)
                .Include(t => t.Messages)
                .Where(t => pageIds.Contains(t.Id))
                .ToListAsync(cancellationToken);

        var order = pageIds.Select((id, index) => (id, index)).ToDictionary(x => x.id, x => x.index);
        items = items.OrderBy(t => order.GetValueOrDefault(t.Id, int.MaxValue)).ToList();

        return (items, totalCount);
    }

    public async Task UpdateSupportTicketAsync(SupportTicket ticket, CancellationToken cancellationToken)
    {
        dbContext.SupportTickets.Update(ticket);
        await Task.CompletedTask;
    }

    public async Task AddSupportMessageAsync(SupportMessage message, CancellationToken cancellationToken)
    {
        await dbContext.SupportMessages.AddAsync(message, cancellationToken);
    }

    public Task<List<SupportMessage>> GetSupportMessagesByTicketIdAsync(Guid ticketId, CancellationToken cancellationToken)
    {
        return dbContext.SupportMessages
            .Where(x => x.TicketId == ticketId && !x.IsDeleted)
            .OrderBy(x => x.CreatedOnUtc)
            .ToListAsync(cancellationToken);
    }

    public Task<int> CountUnreadAdminSupportMessagesAsync(CancellationToken cancellationToken) =>
        (
            from m in dbContext.SupportMessages
            join t in dbContext.SupportTickets on m.TicketId equals t.Id
            where !m.IsDeleted
                  && !m.IsRead
                  && (m.SenderType == "Vendor" || m.SenderType == "AI")
                  && !t.IsDeleted
                  && t.Status != "Closed"
            select m
        ).CountAsync(cancellationToken);

    public async Task<Dictionary<Guid, int>> GetUnreadAdminSupportCountsByTicketAsync(CancellationToken cancellationToken)
    {
        var rows = await (
            from m in dbContext.SupportMessages
            join t in dbContext.SupportTickets on m.TicketId equals t.Id
            where !m.IsDeleted
                  && !m.IsRead
                  && (m.SenderType == "Vendor" || m.SenderType == "AI")
                  && !t.IsDeleted
                  && t.Status != "Closed"
            group m by m.TicketId into g
            select new { TicketId = g.Key, Count = g.Count() }
        ).ToListAsync(cancellationToken);

        return rows.ToDictionary(x => x.TicketId, x => x.Count);
    }

    public Task<int> CountUnreadAdminSupportMessagesForTicketAsync(Guid ticketId, CancellationToken cancellationToken) =>
        dbContext.SupportMessages
            .Where(m => m.TicketId == ticketId
                        && !m.IsDeleted
                        && !m.IsRead
                        && (m.SenderType == "Vendor" || m.SenderType == "AI"))
            .CountAsync(cancellationToken);

    public async Task<int> MarkSupportMessagesReadForAdminAsync(Guid ticketId, CancellationToken cancellationToken)
    {
        var messages = await dbContext.SupportMessages
            .Where(m => m.TicketId == ticketId
                        && !m.IsDeleted
                        && !m.IsRead
                        && (m.SenderType == "Vendor" || m.SenderType == "AI"))
            .ToListAsync(cancellationToken);

        foreach (var message in messages)
        {
            message.IsRead = true;
            message.ModifiedOnUtc = DateTime.UtcNow;
        }

        return messages.Count;
    }

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken)
    {
        var primaryChanges = await dbContext.SaveChangesAsync(cancellationToken);
        var adminChanges = await adminDbContext.SaveChangesAsync(cancellationToken);
        var commonChanges = await commonDbContext.SaveChangesAsync(cancellationToken);
        return primaryChanges + adminChanges + commonChanges;
    }

    private static ProductCategory CloneCategory(ProductCategory source) =>
        new()
        {
            Id = source.Id,
            CategoryName = source.CategoryName,
            PrescriptionRequired = source.PrescriptionRequired,
            DepositRequired = source.DepositRequired,
            InstallationRequired = source.InstallationRequired,
            EmergencySupportEnabled = source.EmergencySupportEnabled,
            IsChemical = source.IsChemical,
            IsActive = source.IsActive,
            CreatedOnUtc = source.CreatedOnUtc,
            ModifiedOnUtc = source.ModifiedOnUtc,
            IsDeleted = source.IsDeleted,
            DeletedAt = source.DeletedAt,
            DeletedBy = source.DeletedBy,
        };

    private static void CopyCategoryValues(ProductCategory source, ProductCategory destination)
    {
        destination.CategoryName = source.CategoryName;
        destination.PrescriptionRequired = source.PrescriptionRequired;
        destination.DepositRequired = source.DepositRequired;
        destination.InstallationRequired = source.InstallationRequired;
        destination.EmergencySupportEnabled = source.EmergencySupportEnabled;
        destination.IsChemical = source.IsChemical;
        destination.IsActive = source.IsActive;
        destination.CreatedOnUtc = source.CreatedOnUtc;
        destination.ModifiedOnUtc = source.ModifiedOnUtc;
        destination.IsDeleted = source.IsDeleted;
        destination.DeletedAt = source.DeletedAt;
        destination.DeletedBy = source.DeletedBy;
    }

    private static Product CloneProduct(Product source) =>
        new()
        {
            Id = source.Id,
            CategoryId = source.CategoryId,
            ProductName = source.ProductName,
            BrandName = source.BrandName,
            ModelName = source.ModelName,
            ShortDescription = source.ShortDescription,
            LongDescription = source.LongDescription,
            DailyRent = source.DailyRent,
            WeeklyRent = source.WeeklyRent,
            MonthlyRent = source.MonthlyRent,
            SecurityDeposit = source.SecurityDeposit,
            BuyPrice = source.BuyPrice,
            VendorDailyRent = source.VendorDailyRent,
            VendorWeeklyRent = source.VendorWeeklyRent,
            VendorMonthlyRent = source.VendorMonthlyRent,
            VendorSecurityDeposit = source.VendorSecurityDeposit,
            VendorBuyPrice = source.VendorBuyPrice,
            GstPercent = source.GstPercent,
            IsRentEnabled = source.IsRentEnabled,
            IsBuyEnabled = source.IsBuyEnabled,
            IsActive = source.IsActive,
            EmergencySupport = source.EmergencySupport,
            CreatedOnUtc = source.CreatedOnUtc,
            ModifiedOnUtc = source.ModifiedOnUtc,
            IsDeleted = source.IsDeleted,
            DeletedAt = source.DeletedAt,
            DeletedBy = source.DeletedBy,
            ChemicalProperty = source.ChemicalProperty == null ? null : new ChemicalProperty
            {
                Id = source.ChemicalProperty.Id == Guid.Empty ? Guid.NewGuid() : source.ChemicalProperty.Id,
                ProductId = source.Id,
                CasNumber = source.ChemicalProperty.CasNumber,
                ChemicalFormula = source.ChemicalProperty.ChemicalFormula,
                PurityPercentage = source.ChemicalProperty.PurityPercentage,
                MolecularWeight = source.ChemicalProperty.MolecularWeight,
                BaseUnit = source.ChemicalProperty.BaseUnit,
                SdsDocumentUrl = source.ChemicalProperty.SdsDocumentUrl,
                CoaDocumentUrl = source.ChemicalProperty.CoaDocumentUrl,
            },
            Variants = source.Variants?.Select(v => new ProductVariant
            {
                Id = v.Id,
                ProductId = v.ProductId,
                Sku = v.Sku,
                SizeValue = v.SizeValue,
                SizeUnit = v.SizeUnit,
                VendorPrice = v.VendorPrice,
                BuyPrice = v.BuyPrice,
                IsActive = v.IsActive,
                CreatedOnUtc = v.CreatedOnUtc,
                ModifiedOnUtc = v.ModifiedOnUtc
            }).ToList() ?? [],
            RentalPricingPlans = source.RentalPricingPlans?.Select(p => new ProductRentalPricingPlan
            {
                Id = p.Id,
                ProductId = p.ProductId,
                DurationLabel = p.DurationLabel,
                DurationDays = p.DurationDays,
                BillingCycles = p.BillingCycles,
                NormalPrice = p.NormalPrice,
                DiscountType = p.DiscountType,
                DiscountValue = p.DiscountValue,
                FinalRentalPrice = p.FinalRentalPrice,
                IsRecommended = p.IsRecommended,
                IsActive = p.IsActive,
                SortOrder = p.SortOrder,
                RentalDurationMasterId = p.RentalDurationMasterId,
                RentalDurationIconId = p.RentalDurationIconId,
                IconUrl = p.IconUrl,
                IconThumbnailUrl = p.IconThumbnailUrl,
                ValueTier = p.ValueTier,
                IconName = p.IconName,
                CreatedOnUtc = p.CreatedOnUtc,
                ModifiedOnUtc = p.ModifiedOnUtc
            }).ToList() ?? []
        };

    private static void CopyProductValues(Product source, Product destination)
    {
        destination.CategoryId = source.CategoryId;
        destination.ProductName = source.ProductName;
        destination.BrandName = source.BrandName;
        destination.ModelName = source.ModelName;
        destination.ShortDescription = source.ShortDescription;
        destination.LongDescription = source.LongDescription;
        destination.DailyRent = source.DailyRent;
        destination.WeeklyRent = source.WeeklyRent;
        destination.MonthlyRent = source.MonthlyRent;
        destination.SecurityDeposit = source.SecurityDeposit;
        destination.BuyPrice = source.BuyPrice;
        destination.VendorDailyRent = source.VendorDailyRent;
        destination.VendorWeeklyRent = source.VendorWeeklyRent;
        destination.VendorMonthlyRent = source.VendorMonthlyRent;
        destination.VendorSecurityDeposit = source.VendorSecurityDeposit;
        destination.VendorBuyPrice = source.VendorBuyPrice;
        destination.GstPercent = source.GstPercent;
        destination.IsRentEnabled = source.IsRentEnabled;
        destination.IsBuyEnabled = source.IsBuyEnabled;
        destination.IsActive = source.IsActive;
        destination.EmergencySupport = source.EmergencySupport;
        destination.CreatedOnUtc = source.CreatedOnUtc;
        destination.ModifiedOnUtc = source.ModifiedOnUtc;
        destination.IsDeleted = source.IsDeleted;
        destination.DeletedAt = source.DeletedAt;
        destination.DeletedBy = source.DeletedBy;

        if (source.ChemicalProperty != null)
        {
            if (destination.ChemicalProperty is null)
            {
                destination.ChemicalProperty = new ChemicalProperty
                {
                    Id = source.ChemicalProperty.Id == Guid.Empty ? Guid.NewGuid() : source.ChemicalProperty.Id,
                    ProductId = destination.Id
                };
            }

            destination.ChemicalProperty.CasNumber = source.ChemicalProperty.CasNumber;
            destination.ChemicalProperty.ChemicalFormula = source.ChemicalProperty.ChemicalFormula;
            destination.ChemicalProperty.PurityPercentage = source.ChemicalProperty.PurityPercentage;
            destination.ChemicalProperty.MolecularWeight = source.ChemicalProperty.MolecularWeight;
            destination.ChemicalProperty.BaseUnit = source.ChemicalProperty.BaseUnit;
            destination.ChemicalProperty.SdsDocumentUrl = source.ChemicalProperty.SdsDocumentUrl;
            destination.ChemicalProperty.CoaDocumentUrl = source.ChemicalProperty.CoaDocumentUrl;
        }

        if (source.Variants != null)
        {
            destination.Variants ??= new List<ProductVariant>();
            foreach (var sv in source.Variants)
            {
                var dv = destination.Variants.FirstOrDefault(v => v.Id == sv.Id || (!string.IsNullOrEmpty(v.Sku) && v.Sku == sv.Sku));
                if (dv is null)
                {
                    destination.Variants.Add(new ProductVariant
                    {
                        Id = sv.Id == Guid.Empty ? Guid.NewGuid() : sv.Id,
                        ProductId = destination.Id,
                        Sku = sv.Sku,
                        SizeValue = sv.SizeValue,
                        SizeUnit = sv.SizeUnit,
                        VendorPrice = sv.VendorPrice,
                        BuyPrice = sv.BuyPrice,
                        IsActive = sv.IsActive,
                        CreatedOnUtc = sv.CreatedOnUtc,
                        ModifiedOnUtc = sv.ModifiedOnUtc
                    });
                }
                else
                {
                    dv.Sku = sv.Sku;
                    dv.SizeValue = sv.SizeValue;
                    dv.SizeUnit = sv.SizeUnit;
                    dv.VendorPrice = sv.VendorPrice;
                    dv.BuyPrice = sv.BuyPrice;
                    dv.IsActive = sv.IsActive;
                    dv.ModifiedOnUtc = sv.ModifiedOnUtc;
                }
            }
            var toRemove = destination.Variants
                .Where(dv => !source.Variants.Any(sv => sv.Id == dv.Id || (!string.IsNullOrEmpty(sv.Sku) && sv.Sku == dv.Sku)))
                .ToList();
            foreach (var tr in toRemove)
            {
                destination.Variants.Remove(tr);
            }
        }

        if (source.RentalPricingPlans != null)
        {
            destination.RentalPricingPlans ??= new List<ProductRentalPricingPlan>();
            foreach (var sp in source.RentalPricingPlans)
            {
                var dp = destination.RentalPricingPlans.FirstOrDefault(p => p.Id == sp.Id);
                if (dp is null)
                    {
                        destination.RentalPricingPlans.Add(new ProductRentalPricingPlan
                        {
                            Id = sp.Id == Guid.Empty ? Guid.NewGuid() : sp.Id,
                            ProductId = destination.Id,
                            DurationLabel = sp.DurationLabel,
                            DurationDays = sp.DurationDays,
                            BillingCycles = sp.BillingCycles,
                            NormalPrice = sp.NormalPrice,
                            DiscountType = sp.DiscountType,
                            DiscountValue = sp.DiscountValue,
                            FinalRentalPrice = sp.FinalRentalPrice,
                            IsRecommended = sp.IsRecommended,
                            IsActive = sp.IsActive,
                            SortOrder = sp.SortOrder,
                            RentalDurationMasterId = sp.RentalDurationMasterId,
                            RentalDurationIconId = sp.RentalDurationIconId,
                            IconUrl = sp.IconUrl,
                            IconThumbnailUrl = sp.IconThumbnailUrl,
                            ValueTier = sp.ValueTier,
                            IconName = sp.IconName,
                            CreatedOnUtc = sp.CreatedOnUtc,
                            ModifiedOnUtc = sp.ModifiedOnUtc
                        });
                    }
                    else
                    {
                        dp.DurationLabel = sp.DurationLabel;
                        dp.DurationDays = sp.DurationDays;
                        dp.BillingCycles = sp.BillingCycles;
                        dp.NormalPrice = sp.NormalPrice;
                        dp.DiscountType = sp.DiscountType;
                        dp.DiscountValue = sp.DiscountValue;
                        dp.FinalRentalPrice = sp.FinalRentalPrice;
                        dp.IsRecommended = sp.IsRecommended;
                        dp.IsActive = sp.IsActive;
                        dp.SortOrder = sp.SortOrder;
                        dp.RentalDurationMasterId = sp.RentalDurationMasterId;
                        dp.RentalDurationIconId = sp.RentalDurationIconId;
                        dp.IconUrl = sp.IconUrl;
                        dp.IconThumbnailUrl = sp.IconThumbnailUrl;
                        dp.ValueTier = sp.ValueTier;
                        dp.IconName = sp.IconName;
                        dp.ModifiedOnUtc = sp.ModifiedOnUtc;
                    }
            }
            var plansToRemove = destination.RentalPricingPlans
                .Where(dp => !source.RentalPricingPlans.Any(sp => sp.Id == dp.Id))
                .ToList();
            foreach (var tr in plansToRemove)
            {
                destination.RentalPricingPlans.Remove(tr);
            }
        }
    }
}
