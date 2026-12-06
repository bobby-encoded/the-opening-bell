"""The message broker, as the order service sees it. These names are its contract with the others.

  orders.out (direct exchange)       this service publishes new orders and cancel requests here
      routing key p0 or p1           one key for each partition of accounts
  exchange.reports (fanout)          the exchange publishes what happened; every reader gets a copy
      orders.reports                 this service's queue
      orders.reports.dead            where a report goes if it can never be applied

On Azure the fanout exchange is a Service Bus topic with subscriptions; on AWS, an SNS topic with SQS queues.
"""
import os

import pika

BROKER_URL = os.environ.get("BROKER_URL")
ORDERS_OUT = "orders.out"
PARTITIONS = 2
REPORTS = "exchange.reports"
QUEUE = "orders.reports"
DEAD_LETTERS = QUEUE + ".dead"


def partition_of(account):
    # Every message about one account takes the same route, so the exchange sees an account's order
    # and its cancel in the order they were sent (chapters 4 and 20).
    # Other scenario: one shared queue with several consumers is faster, and a cancel can then
    # overtake the order it cancels.
    return f"p{int(account[-1]) % PARTITIONS}"


def open_channel():
    connection = pika.BlockingConnection(pika.URLParameters(BROKER_URL))
    channel = connection.channel()
    # Declaring is safe to repeat: it creates what is missing and does nothing otherwise.
    channel.exchange_declare(exchange=ORDERS_OUT, exchange_type="direct", durable=True)
    channel.exchange_declare(exchange=REPORTS, exchange_type="fanout", durable=True)
    channel.exchange_declare(exchange=DEAD_LETTERS, exchange_type="fanout", durable=True)
    channel.queue_declare(queue=DEAD_LETTERS, durable=True)
    channel.queue_bind(queue=DEAD_LETTERS, exchange=DEAD_LETTERS)
    channel.queue_declare(queue=QUEUE, durable=True, arguments={"x-dead-letter-exchange": DEAD_LETTERS})
    channel.queue_bind(queue=QUEUE, exchange=REPORTS)
    return connection, channel


def dead_letter_count():
    connection, channel = open_channel()
    try:
        return channel.queue_declare(queue=DEAD_LETTERS, passive=True).method.message_count
    finally:
        connection.close()


def purge():
    connection, channel = open_channel()
    try:
        channel.queue_purge(QUEUE)
        channel.queue_purge(DEAD_LETTERS)
    finally:
        connection.close()
