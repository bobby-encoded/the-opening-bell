"""The message broker, as the exchange sees it.

  orders.out (direct)          orders and cancel requests arrive here
      exchange.orders.p0, p1   one queue for each partition of accounts
  exchange.reports (fanout)    this side publishes what happened
"""
import json
import os

import pika

BROKER_URL = os.environ.get("BROKER_URL")
ORDERS_OUT = "orders.out"
REPORTS = "exchange.reports"
PARTITIONS = ("p0", "p1")


def queue_for(partition):
    return f"exchange.orders.{partition}"


def open_channel():
    connection = pika.BlockingConnection(pika.URLParameters(BROKER_URL))
    channel = connection.channel()
    channel.exchange_declare(exchange=ORDERS_OUT, exchange_type="direct", durable=True)
    channel.exchange_declare(exchange=REPORTS, exchange_type="fanout", durable=True)
    for partition in PARTITIONS:
        channel.queue_declare(queue=queue_for(partition), durable=True)
        channel.queue_bind(queue=queue_for(partition), exchange=ORDERS_OUT, routing_key=partition)
    return connection, channel


def report(channel, body):
    channel.basic_publish(exchange=REPORTS, routing_key="", body=json.dumps(body),
                          properties=pika.BasicProperties(delivery_mode=2, content_type="application/json"))


def purge():
    connection, channel = open_channel()
    try:
        for partition in PARTITIONS:
            channel.queue_purge(queue_for(partition))
    finally:
        connection.close()
