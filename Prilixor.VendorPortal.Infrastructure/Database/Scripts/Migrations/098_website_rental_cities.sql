-- ----------------------------------------------------
-- Migration: 098_website_rental_cities.sql
-- Target Database: common_portal_db
-- Description: Admin-managed SEO rental city pages
-- Execution: psql -d common_portal_db -f 098_website_rental_cities.sql
-- ----------------------------------------------------

\c common_portal_db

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

INSERT INTO public.website_rental_settings (is_enabled)
SELECT true
WHERE NOT EXISTS (
    SELECT 1 FROM public.website_rental_settings WHERE is_deleted = false
);

INSERT INTO public.website_rental_cities (slug, name, note, sort_order, is_published)
SELECT seed.slug, seed.name, seed.note, seed.sort_order, true
FROM (
    VALUES
        ('ahmedabad', 'Ahmedabad', 'Home care and hospital discharge across Ahmedabad, including Ambli and Bopal.', 1),
        ('gandhinagar', 'Gandhinagar', 'Equipment for home recovery and clinics in Gandhinagar.', 2),
        ('vadodara', 'Vadodara', 'Rental equipment for patients and hospitals in Vadodara.', 3),
        ('bhavnagar', 'Bhavnagar', 'Home-care equipment for families in Bhavnagar.', 4),
        ('rajkot', 'Rajkot', 'Medical equipment rental for families and clinics in Rajkot.', 5),
        ('surat', 'Surat', 'Medical equipment rental for homes and clinics in Surat.', 6),
        ('jamnagar', 'Jamnagar', 'Rental equipment for recovery at home in Jamnagar.', 7),
        ('junagadh', 'Junagadh', 'Hospital beds, wheelchairs, and oxygen machines for Junagadh.', 8)
) AS seed(slug, name, note, sort_order)
WHERE NOT EXISTS (SELECT 1 FROM public.website_rental_cities);

-- The API connects as "blinksmed" in production, but this script is run as postgres.
-- Without this grant the API fails with "permission denied for table website_rental_settings".
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'blinksmed') THEN
        GRANT SELECT, INSERT, UPDATE, DELETE ON public.website_rental_settings TO blinksmed;
        GRANT SELECT, INSERT, UPDATE, DELETE ON public.website_rental_cities TO blinksmed;
    END IF;
END
$$;
