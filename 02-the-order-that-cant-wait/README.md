# 02 · The order that can't wait

## The idea

Before a customer is told their order is accepted, only the work that could change that answer should happen.
Everything else can happen afterwards. That short list is the critical path. Give it a time budget, and when an order
can't be answered inside the budget, refuse it at once. Putting orders on a queue and answering "received" doesn't
make anything faster. It moves the wait to where the customer can't see it.

## The story

At the opening bell 7,500 orders arrive in one second and confirmations take over three seconds. The order service
is sending the confirmation email and writing a reporting row before it answers. The next morning someone turns on a
switch that queues every order and answers "received" in 2 ms. The graph looks perfect. leo's order reaches the
exchange three seconds late anyway, his cancel is stuck behind it, and it fills at a worse price than he saw.

## What it builds

| Part | What it shows |
|---|---|
| The first ten seconds after the bell | 23,650 orders against 256 workers, in simulated time, so every run prints the same numbers |
| Everything on the order path | 101 ms of work per order, and every order late |
| A queue in front | A fast "received", and the same delay to the exchange |
| The critical path only | 11 ms per order, with the email and the rest done afterwards |
| A bad second, with and without a deadline | What refusing a few orders does for all the others |

## Run it

```bash
python3 critical_path.py
dotnet run CriticalPath.cs
```

Both print the same output.

## What it prints

```
The open: 23,650 orders in the first 10 seconds (7,500 in the first), 256 workers

1. everything on the order path (101 ms of work per order)
  tap to "accepted"         p50  2,141 ms   p99  3,182 ms   over 100 ms: 23,650
  tap to the exchange       p50  2,071 ms   p99  3,112 ms   over 100 ms: 22,330
  slowest order reached the exchange after 3.1 s

2. put the orders on a queue, answer "received"
  tap to "received"         p50      2 ms   p99      2 ms   over 100 ms: 0
  tap to the exchange       p50  2,073 ms   p99  3,114 ms   over 100 ms: 22,332
  slowest order reached the exchange after 3.1 s

3. critical path only (11 ms), the rest from the journal afterwards
  tap to "accepted"         p50     11 ms   p99     11 ms   over 100 ms: 0
  tap to the exchange       p50     11 ms   p99     11 ms   over 100 ms: 0
  confirmation emails: p50 14.8 s after the tap, p99 23.3 s, and nobody minds

4. the same fix on a bad second: the journal's replica slows to 40 ms
  no deadline               p50    104 ms   p99    354 ms   over 100 ms: 11,848
  100 ms deadline, accepted p50     45 ms   p99    100 ms   over 100 ms: 0
  rejected fast ("market busy, try again"): 1,481 of 23,650, each answered in 1 ms
```

Look at "tap to the exchange" in the first two blocks: 3,112 ms and 3,114 ms at the 99th percentile. The queue
changed which number looked bad and nothing else. With only the critical path, every order takes 11 ms, and the
emails go out 15 to 23 seconds later. In the last block the journal slows down. With no deadline, half the orders
miss the target. With one, 1,481 orders are refused in a millisecond each and every accepted order stays inside
100 ms.

## How it works

- **Time** is counted in simulated microseconds. Nothing sleeps.
- **Workers:** each order takes the worker that is free soonest, and waits if none is.
- **Step times** are constants at the top: validate 1 ms, check and reserve 1 ms, journal 6 ms, send 3 ms,
  reporting row 20 ms, email 60 ms, analytics 10 ms.
- **The queue design** answers after 2 ms and then does the same 101 ms of work.
- **The critical-path design** does the four steps that decide the answer, then hands the other three to a second
  pool of 64 workers.
- **The deadline:** before starting an order, work out when it would finish. If that is more than 100 ms after it
  arrived, refuse it.

## Try it

Set `EMAIL` to `600_000`, an email provider having a very bad morning, and compare the first design with the
third. Then set `WORKERS` to `64` and find the smallest `JOURNAL` time at which the third design starts missing
its target without a deadline.
