"""The order service alone: its own database, no broker and no other service."""
import json

import pytest
from fastapi.testclient import TestClient

from app import outbox_relay, reports
from app.db import SCHEMA, connect
from app.main import app

BUY = {"account": "TB-1001", "client_order_id": "maya-ph-0001", "side": "buy", "symbol": "LDLM",
       "qty": 40, "limit_cents": 4120}
FILL = {"exec_id": "E-1", "order_id": 88201, "kind": "trade", "qty": 25, "price_cents": 4105}


@pytest.fixture
def client():
    with connect() as db:
        db.execute(SCHEMA)
    yield TestClient(app)
    # Leave nothing behind: an unsent message in the outbox would be published by the next service to start.
    with connect() as db:
        db.execute(SCHEMA)


def test_a_retried_tap_places_one_order_and_one_message(client):
    first = client.post("/orders", json=BUY).json()["answer"]
    again = client.post("/orders", json=BUY).json()["answer"]
    assert again == first + " (the same order, nothing new placed)"
    with connect() as db:
        assert db.execute("SELECT count(*) FROM outbox").fetchone()[0] == 1
        assert db.execute("SELECT reserved_cents FROM accounts WHERE account_id = 'TB-1001'").fetchone()[0] == 164800


def test_a_rejected_order_sends_nothing(client):
    answer = client.post("/orders", json={**BUY, "symbol": "KTWK"}).json()["answer"]
    assert answer == "rejected: KTWK is halted"
    with connect() as db:
        assert db.execute("SELECT count(*) FROM outbox").fetchone()[0] == 0


def test_a_report_delivered_twice_is_applied_once(client):
    client.post("/orders", json=BUY)
    with connect() as db:
        assert reports.handle(db, json.dumps(FILL)) == "applied"
        assert reports.handle(db, json.dumps(FILL)) == "duplicate"
        assert db.execute("SELECT filled_qty FROM orders WHERE order_id = 88201").fetchone()[0] == 25


def test_reports_that_can_never_be_applied_are_dead_lettered(client):
    with connect() as db:
        assert reports.handle(db, "not json") == "dead-letter"
        assert reports.handle(db, json.dumps({**FILL, "order_id": 99999})) == "dead-letter"


def test_a_cancel_releases_nothing_until_the_exchange_answers(client):
    client.post("/orders", json=BUY)
    client.post("/orders/88201/cancel")
    with connect() as db:
        assert db.execute("SELECT reserved_cents FROM accounts WHERE account_id = 'TB-1001'").fetchone()[0] == 164800
        reports.handle(db, json.dumps({"exec_id": "E-4", "order_id": 88201, "kind": "cancelled"}))
        assert db.execute("SELECT reserved_cents FROM accounts WHERE account_id = 'TB-1001'").fetchone()[0] == 0


class BrokerThatFailsOnce:
    def __init__(self):
        self.published, self.fail = [], True

    def basic_publish(self, exchange, routing_key, body, properties):
        if self.fail:
            self.fail = False
            raise ConnectionError("broker unreachable")
        self.published.append((routing_key, json.loads(body)["type"]))


def test_the_relay_keeps_a_message_until_the_broker_has_it(client):
    client.post("/orders", json=BUY)
    channel = BrokerThatFailsOnce()
    with connect() as db:
        with pytest.raises(ConnectionError):
            outbox_relay.publish_pending(db, channel)
        assert db.execute("SELECT count(*) FROM outbox WHERE published_at IS NULL").fetchone()[0] == 1
        assert outbox_relay.publish_pending(db, channel) == 1
        assert outbox_relay.publish_pending(db, channel) == 0
    assert channel.published == [("p1", "new")]
