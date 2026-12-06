# 09 · Write it down before you say yes

## The idea

Once a customer has been told "accepted", the order must survive anything, including the server restarting a
moment later. So the order is: decide, write it down, and only then say yes. The thing written to is a journal, a
file that is only ever added to. After a restart the server reads the journal back from the start and arrives at
the same state it had. That only works if reading it back never asks the outside world a question, so each entry
carries every input the decision used.

## The story

One of Tally & Bell's servers keeps its accounts in memory and saves to the database every half second, because
saving every order was too slow. A patch job restarts it at 11:47 in the morning. Everything accepted in the last
half second is gone: 37 orders customers were told were in. Twelve had already reached an exchange, and when their
fills come back the server has never heard of them.

## What it builds

| Part | What it shows |
|---|---|
| Six events and a restart | Five orders and a fill on one server, then a restart |
| Answer first, save every 4 events | Two accepted orders lost, and a fill for an order nobody remembers |
| Answer first, save every 2 events | A smaller gap, and an order still lost |
| Journal first | Nothing lost, and the same state after the restart, shown by a fingerprint |
| A replay that asks the market again | A different state from the same journal |
| A reader of the journal that restarts | An event seen twice and written once |

## Run it

```bash
python3 journal.py
dotnet run Journal.cs
```

Both print the same output.

## What it prints

```
partition 17, six events, then a restart at 11:47:00.300
  1 11:46:58.120  O-7101 leo  buy  50 XNAM limit $52.45, hold $2,622.50
  2 11:46:58.410  O-7102 maya sell 5 XNAM limit $52.45, hold 5 XNAM
  3 11:46:58.902  O-7101 fill 50 at $52.41
  4 11:46:59.315  O-7103 leo  buy  100 KTWK at market, hold $2,499.00
  5 11:46:59.870  O-7104 leo  buy  20 LDLM limit $41.50, hold $830.00
  6 11:47:00.240  O-7105 maya sell 5 XNAM limit $52.50, hold 5 XNAM

ack first, save to the database every 4 events
  orders acked 5, events saved 4, lost after the restart: O-7104, O-7105
  leo's cash on hold $2,499.00 (should be $3,329.00), maya's XNAM on hold 5 (should be 10)
  11:47:52 fill for O-7104: unknown order
ack first, save every 2 events (the first fix), a restart after event 5
  orders acked 4, events saved 4, lost after the restart: O-7104

journal first: append, then ack
  orders acked 5, events in the journal 6, lost: none
  state before the restart ad78be11, after replay ad78be11: same
  11:47:52 fill for O-7104: applied, leo's cash on hold $2,499.00

a replay at 11:52 that asks the market again (KTWK is now $24.10)
  O-7103's hold: $2,530.50 instead of $2,499.00
  state b74c9048 vs ad78be11: different

the slow path: the database writer reads the journal from its own offset
  offset 4 saved, event 5 written, restarted before saving offset 5
  read again from 5: 1 already written (skipped by seq), rows 6, none written twice
```

Saving every four events loses the two newest orders. Saving every two still loses one. With the journal written
first, nothing is lost and the state after the restart has the same fingerprint, `ad78be11`, as the state before
it. The fourth block is the warning: replay the same journal while asking for today's price, and one order's hold
comes out $31.50 higher and the fingerprint changes.

## How it works

- **`decide`** looks at the world, here the live price, and produces an event that carries what it used: the
  amount to hold.
- **`apply`** changes the state using only the event.
- **Journal first:** for each command, decide, add the event to the journal, apply it, and only then count the
  order as acknowledged.
- **Replay** starts from an empty state and applies every event in the journal.
- **The fingerprint** is a short hash of the whole state, so two states can be compared at a glance.
- **The reader** that fills the database keeps the number of the last event it finished. After its own restart it
  may see an event again, and skips it by its number.

## Try it

Set `save_every=1` in the first design. It loses nothing. Now say what that design costs at 7,500 orders a
second. Then make `apply` read `LIVE_QUOTES` for every market order, and watch the fingerprint change between the
live state and the replay.
