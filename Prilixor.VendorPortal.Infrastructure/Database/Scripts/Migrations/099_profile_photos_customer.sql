-- Optional profile photo stored as an S3/local file reference.
-- Execution: psql -d customer_portal_db -f 099_profile_photos_customer.sql

\c customer_portal_db

ALTER TABLE IF EXISTS public.customers
    ADD COLUMN IF NOT EXISTS profile_photo_url text NULL;
