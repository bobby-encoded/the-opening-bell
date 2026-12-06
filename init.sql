-- Tally & Bell lab schema (grows chapter by chapter)
CREATE TABLE accounts (
    account_id     text PRIMARY KEY,
    owner          text NOT NULL,
    type           text NOT NULL,            -- cash | margin | tax_free
    cash_cents     bigint NOT NULL,
    reserved_cents bigint NOT NULL DEFAULT 0 -- held for open buy orders (ch 4)
);

CREATE TABLE orders (
    order_id    bigserial PRIMARY KEY,
    account_id  text NOT NULL REFERENCES accounts,
    symbol      text NOT NULL,
    side        text NOT NULL,
    qty         int NOT NULL,
    limit_cents bigint NOT NULL,
    cost_cents  bigint NOT NULL,
    status      text NOT NULL,
    created_at  timestamptz NOT NULL DEFAULT now()
);

INSERT INTO accounts (account_id, owner, type, cash_cents) VALUES
    ('TB-1001', 'maya', 'cash',     200000),
    ('TB-1002', 'maya', 'tax_free',  50000),
    ('TB-2002', 'leo',  'margin',  1500000);
