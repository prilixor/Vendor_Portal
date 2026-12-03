-- AblePay result columns on the Admin checkout session.
-- The customer still pays the Admin account. Razorpay columns are unchanged.
-- Execution: psql -d customer_portal_db -f 096_ablepay_checkout_sessions.sql

\c customer_portal_db

ALTER TABLE public.customer_checkout_sessions
    ADD COLUMN IF NOT EXISTS payment_provider varchar(20) NOT NULL DEFAULT 'razorpay';

ALTER TABLE public.customer_checkout_sessions
    ADD COLUMN IF NOT EXISTS ablepay_order_id varchar(30) NULL;

ALTER TABLE public.customer_checkout_sessions
    ADD COLUMN IF NOT EXISTS ablepay_transaction_id varchar(40) NULL;

ALTER TABLE public.customer_checkout_sessions
    ADD COLUMN IF NOT EXISTS ablepay_payment_mode varchar(40) NULL;

ALTER TABLE public.customer_checkout_sessions
    ADD COLUMN IF NOT EXISTS ablepay_payment_channel varchar(40) NULL;

ALTER TABLE public.customer_checkout_sessions
    ADD COLUMN IF NOT EXISTS ablepay_response_code varchar(10) NULL;

ALTER TABLE public.customer_checkout_sessions
    ADD COLUMN IF NOT EXISTS ablepay_response_message varchar(255) NULL;

CREATE UNIQUE INDEX IF NOT EXISTS ux_customer_checkout_sessions_ablepay_order
    ON public.customer_checkout_sessions(ablepay_order_id)
    WHERE ablepay_order_id IS NOT NULL AND is_deleted = false;
