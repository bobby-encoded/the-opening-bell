"""Reports from the exchange: this service's queue, and what each report does to an order.

Three rules (chapters 6, 7 and 9):
  - acknowledge a report only after it has been applied, so a crash in between means it comes again;
  - applying it twice is impossible, because its ID goes into the inbox in the same transaction;
  - a report that can never be applied goes to the dead-letter queue, and the ones behind it carry on.
"""
import json
import threading
import time

from app import broker
from app.db import connect, money
from app.order_desk import ALLOWED


def release(db, account, side, symbol, qty, limit_cents):
    if side == "buy":
        db.execute("UPDATE accounts SET reserved_cents = reserved_cents - %s WHERE account_id = %s",
                   (qty * limit_cents, account))
    else:
        db.execute("UPDATE positions SET reserved_qty = reserved_qty - %s WHERE account_id = %s AND symbol = %s",
                   (qty, account, symbol))


def note(db, order_id, line):
    db.execute("INSERT INTO order_events (order_id, line) VALUES (%s, %s)", (order_id, line))


def apply(db, report):
    """Apply one report. Returns "applied", "duplicate", or "dead-letter"."""
    exec_id, order_id, kind = report["exec_id"], report["order_id"], report["kind"]
    qty, price_cents = report.get("qty", 0), report.get("price_cents", 0)
    with db.transaction():
        row = db.execute(
            """SELECT account_id, side, symbol, qty, limit_cents, status, filled_qty
               FROM orders WHERE order_id = %s FOR UPDATE""", (order_id,)).fetchone()
        if row is None:
            # A report for an order we never sent. Retrying won't make it ours.
            return "dead-letter"
        fresh = db.execute("INSERT INTO inbox VALUES (%s) ON CONFLICT DO NOTHING RETURNING exec_id",
                           (exec_id,)).fetchone()
        if fresh is None:
            note(db, order_id, f"{exec_id} again: already applied, ignored")
            return "duplicate"
        account, side, symbol, total, limit_cents, status, filled = row

        if kind == "cancelled":
            target = "cancelled"
        else:
            target = ("filled" if filled + qty == total else
                      "pending_cancel" if status == "pending_cancel" else "partially_filled")
        if target not in ALLOWED.get(status, ()):
            # Leaving the block this way undoes the inbox row, so nothing about this report is kept.
            raise NotAllowed()

        if kind == "cancelled":
            release(db, account, side, symbol, total - filled, limit_cents)
            db.execute("UPDATE orders SET status = 'cancelled' WHERE order_id = %s", (order_id,))
            note(db, order_id, f"{exec_id}: cancelled, {total - filled} released")
            return "applied"

        sign = 1 if side == "buy" else -1
        release(db, account, side, symbol, qty, limit_cents)
        # This service keeps its own running cash and positions, to answer "can this account afford
        # the next order?" without asking anyone. The ledger service keeps the record. The two are
        # compared at the close.
        db.execute("UPDATE accounts SET cash_cents = cash_cents - %s WHERE account_id = %s",
                   (sign * qty * price_cents, account))
        db.execute("INSERT INTO positions (account_id, symbol, qty) VALUES (%s, %s, 0) ON CONFLICT DO NOTHING",
                   (account, symbol))
        db.execute("UPDATE positions SET qty = qty + %s WHERE account_id = %s AND symbol = %s",
                   (sign * qty, account, symbol))
        db.execute("UPDATE orders SET status = %s, filled_qty = filled_qty + %s WHERE order_id = %s",
                   (target, qty, order_id))
        note(db, order_id, f"{exec_id}: {qty} at {money(price_cents)}, {target} {filled + qty}/{total}")
        return "applied"


class NotAllowed(Exception):
    pass


def handle(db, body):
    try:
        report = json.loads(body)
        report["exec_id"], report["order_id"], report["kind"]
        return apply(db, report)
    except (ValueError, KeyError, TypeError, NotAllowed):
        return "dead-letter"


def run_forever():
    while True:
        try:
            connection, channel = broker.open_channel()
            with connect() as db:
                def on_message(ch, method, properties, body):
                    # A temporary failure, such as the database being down, raises here. The message is
                    # not acknowledged, and the broker delivers it again.
                    if handle(db, body) == "dead-letter":
                        ch.basic_reject(method.delivery_tag, requeue=False)
                    else:
                        ch.basic_ack(method.delivery_tag)

                channel.basic_qos(prefetch_count=1)
                channel.basic_consume(queue=broker.QUEUE, on_message_callback=on_message)
                channel.start_consuming()
        except Exception:
            time.sleep(1)


def start():
    if broker.BROKER_URL:
        threading.Thread(target=run_forever, daemon=True).start()
