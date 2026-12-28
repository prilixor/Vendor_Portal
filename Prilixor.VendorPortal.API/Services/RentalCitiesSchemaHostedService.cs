using Microsoft.EntityFrameworkCore;
using Prilixor.VendorPortal.Application.Abstractions;
using Prilixor.VendorPortal.Infrastructure.Persistence;

namespace Prilixor.VendorPortal.API.Services;

/// <summary>
/// Creates the rental-city tables and seeds the original Gujarat cities
/// the first time the API starts against a database that does not have them yet.
/// </summary>
public sealed class RentalCitiesSchemaHostedService(
    IServiceScopeFactory scopeFactory,
    ILogger<RentalCitiesSchemaHostedService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<CommonPortalDbContext>();
            await db.Database.ExecuteSqlRawAsync(
                """
                CREATE TABLE IF NOT EXISTS public.website_rental_settings (
                    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
                    is_enabled boolean NOT NULL DEFAULT true,
                    created_at timestamptz NOT NULL DEFAULT now(),
                    updated_at timestamptz NOT NULL DEFAULT now(),
                    is_deleted boolean NOT NULL DEFAULT false
                );

                CREATE TABLE IF NOT EXISTS public.website_rental_cities (
                    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
                    slug varchar(80) NOT NULL,
                    name varchar(80) NOT NULL,
                    note text NOT NULL,
                    sort_order int NOT NULL DEFAULT 0,
                    is_published boolean NOT NULL DEFAULT true,
                    created_at timestamptz NOT NULL DEFAULT now(),
                    updated_at timestamptz NOT NULL DEFAULT now(),
                    is_deleted boolean NOT NULL DEFAULT false
                );

                CREATE UNIQUE INDEX IF NOT EXISTS ux_website_rental_cities_slug
                    ON public.website_rental_cities (slug)
                    WHERE is_deleted = false;

                CREATE INDEX IF NOT EXISTS ix_website_rental_cities_sort
                    ON public.website_rental_cities (sort_order)
                    WHERE is_deleted = false;
                """,
                cancellationToken);

            var repository = scope.ServiceProvider.GetRequiredService<IWebsiteContentRepository>();
            await repository.EnsureRentalCitiesAsync(cancellationToken);
            logger.LogInformation("Ensured rental city pages are stored for the admin website content screen.");
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex,
                "Could not prepare rental city pages. Apply Migrations/098_website_rental_cities.sql on common_portal_db.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
