"""The ledger service's own database. No other service connects to it."""
import os

import psycopg

DATABASE_URL = os.environ.get("DATABASE_URL", "postgresql://tally:local-lab-only@localhost:55450/ledger_db")

SCHEMA = """
DROP TABLE IF EXISTS inbox, ledger, known_accounts;
CREATE TABLE known_accounts (account text PRIMARY KEY);
-- Entries are only ever added. The application has no code that updates or deletes one (chapter 12).
CREATE TABLE ledger (entry_id bigserial PRIMARY KEY, txn text NOT NULL, account text NOT NULL,
                     asset text NOT NULL, amount bigint NOT NULL);
CREATE TABLE inbox  (exec_id text PRIMARY KEY);
INSERT INTO known_accounts VALUES ('TB-1001'), ('TB-2002');
INSERT INTO ledger (txn, account, asset, amount) VALUES
  ('opening', 'TB-1001', 'CAD', 200000), ('opening', 'street', 'CAD', -200000),
  ('opening', 'TB-2002', 'CAD', 2000000), ('opening', 'street', 'CAD', -2000000),
  ('opening', 'TB-2002', 'LDLM', 200), ('opening', 'street', 'LDLM', -200);
"""


def connect():
    return psycopg.connect(DATABASE_URL, autocommit=True)
