# 04 · Lab: money that's already spoken for

## The idea

The chapter's race, against a real database. Orders that arrive together all read the same balance, so all of
them pass the check. The fix is to check and hold in one conditional `UPDATE`.

This is a small, real version of the brokerage from *The Opening Bell*, running on your laptop: Postgres in
Docker, the same API in Python and C#, and a script that shows the bug and then the fix. No cloud, and no cost.

## Start it

```bash
cd ../..                                 # the code/ folder
docker compose up -d                     # Postgres on localhost:55432 (local-only password)
cd 04-money-already-spoken-for/lab

uv run api.py                            # Python API on :8001
# or
dotnet run Api.cs                        # C# API on :8002
```

## Run it

```bash
uv run race.py          # against the Python API
uv run race.py 8002     # against the C# API
```

Expected (both APIs):

```
maya's two orders, $2,000 in a cash account
  check-then-hold  2 of 2 accepted, available after: -$648.00
  reserve          1 of 2 accepted, available after: $352.00
ten $500 orders at the same moment
  check-then-hold  10 of 10 accepted, available after: -$3,000.00
  reserve          4 of 10 accepted, available after: $0.00
```

With a real database, either of maya's two orders can win the race, so "reserve" may leave $352.00 (her phone
order won) or $1,000.00 (her monthly plan won). Both are correct: exactly one order gets the money.

- `mode=check-then-hold` reads the balance, waits 50 ms for "risk checks", then holds the money. Concurrent orders all
  read the same balance.
- `mode=reserve` checks and holds in one conditional `UPDATE … WHERE available >= cost`. Postgres locks the account
  row, so concurrent orders take turns.

## Stop it

```bash
docker compose down        # add -v to also delete the data
```

## What's in it

| File | What it is |
|---|---|
| `../../docker-compose.yml`, `../../init.sql` | The database and the starting accounts (maya `TB-1001`, `TB-1002`; Leo `TB-2002`) |
| `api.py`, `Api.cs` | The same API in both languages |
| `race.py` | Fires orders at the same moment and reports the account afterwards |
