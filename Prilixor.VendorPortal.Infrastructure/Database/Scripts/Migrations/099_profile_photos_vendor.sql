-- Optional profile photo stored as an S3/local file reference.
-- Execution: psql -d vendor_portal_db -f 099_profile_photos_vendor.sql

\c vendor_portal_db

ALTER TABLE IF EXISTS public.vendors
    ADD COLUMN IF NOT EXISTS profile_photo_url text NULL;
