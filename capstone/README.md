# Capstone · One brokerage, built two ways

## The idea

Each chapter fixes one problem in a small simulation. The capstone puts the pieces together in two working
builds of the same brokerage, and runs the same scripted day through both:

1. **Simple:** one file, one database, one transaction for each step.
2. **Services:** an order service, a ledger service and a stand-in for the exchange, each its own process,
   talking only through a RabbitMQ message broker.

The business result is the same in both. What changes is the machinery. Read them in order.

New to Docker Compose, Aspire or RabbitMQ's screens? [How it runs](docs/how-it-runs.md) explains what starts the
services, what each one needed in its code, and how to look inside the broker.

Unlike the chapter code, these files carry comments. They say why a line is there and what would go wrong if it
were written the obvious way.

## The day

Five orders and six reports from the exchange:

- maya buys 40 shares, and her app retries the same tap.
- Her monthly plan tries to spend money that is already held.
- leo tries to buy a halted stock.
- leo sells 150 shares, 100 fill, and he cancels the rest.
- One report from the exchange arrives twice.

At the close the books are checked three ways: every asset in the ledger adds to zero, every cash balance equals
the sum of its ledger entries, and every trade matches the exchange's own record.

## Setup

You need Docker, Python 3.15 with uv, and the .NET 11 SDK (see the main README). For build 2 in C# you also need
the Aspire CLI:

```bash
dotnet tool install -g Aspire.Cli
```

```bash
cd capstone
docker compose up -d --wait          # one Postgres, on port 55450
```

When you're done: `docker compose down -v`.

## Build 1: simple

```
1-simple/
  brokerage.py     Brokerage.cs
```

```bash
cd 1-simple
uv run brokerage.py
dotnet run Brokerage.cs
```

Both print the same output, which is also in [`expected/build-1.txt`](expected/build-1.txt):

```
orders
  maya buys 40 LDLM at $41.20                  -> accepted TB-88201, $1,648.00 held
  her app retries the same tap                 -> accepted TB-88201, $1,648.00 held (the same order, nothing new placed)
  maya's plan buys 19 XNAM at $52.40           -> rejected: insufficient buying power ($352.00 available)
  leo buys 100 KTWK at $18.90                  -> rejected: KTWK is halted
  leo sells 150 LDLM at $42.00                 -> accepted TB-88205, 150 LDLM held

reports from the exchange
  E-1: 25 of maya's fill at $41.05             -> TB-88201 partially_filled, 25 of 40 at $41.05
  E-1 again, after a reconnect                 -> E-1 already applied, ignored
  E-2: the other 15 fill at $41.20             -> TB-88201 filled, 40 of 40 at $41.20
  E-3: 100 of leo's fill at $42.00             -> TB-88205 partially_filled, 100 of 150 at $42.00
  leo taps cancel                              -> TB-88205 pending_cancel, everything still held
  E-4: the exchange cancels the rest           -> TB-88205 cancelled, 50 released

at the close
  TB-1001 maya  cash    $355.75   held $0.00   LDLM 40
  TB-2002 leo   cash $24,200.00   held $0.00   LDLM 100
  orders        TB-88201 filled 40/40, TB-88203 rejected 0/19, TB-88204 rejected 0/100, TB-88205 cancelled 100/150
  ledger        18 entries, assets that don't add to zero: 0, cash balances that differ from the ledger: 0
  reconciliation 3 trades at the exchange, 3 in our books, breaks: 0
```

One file, six tables, and one database transaction for each step. The database does most of the work.

What to notice:

- **The retry** returns the first answer. A unique key on the account and the client order ID lets one request
  claim a tap ([chapter 5](../05-the-double-tap/)).
- **The plan's order** is refused because the check and the hold are one statement
  ([chapter 4](../04-money-already-spoken-for/)). $352.00 is what is left after $1,648.00 is held.
- **The halted stock** is refused, not queued ([chapter 24](../24-trading-halted/)).
- **The repeated report** is ignored, because each report's ID is stored
  ([chapter 6](../06-half-filled/)).
- **The cancel** releases nothing until the exchange answers ([chapter 7](../07-cancel-and-fill-cross/)).
- **Order numbers skip from 88201 to 88203.** The retried tap used up a number before the unique key turned it
  away. Gaps in a sequence are normal.
- **The ledger** has 18 entries that add to zero in each asset, and the stored cash balances equal the sums
  ([chapter 12](../12-every-cent-twice/)).

What this build can't do: it answers the customer only after the database has finished, the exchange is a list
in the same file, and a second copy of the program would share nothing but the database.

## Build 2: services over a message broker

```
2-services/
  scenarios/
    day.py                     the scripted day: an HTTP client, used for both languages
    outage.py                  the broker goes down and comes back      (needs the Python containers)
    restart.py                 the ledger service stops and comes back  (needs the Python containers)
  python/
    docker-compose.yml         the database, the broker and three containers
    order-service/app/         order_desk.py  outbox_relay.py  reports.py  broker.py  db.py  main.py
    ledger-service/app/        reports.py  broker.py  db.py  main.py
    exchange-sim/app/          venue.py  script.py  broker.py  main.py
  csharp/
    Bell.AppHost/              Aspire: what the system is made of and how it connects
    Bell.ServiceDefaults/      plumbing every service shares: traces, health, JSON names
    Bell.Orders/               OrderDesk.cs  OutboxRelay.cs  Reports.cs  Broker.cs  Db.cs  Program.cs
    Bell.Ledger/               Reports.cs  Broker.cs  Db.cs  Program.cs
    Bell.Exchange/             Venue.cs  Script.cs  Broker.cs  Program.cs
    Bell.Tests/
```

The files have the same names in both languages, so the C# for any Python file is the one with the matching name.
In every service, `broker` holds the names it uses on the message broker, `db` is its own database, and `main` or
`Program` wires it together.

| File | What it does |
|---|---|
| `order_desk` | Places and cancels orders. One transaction each, with the outgoing message written to the outbox |
| `outbox_relay` | Publishes the outbox, and marks a message sent only after the broker confirms it |
| `reports` | Reads this service's queue of exchange reports and applies each one once |
| `venue`, `script` | The stand-in exchange: resting orders and the bell, and what happens to each order |


No service calls another. Everything between them travels through the broker:

```
  order service                         RabbitMQ                              exchange (stand-in)

  place order: save the order
  and the message, one transaction
            |
     outbox relay -- publish, confirmed --> orders.out  -- p0 --> exchange.orders.p0 --+
                                            (one route for each partition of accounts)  +--> reads one at a time
                                                        -- p1 --> exchange.orders.p1 --+
                                                                                              |
  orders.reports  <------------------------ exchange.reports  <-------- reports --------------+
     | rejected                             (every reader gets its own copy)
     v                                              |
  orders.reports.dead                               +--> ledger.reports --> ledger service
                                                              | rejected
                                                              v
                                                         ledger.reports.dead
```

Five things that were free in build 1 are built by hand:

| Build 1 had | Build 2 needs | Chapter |
|---|---|---|
| One transaction for "save and tell the exchange" | An outbox written with the order, and a relay that publishes it | [9](../09-write-it-down-before-you-say-yes/) |
| A function call that either ran or didn't | Publisher confirms, and acknowledging a message only after applying it | [23](../23-the-server-that-died-mid-order/) |
| "It ran once" | An inbox: each report's ID is saved in the same transaction as its effect | [5](../05-the-double-tap/), [6](../06-half-filled/) |
| One thing happening at a time | A route for each partition of accounts, so an order and its cancel stay in sequence | [4](../04-money-already-spoken-for/), [20](../20-the-opening-bell/) |
| An exception for a bad input | A dead-letter queue, so one report that can never be applied doesn't block the rest | [29](../29-the-books-must-balance/) |

### Python: Docker Compose

```bash
cd 2-services/python
docker compose up -d --build --wait      # the database, the broker and three containers
python3 ../scenarios/day.py
```

The broker's own screen is at http://localhost:55475 (user `tally`, password `local-lab-only`). Open Queues while
the day runs.

To test one service by itself, with nothing else running but the database:

```bash
cd 2-services/python/order-service
uv run pytest
```

### C#: Aspire

```bash
cd 2-services/csharp
aspire run                               # Postgres, RabbitMQ, three services and a dashboard
python3 ../scenarios/day.py              # in a second terminal
dotnet test --project Bell.Tests
```

`Bell.AppHost/AppHost.cs` describes the system: a Postgres server with two databases, a broker, and three
projects. No project is given a reference to another one. They share only the broker.

The two sets of services offer the same HTTP interface on the same ports, so run one set at a time.

### What it prints

Both sets of services print this, which is also in [`expected/build-2.txt`](expected/build-2.txt):

```
orders
  maya buys 40 LDLM at $41.20                  -> accepted TB-88201, $1,648.00 held
  her app retries the same tap                 -> accepted TB-88201, $1,648.00 held (the same order, nothing new placed)
  maya's plan buys 19 XNAM at $52.40           -> rejected: insufficient buying power ($352.00 available)
  leo buys 100 KTWK at $18.90                  -> rejected: KTWK is halted
  leo sells 150 LDLM at $42.00                 -> accepted TB-88205, 150 LDLM held

9:30, the opening bell
  leo taps cancel                              -> TB-88205 pending_cancel, everything still held

reports from the exchange, as each order saw them
  TB-88201  E-1: 25 at $41.05, partially_filled 25/40
  TB-88201  E-1 again: already applied, ignored
  TB-88201  E-2: 15 at $41.20, filled 40/40
  TB-88205  E-3: 100 at $42.00, partially_filled 100/150
  TB-88205  E-4: cancelled, 50 released

at the close
  TB-1001 maya  cash    $355.75   held $0.00   LDLM 40
  TB-2002 leo   cash $24,200.00   held $0.00   LDLM 100
  orders        TB-88201 filled 40/40, TB-88203 rejected 0/19, TB-88204 rejected 0/100, TB-88205 cancelled 100/150
  ledger        18 entries, assets that don't add to zero: 0, cash balances that differ from the ledger: 0
  reconciliation 3 trades at the exchange, 3 in our books, breaks: 0

what the broker carried
  order service  3 messages sent from the outbox, 0 waiting
  order service  4 reports applied, 1 in its dead-letter queue
  ledger service 3 trades posted, 1 in its dead-letter queue
```

The answers to the five orders and the lines under "at the close" are the same as build 1, word for word.

What to notice:

- **Orders rest until the bell.** The stand-in exchange holds them and trades them at 9:30, so the day comes out
  the same on every run.
- **`E-1 again`** is the exchange sending one report twice. The order service and the ledger each drop the
  repeat, each with its own inbox.
- **One report is about an order nobody placed.** Each service moves it to its dead-letter queue and carries
  on. That is the `1` at the end of the last two lines.
- **Cash is kept twice, on purpose.** The order service keeps a running balance so that it can answer "can this
  account afford the next order?" without asking anyone. The ledger service keeps the record. "Cash balances
  that differ from the ledger: 0" is the two being compared at the close.
- **Three messages left the outbox:** two new orders and one cancel. The two rejected orders sent nothing.

### The broker goes down

```bash
cd 2-services/scenarios
python3 outage.py                        # with the Python containers up
```

```
the broker is stopped
  maya buys 40 LDLM at $41.20   -> accepted TB-88201, $1,648.00 held
  messages waiting in the outbox: 1   order status: new
the broker is started again
  messages waiting in the outbox: 0   order status: filled
  TB-88201  E-1: 25 at $41.05, partially_filled 25/40
  TB-88201  E-1 again: already applied, ignored
  TB-88201  E-2: 15 at $41.20, filled 40/40
```

The order is accepted while the broker is stopped, because the message to the exchange is a row in the order
service's own database. When the broker returns, the relay publishes it and the day carries on.

### A service stops

```bash
python3 restart.py
```

```
  maya buys 40 LDLM at $41.20   -> accepted TB-88201, $1,648.00 held
  ledger: 14 entries
the ledger service is stopped
  leo sells 150 LDLM at $42.00  -> accepted TB-88202, 150 LDLM held
  order status: partially_filled
the ledger service is started again
  ledger: 18 entries, assets that don't add to zero: 0
```

leo's order is taken and filled while the ledger service is stopped. Its copy of the report waits in its queue.
When it starts again it still has the 14 entries it had saved, and it posts the trade it missed.

## What each build costs

| | 1. Simple | 2. Services |
|---|---|---|
| Processes | 1 | 3, and a broker |
| Databases | 1 | 2 |
| An order and its message are saved together | yes, they are the same rows | yes, through the outbox |
| A fill updates orders and ledger together | yes, one transaction | no: each reads its own copy of the report, a moment apart |
| If the ledger code is down | nothing works | orders are still taken and filled; the ledger catches up from its queue |
| If the broker is down | no broker | orders are still accepted; they reach the exchange when it returns |
| How it starts | one command | Docker Compose (Python) or Aspire (C#) |

Build 1 is the right design for a small firm, and it is all most systems need. Build 2 is what the same rules
look like when the parts have to keep working without each other.

## The pipeline

```bash
./ci.sh
```

It runs build 1 in both languages, each service's tests, the Python services with Docker Compose, the two
failure demos, and the C# services with Aspire, and compares every output with [`expected/`](expected/).
