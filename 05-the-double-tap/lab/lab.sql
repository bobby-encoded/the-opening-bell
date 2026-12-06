-- Chapter 5 lab: orders with a client order ID. Applied by the API at startup; the shared init.sql is untouched.
CREATE TABLE IF NOT EXISTS ch05_orders (
    order_id        bigserial PRIMARY KEY,
    account_id      text NOT NULL,
    client_order_id text,                     -- NULL in mode=no-key
    details         text NOT NULL,            -- side, qty, symbol, limit: to spot a reused key
    status          text NOT NULL,            -- pending while the checks run, then accepted
    created_at      timestamptz NOT NULL DEFAULT now(),
    UNIQUE (account_id, client_order_id)      -- the fix: one order per key, per account
);
