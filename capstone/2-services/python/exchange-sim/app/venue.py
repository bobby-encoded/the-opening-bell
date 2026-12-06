"""The venue: orders rest here until the opening bell, then trade according to the script."""
import json
import threading
import time

from app import broker
from app.script import FILLS, STRAY, STRAY_AFTER

state = {"orders": {}, "record": [], "next_cancel": 4, "open": False, "resting": []}


def reset():
    # Empty the order queues too, so that nothing sent before the reset turns up after it.
    broker.purge()
    state.update(orders={}, record=[], next_cancel=4, open=False, resting=[])


def on_order(channel, message):
    order_id = message["order_id"]
    if message["type"] == "new":
        if order_id in state["orders"]:
            # The same order delivered again. The exchange keys orders by ID and ignores the repeat.
            return
        order = dict(message, open=message["qty"])
        state["orders"][order_id] = order
        if state["open"]:
            fill(channel, order)
        else:
            state["resting"].append(order)
    else:
        order = state["orders"][order_id]
        exec_id = f"E-{state['next_cancel']}"
        state["next_cancel"] += 1
        broker.report(channel, {"exec_id": exec_id, "kind": "cancelled", "order_id": order_id, "open": order["open"],
                                "account": order["account"], "side": order["side"], "symbol": order["symbol"]})
        order["open"] = 0


def fill(channel, order):
    order_id = order["order_id"]
    echo = {"order_id": order_id, "account": order["account"], "side": order["side"], "symbol": order["symbol"]}
    seen = set()
    for exec_id, qty, price_cents in FILLS.get(order["client_order_id"], []):
        if exec_id not in seen:
            seen.add(exec_id)
            order["open"] -= qty
            state["record"].append({"exec_id": exec_id, "order_id": order_id, "qty": qty, "price_cents": price_cents})
        broker.report(channel, {"exec_id": exec_id, "kind": "trade", "qty": qty, "price_cents": price_cents, **echo})
    if order["client_order_id"] == STRAY_AFTER:
        broker.report(channel, STRAY)


def ring_the_bell():
    # The opening bell: everything that was resting trades now, in the order it arrived.
    connection, channel = broker.open_channel()
    try:
        state["open"] = True
        resting, state["resting"] = state["resting"], []
        for order in resting:
            fill(channel, order)
    finally:
        connection.close()
    return len(resting)


def run_forever():
    while True:
        try:
            connection, channel = broker.open_channel()

            def on_message(ch, method, properties, body):
                on_order(ch, json.loads(body))
                ch.basic_ack(method.delivery_tag)

            # One queue for each partition, read one message at a time. An account's order and its
            # cancel arrive on the same queue, so they are handled in the order they were sent.
            channel.basic_qos(prefetch_count=1)
            for partition in broker.PARTITIONS:
                channel.basic_consume(queue=broker.queue_for(partition), on_message_callback=on_message)
            channel.start_consuming()
        except Exception:
            time.sleep(1)


def start():
    if broker.BROKER_URL:
        threading.Thread(target=run_forever, daemon=True).start()
