# /// script
# requires-python = ">=3.15"
# dependencies = ["fastapi", "uvicorn", "psycopg[binary]"]
# ///

import time

import psycopg
import uvicorn
from fastapi import FastAPI
from pydantic import BaseModel

DSN = "postgresql://tally:local-lab-only@localhost:55432/tallybell"
RISK_CHECK_SECONDS = 0.05
app = FastAPI(title="Tally & Bell lab")


class Order(BaseModel):
    account_id: str
    symbol: str
    side: str = "buy"
    qty: int
    limit_price: float


@app.post("/orders")
def place_order(order: Order, mode: str = "reserve"):
    cost = round(order.qty * order.limit_price * 100)
    with psycopg.connect(DSN) as conn:
        if mode == "check-then-hold":
            available = conn.execute(
                "SELECT cash_cents - reserved_cents FROM accounts WHERE account_id = %s",
                (order.account_id,)).fetchone()[0]
            time.sleep(RISK_CHECK_SECONDS)
            if available < cost:
                return {"status": "rejected", "reason": "insufficient_buying_power"}
            conn.execute("UPDATE accounts SET reserved_cents = reserved_cents + %s WHERE account_id = %s",
                         (cost, order.account_id))
        else:
            time.sleep(RISK_CHECK_SECONDS)
            held = conn.execute(
                """UPDATE accounts SET reserved_cents = reserved_cents + %s
                   WHERE account_id = %s AND cash_cents - reserved_cents >= %s
                   RETURNING cash_cents - reserved_cents""",
                (cost, order.account_id, cost)).fetchone()
            if held is None:
                return {"status": "rejected", "reason": "insufficient_buying_power"}
        order_id = conn.execute(
            """INSERT INTO orders (account_id, symbol, side, qty, limit_cents, cost_cents, status)
               VALUES (%s, %s, %s, %s, %s, %s, 'accepted') RETURNING order_id""",
            (order.account_id, order.symbol, order.side, order.qty, round(order.limit_price * 100), cost)).fetchone()[0]
        return {"status": "accepted", "order_id": order_id}


@app.get("/accounts/{account_id}")
def account(account_id: str):
    with psycopg.connect(DSN) as conn:
        cash, reserved = conn.execute(
            "SELECT cash_cents, reserved_cents FROM accounts WHERE account_id = %s", (account_id,)).fetchone()
    return {"account_id": account_id, "cash_cents": cash, "reserved_cents": reserved, "available_cents": cash - reserved}


@app.post("/reset")
def reset():
    with psycopg.connect(DSN) as conn:
        conn.execute("DELETE FROM orders")
        conn.execute("UPDATE accounts SET reserved_cents = 0")
    return {"status": "reset"}


if __name__ == "__main__":
    uvicorn.run(app, host="127.0.0.1", port=8001, log_level="warning")
