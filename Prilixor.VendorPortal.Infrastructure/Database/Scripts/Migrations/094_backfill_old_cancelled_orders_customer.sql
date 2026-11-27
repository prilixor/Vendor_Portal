-- Label old cancelled orders that have no cancel reason yet - CUSTOMER portal database.
-- Target database: customer_portal_db
-- Execution: psql -d customer_portal_db -f 094_backfill_old_cancelled_orders_customer.sql
-- Safe to run more than once.
--
-- Orders cancelled before checkout sessions and refund reviews existed have neither a session nor
-- a refund row. In that old flow the only way to cancel an order was the customer's own Cancel
-- button, so they are recorded as "cancelled by the customer".
-- Orders that DO have a session or a refund row are left alone (they need a closer look).

BEGIN;

-- Preview: how many rows will change.
SELECT count(*) AS orders_to_label
FROM public.customer_rental_orders o
WHERE lower(o.status) IN ('cancelled', 'canceled')
  AND o.cancelled_by IS NULL
  AND o.checkout_session_id IS NULL
  AND NOT EXISTS (
        SELECT 1 FROM public.customer_order_cancellation_refunds r
        WHERE r.customer_rental_order_id = o.id);

UPDATE public.customer_rental_orders o
SET cancelled_by  = 'customer',
    cancel_reason = 'customer_request',
    cancelled_at  = COALESCE(o.updated_at, o.created_at)
WHERE lower(o.status) IN ('cancelled', 'canceled')
  AND o.cancelled_by IS NULL
  AND o.checkout_session_id IS NULL
  AND NOT EXISTS (
        SELECT 1 FROM public.customer_order_cancellation_refunds r
        WHERE r.customer_rental_order_id = o.id);

COMMIT;
