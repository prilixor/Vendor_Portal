using Microsoft.EntityFrameworkCore;
using Prilixor.VendorPortal.Infrastructure.Persistence;

namespace Prilixor.VendorPortal.API.Services;

/// <summary>
/// Phone-only signup writes a null email. Older customer databases still have
/// customers.email NOT NULL, which surfaces as a generic 500 on register.
/// </summary>
public sealed class CustomerEmailNullableSchemaHostedService(
    IServiceScopeFactory scopeFactory,
    ILogger<CustomerEmailNullableSchemaHostedService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CustomerPortalDbContext>();
            await db.Database.ExecuteSqlRawAsync(
                """
                ALTER TABLE IF EXISTS public.customers
                    ALTER COLUMN email DROP NOT NULL;
                """,
                cancellationToken);
            logger.LogInformation("Ensured customers.email allows phone-only registration.");
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Could not make customers.email nullable. Apply Migrations/097_customer_email_nullable.sql on customer_portal_db.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
