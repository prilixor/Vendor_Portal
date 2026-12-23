-- Apply on customer_portal_db: optional admin-chosen vendor for dispatch.
ALTER TABLE IF EXISTS public.customer_rental_orders
    ADD COLUMN IF NOT EXISTS preferred_vendor_id uuid NULL;

CREATE INDEX IF NOT EXISTS ix_customer_rental_orders_preferred_vendor_id
    ON public.customer_rental_orders(preferred_vendor_id)
    WHERE preferred_vendor_id IS NOT NULL;
