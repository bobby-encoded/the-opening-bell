"""The message broker, as the ledger service sees it. These names are its contract with the others.

  exchange.reports (fanout)   the exchange publishes what happened; every reader gets a copy
      ledger.reports          this service's queue
      ledger.reports.dead     where a report goes if it can never be posted
"""
import os

import pika

BROKER_URL = os.environ.get("BROKER_URL")
REPORTS = "exchange.reports"
QUEUE = "ledger.reports"
DEAD_LETTERS = QUEUE + ".dead"


def open_channel():
    connection = pika.BlockingConnection(pika.URLParameters(BROKER_URL))
    channel = connection.channel()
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
