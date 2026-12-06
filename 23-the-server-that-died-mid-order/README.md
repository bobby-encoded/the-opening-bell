# 23 · The server that died mid-order

## The idea

When a server dies with orders on their way to an exchange, three things have to be true for the takeover to be
safe. The server that takes over must already have every order customers were told was accepted. The old server
must be unable to act if it wakes up. And nobody may guess what happened to the orders that were on their way:
they may have arrived or they may not, and only the exchange knows. So you ask it, and send again only what it
has never seen, under the same ID.

## The story

One of Tally & Bell's servers stops answering with seven orders sent and no replies. Its standby takes over in
three seconds and does what its recovery code says: an order with no answer probably never arrived, so send it
again, with a fresh ID. Four of the seven had arrived. Forty seconds later the old server, which had only been
frozen, comes back and sends three orders it had been holding. The exchange now has fourteen orders for seven,
and leo owns 600 shares where he asked for 300.

## What it builds

| Part | What it shows |
|---|---|
| A standby that is three orders behind | Orders customers were told were accepted, lost in the takeover |
| A standby that confirms each order first | Nothing lost |
| Seven orders on their way, resent under new IDs with nothing to stop the old server | Fourteen orders at the exchange |
| The old server shut out, and the exchange asked first | Seven orders for seven, and the old server's late sends refused |

## Run it

```bash
python3 failover.py
dotnet run Failover.cs
```

Both print the same output.

## What it prints

```
part 1: 120 orders accepted on partition 17, then the leader dies
  async replica, 3 behind:      replica has 117, accepted orders lost: 3
  ack after the replica writes: replica has 120, accepted orders lost: 0

part 2: 7 orders on their way to the exchange when the leader died
  resend everything, no fencing:
    orders at the exchange:     14 for 7 the customers sent (7 duplicates)
    old leader's late sends:    3 accepted
    leo's KTWK:                 600 shares (he asked for 300)
  fence, then ask the exchange:
    asked about 7:              4 known (2 filled, 1 partly filled, 1 open), 3 never arrived
    resent under the same ID:   3
    old leader's late sends:    0 accepted, 3 refused (epoch 41 < 42)
    orders at the exchange:     7 for 7 the customers sent (0 duplicates)
    leo's KTWK:                 300 shares
```

In the first part, a standby that is allowed to lag loses three orders that customers were promised. In the
second, sending everything again doubles all seven: four copies because the new server guessed "never arrived",
and three because nobody stopped the old one. Asking first finds that four are already at the exchange and three
are not. Those three are sent, under their own IDs. The old server's three late sends are refused because they
carry number 41 and the gateway has already seen 42.

## How it works

- **Seven orders** were on their way when the server died. Four had reached the exchange.
- **The gateway** to the exchange keeps the highest leader number it has seen for each partition, and refuses a
  send with a lower one when that check is on. It also refuses an ID it has already seen.
- **Resend everything** sends all seven again as the new leader, each with a new ID, and then lets the old
  leader's three late sends through.
- **Fence, then ask** registers the new leader's number with the gateway, asks about each of the seven by its
  original ID, sends only those the exchange has never seen, and then the old leader's sends arrive and are
  refused.

## Try it

Change `REACHED_EXCHANGE` to `0`, then to `7`. With 0, how many duplicates does "resend everything" make, and
where do they come from? With 7, what does "fence, then ask" send again?
