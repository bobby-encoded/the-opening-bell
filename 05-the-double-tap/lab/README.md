# 05 · Lab: the double tap

## The idea

The chapter's retries, for real. The app gives up waiting and tries again, the server had already placed the
order, and the retry places another. The fix is a client order ID made once for each tap, claimed with an insert
that can succeed only once, before any work is done.

The API takes 0.5 seconds to place an order. The app gives up after 0.3 seconds and retries. Nothing is lost on
the way in: the server finishes every request. Only the answers are lost, which is exactly what happens on a
train.

## Start it

```bash
cd ../..                                 # the code/ folder
docker compose up -d                     # the shared Postgres on localhost:55432 (local-only password)
cd 05-the-double-tap/lab

uv run api.py                            # Python API on :8105
# or
dotnet run Api.cs                        # C# API on :8105 (run one API at a time)
```

The API creates its own table (`ch05_orders`, from `lab.sql`) when it starts.

## Run it

```bash
uv run double_tap.py
```

Expected (both APIs):

```
API on port 8105
maya taps Buy once; the answer is slow, so the app retries twice
  no-key  orders placed: 3   the app's answer: accepted
  key     orders placed: 1   the app's answer: accepted
leo sells 50 LDLM twice, on purpose (two taps, two keys)
  key     orders placed: 2
five copies of one request at the same moment
  no-key  orders placed: 5   different order IDs in the answers: 5
  key     orders placed: 1   different order IDs in the answers: 1
the same key sent with a different quantity
  key     HTTP 422: client_order_id_reused
```

- `mode=no-key` places a new order for every request. Two timeouts, three orders.
- `mode=key` first inserts a `pending` row for `(account_id, client_order_id)`. The unique constraint lets one
  request win, even when five arrive together. The others wait for the winner and return its answer, so every reply
  names the same order.
- leo's two sells have two keys, so both are placed. The key is the identity of a tap, not a guess from the details.

## Stop it

```bash
cd ../.. && docker compose down -v
```

## What's in it

| File | What it is |
|---|---|
| `lab.sql` | This chapter's table, with `UNIQUE (account_id, client_order_id)` |
| `api.py`, `Api.cs` | The same API in both languages |
| `double_tap.py` | Plays the app on a train: real timeouts, real retries |
