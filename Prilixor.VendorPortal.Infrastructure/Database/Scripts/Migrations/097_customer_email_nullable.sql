-- Phone-only customer registration stores email as NULL.
-- Live still has customers.email NOT NULL, so signup without an email
-- fails with a 500 instead of creating the account.
-- Execution: psql -d customer_portal_db -f 097_customer_email_nullable.sql

\c customer_portal_db

ALTER TABLE IF EXISTS public.customers
    ALTER COLUMN email DROP NOT NULL;
