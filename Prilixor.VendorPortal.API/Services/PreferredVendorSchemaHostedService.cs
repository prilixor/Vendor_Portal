using Microsoft.EntityFrameworkCore;
using Prilixor.VendorPortal.Infrastructure.Persistence;

namespace Prilixor.VendorPortal.API.Services;

/// <summary>
/// Adds the optional admin-chosen vendor column used to offer that vendor first.
/// </summary>
public sealed class PreferredVendorSchemaHostedService(
    IServiceScopeFactory scopeFactory,
    ILogger<PreferredVendorSchemaHostedService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var customers = scope.ServiceProvider.GetRequiredService<CustomerPortalDbContext>();
            await customers.Database.ExecuteSqlRawAsync(
                """
                ALTER TABLE IF EXISTS public.customer_rental_orders
                    ADD COLUMN IF NOT EXISTS preferred_vendor_id uuid NULL;
                CREATE INDEX IF NOT EXISTS ix_customer_rental_orders_preferred_vendor_id
                    ON public.customer_rental_orders(preferred_vendor_id)
                    WHERE preferred_vendor_id IS NOT NULL;
                """,
                cancellationToken);

            logger.LogInformation("Ensured customer order preferred vendor column exists.");
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Could not add preferred vendor column. Apply Migrations/100_preferred_vendor_customer.sql.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
