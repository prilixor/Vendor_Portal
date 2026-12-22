using Microsoft.EntityFrameworkCore;
using Prilixor.VendorPortal.Infrastructure.Persistence;

namespace Prilixor.VendorPortal.API.Services;

/// <summary>
/// Adds optional profile photo columns on customer and vendor accounts.
/// </summary>
public sealed class ProfilePhotoSchemaHostedService(
    IServiceScopeFactory scopeFactory,
    ILogger<ProfilePhotoSchemaHostedService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var customers = scope.ServiceProvider.GetRequiredService<CustomerPortalDbContext>();
            await customers.Database.ExecuteSqlRawAsync(
                """
                ALTER TABLE IF EXISTS public.customers
                    ADD COLUMN IF NOT EXISTS profile_photo_url text NULL;
                """,
                cancellationToken);

            var vendors = scope.ServiceProvider.GetRequiredService<VendorPortalDbContext>();
            await vendors.Database.ExecuteSqlRawAsync(
                """
                ALTER TABLE IF EXISTS public.vendors
                    ADD COLUMN IF NOT EXISTS profile_photo_url text NULL;
                """,
                cancellationToken);

            logger.LogInformation("Ensured customer and vendor profile photo columns exist.");
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Could not add profile photo columns. Apply Migrations/099_profile_photos_customer.sql and 099_profile_photos_vendor.sql.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
