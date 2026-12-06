# /// script
# requires-python = ">=3.15"
# dependencies = ["psycopg[binary]"]
# ///
"""Build 1: the simple brokerage. One program, one database, one transaction per step.

Run it:  docker compose up -d --wait   (in the capstone folder), then:  uv run brokerage.py
"""
import psycopg

DATABASE = "postgresql://tally:local-lab-only@localhost:55450/simple"

SCHEMA = """
DROP TABLE IF EXISTS ledger, executions, orders, positions, accounts, symbols;
DROP SEQUENCE IF EXISTS order_ids;
CREATE SEQUENCE order_ids START 88201;
CREATE TABLE symbols   (symbol text PRIMARY KEY, status text NOT NULL);
CREATE TABLE accounts  (account_id text PRIMARY KEY, owner text NOT NULL,
                        cash_cents bigint NOT NULL, reserved_cents bigint NOT NULL DEFAULT 0,
                        CHECK (reserved_cents >= 0 AND reserved_cents <= cash_cents));
CREATE TABLE positions (account_id text REFERENCES accounts, symbol text REFERENCES symbols,
                        qty int NOT NULL, reserved_qty int NOT NULL DEFAULT 0,
                        PRIMARY KEY (account_id, symbol), CHECK (reserved_qty >= 0 AND reserved_qty <= qty));
CREATE TABLE orders    (order_id int PRIMARY KEY, account_id text NOT NULL REFERENCES accounts,
                        client_order_id text NOT NULL, side text NOT NULL, symbol text NOT NULL REFERENCES symbols,
                        qty int NOT NULL, limit_cents int NOT NULL, status text NOT NULL,
                        filled_qty int NOT NULL DEFAULT 0, answer text NOT NULL DEFAULT '',
                        UNIQUE (account_id, client_order_id));
CREATE TABLE executions (exec_id text PRIMARY KEY, order_id int NOT NULL REFERENCES orders,
                        qty int NOT NULL, price_cents int NOT NULL);
CREATE TABLE ledger    (entry_id bigserial PRIMARY KEY, txn text NOT NULL, account text NOT NULL,
                        asset text NOT NULL, amount bigint NOT NULL);
INSERT INTO symbols VALUES ('LDLM', 'trading'), ('XNAM', 'trading'), ('KTWK', 'halted');
INSERT INTO accounts (account_id, owner, cash_cents) VALUES ('TB-1001', 'maya', 200000), ('TB-2002', 'leo', 2000000);
INSERT INTO positions (account_id, symbol, qty) VALUES ('TB-1001', 'LDLM', 0), ('TB-2002', 'LDLM', 200);
INSERT INTO ledger (txn, account, asset, amount) VALUES
  ('opening', 'TB-1001', 'CAD', 200000), ('opening', 'street', 'CAD', -200000),
  ('opening', 'TB-2002', 'CAD', 2000000), ('opening', 'street', 'CAD', -2000000),
  ('opening', 'TB-2002', 'LDLM', 200), ('opening', 'street', 'LDLM', -200);
"""

# The order's life, as a table. A move that isn't here is refused (chapter 6).
ALLOWED = {
    "new": {"partially_filled", "filled", "pending_cancel"},
    "partially_filled": {"partially_filled", "filled", "pending_cancel"},
    "pending_cancel": {"pending_cancel", "filled", "cancelled"},
}


def money(cents):
    return f"${cents // 100:,}.{cents % 100:02d}"


def place_order(db, account, client_order_id, side, symbol, qty, limit_cents):
    # ONE transaction: remember the tap, run the checks, and set the money or shares aside.
    # If anything fails, the database undoes all of it.
    with db.transaction():
        # The unique key on (account, client order ID) lets exactly one request claim a tap (chapter 5).
        # Other scenario: check for the row with a SELECT first, and two retries arriving together
        # both see "not there" and both place the order.
        claimed = db.execute(
            """INSERT INTO orders (order_id, account_id, client_order_id, side, symbol, qty, limit_cents, status)
               VALUES (nextval('order_ids'), %s, %s, %s, %s, %s, %s, 'new')
               ON CONFLICT (account_id, client_order_id) DO NOTHING RETURNING order_id""",
            (account, client_order_id, side, symbol, qty, limit_cents)).fetchone()
        if claimed is None:
            answer = db.execute("SELECT answer FROM orders WHERE account_id = %s AND client_order_id = %s",
                                (account, client_order_id)).fetchone()[0]
            return answer + " (the same order, nothing new placed)"
        order_id = claimed[0]

        # Cheap checks first, the ones that set things aside last (chapter 3).
        status = db.execute("SELECT status FROM symbols WHERE symbol = %s", (symbol,)).fetchone()[0]
        if status != "trading":
            return reject(db, order_id, f"{symbol} is {status}")

        if side == "buy":
            # Check and hold in one statement. The WHERE clause is the check (chapter 4).
            # Other scenario: read the balance, decide, then update, and two orders spend the same money.
            cost = qty * limit_cents
            held = db.execute(
                """UPDATE accounts SET reserved_cents = reserved_cents + %s
                   WHERE account_id = %s AND cash_cents - reserved_cents >= %s RETURNING account_id""",
                (cost, account, cost)).fetchone()
            if held is None:
                free = db.execute("SELECT cash_cents - reserved_cents FROM accounts WHERE account_id = %s",
                                  (account,)).fetchone()[0]
                return reject(db, order_id, f"insufficient buying power ({money(free)} available)")
            answer = f"accepted TB-{order_id}, {money(cost)} held"
        else:
            held = db.execute(
                """UPDATE positions SET reserved_qty = reserved_qty + %s
                   WHERE account_id = %s AND symbol = %s AND qty - reserved_qty >= %s RETURNING account_id""",
                (qty, account, symbol, qty)).fetchone()
            if held is None:
                return reject(db, order_id, f"not enough {symbol} to sell")
            answer = f"accepted TB-{order_id}, {qty} {symbol} held"
        db.execute("UPDATE orders SET answer = %s WHERE order_id = %s", (answer, order_id))
        return answer


def reject(db, order_id, reason):
    # The rejected order is kept, with its reason, so a retry of the same tap gets the same answer.
    answer = f"rejected: {reason}"
    db.execute("UPDATE orders SET status = 'rejected', answer = %s WHERE order_id = %s", (answer, order_id))
    return answer


def request_cancel(db, order_id):
    # A cancel is a request. Nothing is released until the exchange answers (chapter 7).
    with db.transaction():
        status = db.execute("SELECT status FROM orders WHERE order_id = %s FOR UPDATE", (order_id,)).fetchone()[0]
        if "pending_cancel" not in ALLOWED.get(status, ()):
            return f"TB-{order_id} is {status}, nothing to cancel"
        db.execute("UPDATE orders SET status = 'pending_cancel' WHERE order_id = %s", (order_id,))
        return f"TB-{order_id} pending_cancel, everything still held"


def on_report(db, exec_id, order_id, kind, qty=0, price_cents=0):
    # ONE transaction for each report from the exchange: the order's state, the position, the cash,
    # the hold and the ledger all change together or not at all.
    with db.transaction():
        # Each report is applied once. The exchange resends after a reconnect (chapter 6).
        fresh = db.execute(
            "INSERT INTO executions VALUES (%s, %s, %s, %s) ON CONFLICT (exec_id) DO NOTHING RETURNING exec_id",
            (exec_id, order_id, qty, price_cents)).fetchone()
        if fresh is None:
            return f"{exec_id} already applied, ignored"
        account, side, symbol, total, limit_cents, status, filled = db.execute(
            """SELECT account_id, side, symbol, qty, limit_cents, status, filled_qty
               FROM orders WHERE order_id = %s FOR UPDATE""", (order_id,)).fetchone()

        if kind == "cancelled":
            target, open_qty = "cancelled", total - filled
        else:
            target, open_qty = ("filled" if filled + qty == total else
                                "pending_cancel" if status == "pending_cancel" else "partially_filled"), 0
        if target not in ALLOWED.get(status, ()):
            raise RuntimeError(f"TB-{order_id}: {status} -> {target} is not allowed")

        if kind == "cancelled":
            release(db, account, side, symbol, open_qty, limit_cents)
            db.execute("UPDATE orders SET status = 'cancelled' WHERE order_id = %s", (order_id,))
            return f"TB-{order_id} cancelled, {open_qty} released"

        sign = 1 if side == "buy" else -1
        value = qty * price_cents
        # Release the hold for the part that filled, then move the real amounts.
        release(db, account, side, symbol, qty, limit_cents)
        db.execute("UPDATE accounts SET cash_cents = cash_cents - %s WHERE account_id = %s", (sign * value, account))
        db.execute("INSERT INTO positions (account_id, symbol, qty) VALUES (%s, %s, 0) ON CONFLICT DO NOTHING",
                   (account, symbol))
        db.execute("UPDATE positions SET qty = qty + %s WHERE account_id = %s AND symbol = %s",
                   (sign * qty, account, symbol))
        # Double entry: what the customer gets, the street gives, in each asset (chapters 12 and 13).
        db.execute(
            "INSERT INTO ledger (txn, account, asset, amount) VALUES (%s,%s,%s,%s), (%s,%s,%s,%s), (%s,%s,%s,%s), (%s,%s,%s,%s)",
            (exec_id, account, symbol, sign * qty, exec_id, "street", symbol, -sign * qty,
             exec_id, account, "CAD", -sign * value, exec_id, "street", "CAD", sign * value))
        db.execute("UPDATE orders SET status = %s, filled_qty = filled_qty + %s WHERE order_id = %s",
                   (target, qty, order_id))
        return f"TB-{order_id} {target}, {filled + qty} of {total} at {money(price_cents)}"


def release(db, account, side, symbol, qty, limit_cents):
    if side == "buy":
        db.execute("UPDATE accounts SET reserved_cents = reserved_cents - %s WHERE account_id = %s",
                   (qty * limit_cents, account))
    else:
        db.execute("UPDATE positions SET reserved_qty = reserved_qty - %s WHERE account_id = %s AND symbol = %s",
                   (qty, account, symbol))


# Order numbers skip one: the retried tap used up a sequence value before the unique key turned it away.
# Gaps in an ID sequence are normal. Never treat them as missing orders.
# What the exchange says happened today. At the close we compare our books with it (chapter 29).
EXCHANGE_RECORD = [("E-1", 88201, 25, 4105), ("E-2", 88201, 15, 4120), ("E-3", 88205, 100, 4200)]


def the_day(db):
    say = lambda what, result: print(f"  {what:<44} -> {result}")
    print("orders")
    say("maya buys 40 LDLM at $41.20", place_order(db, "TB-1001", "maya-ph-0001", "buy", "LDLM", 40, 4120))
    say("her app retries the same tap", place_order(db, "TB-1001", "maya-ph-0001", "buy", "LDLM", 40, 4120))
    say("maya's plan buys 19 XNAM at $52.40", place_order(db, "TB-1001", "maya-plan-0301", "buy", "XNAM", 19, 5240))
    say("leo buys 100 KTWK at $18.90", place_order(db, "TB-2002", "leo-ph-0001", "buy", "KTWK", 100, 1890))
    say("leo sells 150 LDLM at $42.00", place_order(db, "TB-2002", "leo-ph-0002", "sell", "LDLM", 150, 4200))

    print("\nreports from the exchange")
    say("E-1: 25 of maya's fill at $41.05", on_report(db, "E-1", 88201, "trade", 25, 4105))
    say("E-1 again, after a reconnect", on_report(db, "E-1", 88201, "trade", 25, 4105))
    say("E-2: the other 15 fill at $41.20", on_report(db, "E-2", 88201, "trade", 15, 4120))
    say("E-3: 100 of leo's fill at $42.00", on_report(db, "E-3", 88205, "trade", 100, 4200))
    say("leo taps cancel", request_cancel(db, 88205))
    say("E-4: the exchange cancels the rest", on_report(db, "E-4", 88205, "cancelled"))

    print("\nat the close")
    for account, owner, cash, reserved in db.execute(
            "SELECT account_id, owner, cash_cents, reserved_cents FROM accounts ORDER BY account_id").fetchall():
        shares = db.execute("SELECT qty FROM positions WHERE account_id = %s AND symbol = 'LDLM'", (account,)).fetchone()[0]
        print(f"  {account} {owner:<5} cash {money(cash):>10}   held {money(reserved)}   LDLM {shares}")
    orders = db.execute("SELECT order_id, status, filled_qty, qty FROM orders ORDER BY order_id").fetchall()
    print("  orders        " + ", ".join(f"TB-{o} {s} {f}/{q}" for o, s, f, q in orders))

    off = db.execute("SELECT count(*) FROM (SELECT asset FROM ledger GROUP BY asset HAVING sum(amount) <> 0) x").fetchone()[0]
    drift = db.execute(
        """SELECT count(*) FROM accounts a WHERE a.cash_cents <>
           (SELECT sum(amount) FROM ledger l WHERE l.account = a.account_id AND l.asset = 'CAD')""").fetchone()[0]
    print(f"  ledger        {db.execute('SELECT count(*) FROM ledger').fetchone()[0]} entries, "
          f"assets that don't add to zero: {off}, cash balances that differ from the ledger: {drift}")
    ours = {(e, o, q, p) for e, o, q, p in db.execute(
        "SELECT exec_id, order_id, qty, price_cents FROM executions WHERE qty > 0").fetchall()}
    print(f"  reconciliation {len(EXCHANGE_RECORD)} trades at the exchange, {len(ours)} in our books, "
          f"breaks: {len(ours ^ set(EXCHANGE_RECORD))}")


if __name__ == "__main__":
    with psycopg.connect(DATABASE, autocommit=True) as db:
        db.execute(SCHEMA)
        the_day(db)
