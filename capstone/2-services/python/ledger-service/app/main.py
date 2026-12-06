"""The ledger service. It owns the record of money and shares: a double-entry ledger fed by exchange reports.

  app/reports.py    its queue of reports, and how a trade becomes four entries
  app/broker.py     the names it uses on the message broker
  app/db.py         its own database

Run it alone:  uv run uvicorn app.main:app --port 55462
"""
from contextlib import asynccontextmanager

from fastapi import FastAPI

from app import broker, reports
from app.db import SCHEMA, connect


@asynccontextmanager
async def lifespan(app):
    with connect() as db:
        # Create the tables on the first start only. A restart must find everything it had saved.
        if db.execute("SELECT to_regclass('ledger')").fetchone()[0] is None:
            db.execute(SCHEMA)
    reports.start()
    yield


app = FastAPI(title="ledger", lifespan=lifespan)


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
        entries = db.execute("SELECT count(*) FROM ledger").fetchone()[0]
        off = db.execute(
            "SELECT count(*) FROM (SELECT asset FROM ledger GROUP BY asset HAVING sum(amount) <> 0) x").fetchone()[0]
        cash = {a: c for a, c in db.execute(
            "SELECT account, sum(amount)::bigint FROM ledger WHERE asset = 'CAD' AND account <> 'street' GROUP BY account").fetchall()}
        trades = [e for (e,) in db.execute("SELECT exec_id FROM inbox ORDER BY exec_id").fetchall()]
    return {"entries": entries, "assets_off": off, "cash_cents": cash, "trades_posted": len(trades), "trades": trades,
            "dead_letters": broker.dead_letter_count()}
