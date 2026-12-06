"""The outbox relay (chapter 9): copies saved messages to the broker, in order, and marks each one only
after the broker has confirmed it."""
import threading
import time

import pika

from app import broker
from app.db import connect

POLL_SECONDS = 0.1


def publish_pending(db, channel):
    # If the process dies after publishing and before the UPDATE, the row is published again on the
    # next pass. Delivery is at least once, so the exchange must cope with a repeat. It does: it keys
    # every order by its ID (chapter 5).
    rows = db.execute("SELECT message_id, partition, body FROM outbox"
                      " WHERE published_at IS NULL ORDER BY message_id").fetchall()
    for message_id, partition, body in rows:
        # The channel has publisher confirms on, so this call returns only when the broker has the
        # message. delivery_mode 2 asks the broker to write it to disk.
        channel.basic_publish(exchange=broker.ORDERS_OUT, routing_key=partition, body=body,
                              properties=pika.BasicProperties(delivery_mode=2, content_type="application/json"))
        db.execute("UPDATE outbox SET published_at = now() WHERE message_id = %s", (message_id,))
    return len(rows)


def run_forever():
    while True:
        try:
            connection, channel = broker.open_channel()
            channel.confirm_delivery()
            with connect() as db:
                while True:
                    publish_pending(db, channel)
                    connection.sleep(POLL_SECONDS)
        except Exception:
            # The broker or the database went away. Nothing is lost: unpublished rows are still in the outbox.
            time.sleep(1)


def start():
    if broker.BROKER_URL:
        threading.Thread(target=run_forever, daemon=True).start()
