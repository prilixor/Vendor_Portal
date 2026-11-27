-- One-time stock repair after unpaid drafts were cancelled - VENDOR portal database.
-- Target database: vendor_portal_db
-- Execution: psql -d vendor_portal_db -f 095_repair_stock_after_unpaid_cancel_vendor.sql
-- Safe to run more than once: every change is guarded by the exact values seen before the repair.
--
-- Background: on 2026-11-27 the first run of the unpaid-order cleanup cancelled old drafts and gave
-- stock "back" that these drafts had never reserved. Stock is only reserved when a vendor accepts a
-- paid order. Two products were changed:
--   1) Listing 019fc6fe-c3ee-74f8-a30c-ac3a92711...  (order CRT-20261030-211630)
--      The cancel moved 1 unit from reserved to available (48/5 became 49/4).
--   2) Listing 019fdab8-fb04-74ee-85d0-0a1d2162e...  (orders CRT-20261029-945923, CRT-20261029-993875)
--      This listing has no inventory row, so each cancel added 1 to the listing's own available
--      figure (5 became 7).
-- The code is fixed so unpaid drafts no longer touch stock.

BEGIN;

-- 1) Undo the shift on listing 019fc6fe...: available 49 -> 48, reserved 4 -> 5 (total stays 59).
--    Only runs if the row still has exactly the values seen after the bug.
WITH fixed AS (
    UPDATE public.vendor_inventory i
    SET available_quantity = i.available_quantity - 1,
        reserved_quantity  = i.reserved_quantity + 1,
        updated_at         = now()
    WHERE i.vendor_product_listing_id::text LIKE '019fc6fe-c3ee-74f8-a30c%'
      AND i.total_quantity     = 59
      AND i.available_quantity = 49
      AND i.reserved_quantity  = 4
      AND i.rented_quantity    = 6
      AND i.blocked_quantity   = 0
    RETURNING i.id
)
INSERT INTO public.vendor_inventory_movements (vendor_inventory_id, movement_type, quantity, reference_type, notes, event_at)
SELECT f.id, 'corrected', 1, 'customer_rental_order',
       'Stock repair: unpaid draft CRT-20261030-211630 wrongly released a reservation (available 49->48, reserved 4->5).',
       now()
FROM fixed f;

-- 2) Listing 019fdab8... has no inventory row: remove the 2 units wrongly added to its available figure.
--    Only runs if it still reads 7 and was last changed by the cleanup (13:10 UTC).
UPDATE public.vendor_product_listings l
SET available_quantity = l.available_quantity - 2,
    updated_at         = now()
WHERE l.id::text LIKE '019fdab8-fb04-74ee-85d0%'
  AND l.available_quantity = 7
  AND l.updated_at >= '2026-11-27 13:10:00+00'
  AND l.updated_at <  '2026-11-27 13:11:00+00';

-- Check the result (expect 48 / 5 / 6 and a listing figure of 5).
SELECT i.available_quantity, i.reserved_quantity, i.rented_quantity, i.total_quantity
FROM public.vendor_inventory i
WHERE i.vendor_product_listing_id::text LIKE '019fc6fe-c3ee-74f8-a30c%';

SELECT l.available_quantity AS listing_available
FROM public.vendor_product_listings l
WHERE l.id::text LIKE '019fdab8-fb04-74ee-85d0%';

COMMIT;
