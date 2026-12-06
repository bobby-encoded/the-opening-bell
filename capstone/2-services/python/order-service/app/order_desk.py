"""Placing and cancelling orders. Each is one database transaction that also writes the message to send."""
import json

from fastapi import APIRouter
from pydantic import BaseModel

from app import broker
from app.db import connect, money

router = APIRouter()

# The order's life, as a table. A move that isn't here is refused (chapter 6).
ALLOWED = {
    "new": {"partially_filled", "filled", "pending_cancel"},
    "partially_filled": {"partially_filled", "filled", "pending_cancel"},
    "pending_cancel": {"pending_cancel", "filled", "cancelled"},
}


class NewOrder(BaseModel):
    account: str
    client_order_id: str
    side: str
    symbol: str
    qty: int
    limit_cents: int


def send_later(db, account, message):
    # The message goes into the outbox in the SAME transaction as the order. Either both are saved or
    # neither is. A relay publishes it afterwards (app/outbox_relay.py).
    # Other scenario: publish to the broker here, inside the transaction, and a rollback after the
    # publish leaves the exchange with an order this service has no record of.
    db.execute("INSERT INTO outbox (partition, body) VALUES (%s, %s)",
               (broker.partition_of(account), json.dumps(message)))


def reject(db, order_id, reason):
    answer = f"rejected: {reason}"
    db.execute("UPDATE orders SET status = 'rejected', answer = %s WHERE order_id = %s", (answer, order_id))
    return answer


@router.post("/orders")
def place_order(order: NewOrder):
    with connect() as db, db.transaction():
        # One request claims the tap (chapter 5). A retry finds the row and gets the first answer.
        claimed = db.execute(
            """INSERT INTO orders (order_id, account_id, client_order_id, side, symbol, qty, limit_cents, status)
               VALUES (nextval('order_ids'), %s, %s, %s, %s, %s, %s, 'new')
               ON CONFLICT (account_id, client_order_id) DO NOTHING RETURNING order_id""",
            (order.account, order.client_order_id, order.side, order.symbol, order.qty, order.limit_cents)).fetchone()
        if claimed is None:
            answer = db.execute("SELECT answer FROM orders WHERE account_id = %s AND client_order_id = %s",
                                (order.account, order.client_order_id)).fetchone()[0]
            return {"answer": answer + " (the same order, nothing new placed)"}
        order_id = claimed[0]

        status = db.execute("SELECT status FROM symbols WHERE symbol = %s", (order.symbol,)).fetchone()[0]
        if status != "trading":
            return {"answer": reject(db, order_id, f"{order.symbol} is {status}")}

        if order.side == "buy":
            # Check and hold in one statement (chapter 4).
            cost = order.qty * order.limit_cents
            held = db.execute(
                """UPDATE accounts SET reserved_cents = reserved_cents + %s
                   WHERE account_id = %s AND cash_cents - reserved_cents >= %s RETURNING account_id""",
                (cost, order.account, cost)).fetchone()
            if held is None:
                free = db.execute("SELECT cash_cents - reserved_cents FROM accounts WHERE account_id = %s",
                                  (order.account,)).fetchone()[0]
                return {"answer": reject(db, order_id, f"insufficient buying power ({money(free)} available)")}
            answer = f"accepted TB-{order_id}, {money(cost)} held"
        else:
            held = db.execute(
                """UPDATE positions SET reserved_qty = reserved_qty + %s
                   WHERE account_id = %s AND symbol = %s AND qty - reserved_qty >= %s RETURNING account_id""",
                (order.qty, order.account, order.symbol, order.qty)).fetchone()
            if held is None:
                return {"answer": reject(db, order_id, f"not enough {order.symbol} to sell")}
            answer = f"accepted TB-{order_id}, {order.qty} {order.symbol} held"

        db.execute("UPDATE orders SET answer = %s WHERE order_id = %s", (answer, order_id))
        send_later(db, order.account, {"type": "new", "order_id": order_id, **order.model_dump()})
        return {"answer": answer, "order_id": order_id}


@router.post("/orders/{order_id}/cancel")
def request_cancel(order_id: int):
    # A cancel is a request to the exchange. Nothing is released until it answers (chapter 7).
    with connect() as db, db.transaction():
        account, status = db.execute(
            "SELECT account_id, status FROM orders WHERE order_id = %s FOR UPDATE", (order_id,)).fetchone()
        if "pending_cancel" not in ALLOWED.get(status, ()):
            return {"answer": f"TB-{order_id} is {status}, nothing to cancel"}
        db.execute("UPDATE orders SET status = 'pending_cancel' WHERE order_id = %s", (order_id,))
        send_later(db, account, {"type": "cancel", "order_id": order_id, "account": account})
        return {"answer": f"TB-{order_id} pending_cancel, everything still held"}


@router.get("/orders/{order_id}")
def show_order(order_id: int):
    with connect() as db:
        status, filled, qty = db.execute(
            "SELECT status, filled_qty, qty FROM orders WHERE order_id = %s", (order_id,)).fetchone()
        lines = [line for (line,) in db.execute(
            "SELECT line FROM order_events WHERE order_id = %s ORDER BY event_id", (order_id,)).fetchall()]
        return {"status": status, "filled": filled, "qty": qty, "history": lines}
