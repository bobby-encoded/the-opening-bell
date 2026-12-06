"""A stand-in for the exchange. It is the outside world: this build doesn't own it and can't see inside it.

It reads orders from one queue for each partition and publishes reports. Orders that arrive before the
opening bell rest until it rings. It also misbehaves on purpose, the way a real venue does: it sends one
report twice, and one report about an order nobody here placed.

  app/venue.py    resting orders, the bell, and the queue reader
  app/script.py   what happens to each order
  app/broker.py   the names it uses on the message broker

Run it alone:  uv run uvicorn app.main:app --port 55463
"""
from contextlib import asynccontextmanager

from fastapi import FastAPI

from app import venue


@asynccontextmanager
async def lifespan(app):
    venue.start()
    yield


app = FastAPI(title="exchange-sim", lifespan=lifespan)


@app.get("/health")
def health():
    return {"status": "ok"}


@app.post("/admin/reset")
def reset():
    venue.reset()
    return {"reset": True}


@app.post("/bell")
def bell():
    return {"open": True, "filled_from_resting": venue.ring_the_bell()}


@app.get("/record")
def record():
    return {"trades": venue.state["record"], "resting": len(venue.state["resting"])}
