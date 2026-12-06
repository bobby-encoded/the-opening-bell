# /// script
# requires-python = ">=3.15"
# dependencies = ["fastapi", "uvicorn", "psycopg[binary]"]
# ///

import os
import pathlib
import time
from contextlib import asynccontextmanager

import psycopg
import uvicorn
from fastapi import FastAPI
from fastapi.responses import JSONResponse
from pydantic import BaseModel

DSN = os.environ.get("TB_DSN", "postgresql://tally:local-lab-only@localhost:55432/tallybell")
WORK_SECONDS = 0.5


@asynccontextmanager
async def lifespan(_):
    with psycopg.connect(DSN) as conn:
        conn.execute(pathlib.Path(__file__).with_name("lab.sql").read_text())
    yield

app = FastAPI(title="Tally & Bell lab, chapter 5", lifespan=lifespan)


class Order(BaseModel):
    account_id: str
    client_order_id: str | None = None
    symbol: str
    side: str = "buy"
    qty: int
    limit_price: float


def describe(o):
    return f"{o.side} {o.qty} {o.symbol} @ {o.limit_price:.2f}"


@app.post("/orders")
def place_order(order: Order, mode: str = "key"):
    with psycopg.connect(DSN, autocommit=True) as conn:
        if mode == "no-key":
            time.sleep(WORK_SECONDS)
            order_id = conn.execute(
                "INSERT INTO ch05_orders (account_id, details, status) VALUES (%s, %s, 'accepted') RETURNING order_id",
                (order.account_id, describe(order))).fetchone()[0]
            return {"status": "accepted", "order_id": order_id}

        claimed = conn.execute(
            """INSERT INTO ch05_orders (account_id, client_order_id, details, status)
               VALUES (%s, %s, %s, 'pending')
               ON CONFLICT (account_id, client_order_id) DO NOTHING
               RETURNING order_id""",
            (order.account_id, order.client_order_id, describe(order))).fetchone()
        if claimed:
            time.sleep(WORK_SECONDS)
            conn.execute("UPDATE ch05_orders SET status = 'accepted' WHERE order_id = %s", (claimed[0],))
            return {"status": "accepted", "order_id": claimed[0]}

        for _ in range(40):
            order_id, details, status = conn.execute(
                "SELECT order_id, details, status FROM ch05_orders WHERE account_id = %s AND client_order_id = %s",
                (order.account_id, order.client_order_id)).fetchone()
            if details != describe(order):
                return JSONResponse({"status": "rejected", "reason": "client_order_id_reused"}, status_code=422)
            if status != "pending":
                return {"status": status, "order_id": order_id, "repeat": True}
            time.sleep(0.05)
        return JSONResponse({"status": "pending", "order_id": order_id}, status_code=202)


@app.get("/orders/count")
def count():
    with psycopg.connect(DSN) as conn:
        return {"orders": conn.execute("SELECT count(*) FROM ch05_orders").fetchone()[0]}


@app.post("/reset")
def reset():
    with psycopg.connect(DSN) as conn:
        conn.execute("TRUNCATE ch05_orders RESTART IDENTITY")
    return {"status": "reset"}


if __name__ == "__main__":
    uvicorn.run(app, host="127.0.0.1", port=8105, log_level="warning")
