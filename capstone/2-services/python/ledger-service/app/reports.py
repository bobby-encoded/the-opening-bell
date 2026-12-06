"""The ledger's reader of exchange reports, and how a trade becomes four entries.

The order service reads the same reports from a different queue. Neither knows about the other.
"""
import json
import threading
import time

from app import broker
from app.db import connect


def post_trade(db, report):
    """Post one trade as four entries. Returns "applied", "duplicate", "skipped" or "dead-letter"."""
    if report["kind"] != "trade":
        return "skipped"
    exec_id, account, symbol = report["exec_id"], report["account"], report["symbol"]
    sign = 1 if report["side"] == "buy" else -1
    qty, value = report["qty"], report["qty"] * report["price_cents"]
    with db.transaction():
        if db.execute("SELECT 1 FROM known_accounts WHERE account = %s", (account,)).fetchone() is None:
            return "dead-letter"
        # The inbox row and the entries are saved together, so a report is posted exactly once however
        # many times the broker delivers it.
        fresh = db.execute("INSERT INTO inbox VALUES (%s) ON CONFLICT DO NOTHING RETURNING exec_id",
                           (exec_id,)).fetchone()
        if fresh is None:
            return "duplicate"
        # What the customer gets, the street gives, in each asset. Every transaction adds to zero.
        db.execute(
            "INSERT INTO ledger (txn, account, asset, amount) VALUES (%s,%s,%s,%s), (%s,%s,%s,%s), (%s,%s,%s,%s), (%s,%s,%s,%s)",
            (exec_id, account, symbol, sign * qty, exec_id, "street", symbol, -sign * qty,
             exec_id, account, "CAD", -sign * value, exec_id, "street", "CAD", sign * value))
        return "applied"


def handle(db, body):
    try:
        return post_trade(db, json.loads(body))
    except (ValueError, KeyError, TypeError):
        return "dead-letter"


def run_forever():
    while True:
        try:
            connection, channel = broker.open_channel()
            with connect() as db:
                def on_message(ch, method, properties, body):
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
