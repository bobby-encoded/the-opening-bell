"""The ledger service alone: its own database, no broker and no other service."""
import json

import pytest

from app import reports
from app.db import SCHEMA, connect

TRADE = {"exec_id": "E-1", "kind": "trade", "qty": 25, "price_cents": 4105, "order_id": 88201,
         "account": "TB-1001", "side": "buy", "symbol": "LDLM"}


@pytest.fixture
def db():
    with connect() as connection:
        connection.execute(SCHEMA)
        yield connection


def totals(db):
    return dict(db.execute("SELECT asset, sum(amount)::bigint FROM ledger GROUP BY asset").fetchall())


def test_a_trade_is_four_entries_that_add_to_zero(db):
    assert reports.handle(db, json.dumps(TRADE)) == "applied"
    assert db.execute("SELECT count(*) FROM ledger WHERE txn = 'E-1'").fetchone()[0] == 4
    assert totals(db) == {"CAD": 0, "LDLM": 0}


def test_a_trade_delivered_twice_is_posted_once(db):
    reports.handle(db, json.dumps(TRADE))
    assert reports.handle(db, json.dumps(TRADE)) == "duplicate"
    assert db.execute("SELECT count(*) FROM ledger WHERE txn = 'E-1'").fetchone()[0] == 4


def test_an_unknown_account_is_dead_lettered_and_posts_nothing(db):
    assert reports.handle(db, json.dumps({**TRADE, "account": "TB-0000"})) == "dead-letter"
    assert db.execute("SELECT count(*) FROM ledger WHERE txn = 'E-1'").fetchone()[0] == 0


def test_a_cancel_moves_no_money(db):
    assert reports.handle(db, json.dumps({**TRADE, "exec_id": "E-4", "kind": "cancelled"})) == "skipped"
