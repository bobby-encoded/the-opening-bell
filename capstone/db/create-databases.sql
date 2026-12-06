-- One Postgres server stands in for several, to keep the laptop setup small.
-- Build 1 uses one database. Later builds add their own.
CREATE DATABASE simple;

-- Build 2: one database for each service that keeps data. In a real system these are separate servers.
CREATE DATABASE orders_db;
CREATE DATABASE ledger_db;
