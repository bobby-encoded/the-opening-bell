"""The order service. It owns orders, holds and buying power, and talks to the exchange through the broker.

  app/order_desk.py    place and cancel: one transaction each, with the outgoing message in an outbox
  app/outbox_relay.py  the relay that publishes the outbox
  app/reports.py       this service's queue of reports from the exchange
  app/broker.py        the names it uses on the message broker
  app/db.py            its own database

Run it alone:  uv run uvicorn app.main:app --port 55461
"""
from contextlib import asynccontextmanager

from fastapi import FastAPI

from app import broker, outbox_relay, reports
from app.db import SCHEMA, connect
from app.order_desk import router as order_desk


@asynccontextmanager
async def lifespan(app):
    with connect() as db:
        # Create the tables on the first start only. A restart must find everything it had saved.
        if db.execute("SELECT to_regclass('orders')").fetchone()[0] is None:
            db.execute(SCHEMA)
    outbox_relay.start()
    reports.start()
    yield


app = FastAPI(title="orders", lifespan=lifespan)
app.include_router(order_desk)


@app.get("/health")
def health():
    return {"status": "ok"}


@app.post("/admin/reset")
def reset():
    with connect() as db:
        db.execute(SCHEMA)
    broker.purge()
    return {"reset": True}


@app.get("/close")
def close():
    with connect() as db:
        accounts = [{"account": a, "owner": o, "cash_cents": c, "reserved_cents": r,
                     "ldlm": db.execute("SELECT qty FROM positions WHERE account_id = %s AND symbol = 'LDLM'",
                                        (a,)).fetchone()[0]}
                    for a, o, c, r in db.execute(
                        "SELECT account_id, owner, cash_cents, reserved_cents FROM accounts ORDER BY account_id").fetchall()]
        orders = [f"TB-{o} {s} {f}/{q}" for o, s, f, q in db.execute(
            "SELECT order_id, status, filled_qty, qty FROM orders ORDER BY order_id").fetchall()]
        trades = db.execute("SELECT count(*) FROM inbox").fetchone()[0]
        unpublished = db.execute("SELECT count(*) FROM outbox WHERE published_at IS NULL").fetchone()[0]
        sent = db.execute("SELECT count(*) FROM outbox").fetchone()[0]
    try:
        dead_letters = broker.dead_letter_count()
    except Exception:
        # The broker is unreachable. This service still answers from its own database.
        dead_letters = None
    return {"accounts": accounts, "orders": orders, "reports_applied": trades, "outbox_sent": sent,
            "outbox_waiting": unpublished, "dead_letters": dead_letters}
