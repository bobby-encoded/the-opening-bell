# 08 · Where should this order go?

## The idea

The same shares can usually be bought in several places, each showing its own price, its own quantity and its own
fee. The lowest price on the screen is not the cheapest result: a place only sells what it shows, and the fee is
part of the cost. So choosing where to send an order is a decision with inputs, and it should be a piece of code
you can swap, test and name in the record of every order. The connection to each place matters as much: it is a
numbered stream, and a reconnect that restarts the numbering forgets whatever was sent while the line was down.

## The story

Tally & Bell has always sent every order to one exchange, and a review shows that most of them could have got a
better price elsewhere. Someone flips a switch that sends each order to whichever place shows the lowest price.
leo's order for 300 shares goes to one that had only 100 on offer. The other 200 wait there. Then the line to
that place drops for six seconds, the 200 fill while nobody is listening, and the reconnect starts counting
messages from 1 again. For eighteen minutes nobody at Tally & Bell knows leo owns 300 shares.

## What it builds

| Part | What it shows |
|---|---|
| Three places to buy, with prices, quantities and fees | One order of 300 shares routed three ways |
| Listing only, lowest price, best real cost | What each one fills, what it leaves waiting, and what it costs |
| One place unreachable | The same strategy routing around it |
| What is recorded with the order | The strategy, the prices it saw, and where each part went |
| A dropped connection, twice | Restarting the numbering at 1, and keeping the numbers |

## Run it

```bash
python3 routing.py
dotnet run Routing.cs
```

Both print the same output.

## What it prints

```
leo buys 300 XNAM, limit $52.40, at 10:40
  venue  ask     shown  fee/share  ask + fee
  LIST   $52.34    500  $0.0030    $52.3430
  EXB    $52.32    100  $0.0030    $52.3230
  ATSC   $52.33    150  $0.0010    $52.3310

  listing only sent LIST 300                   filled 300, resting   0, paid $15,702.90
  lowest ask   sent EXB 300                    filled 100, resting 200, paid $5,232.30
  best price   sent EXB 100, ATSC 150, LIST 50 filled 300, resting   0, paid $15,699.10
  best price saves $3.80 on this order against listing only
  EXB down:    sent ATSC 150, LIST 150         filled 300, resting   0, paid $15,701.10

  recorded with the order: strategy=best-price-v1, quotes seen LIST 52.34x500 EXB 52.32x100 ATSC 52.33x150,
                           sessions up LIST EXB ATSC, children EXB 100, ATSC 150, LIST 50

11:02:00 the EXB session drops for 6 seconds; EXB sends seq 57 (leo's 200 fill) and 58 while it's down
  reset to 1 on logon:  EXB's logon is seq 1, we expect 1: no gap seen
                        leo's order: filled 100, open 200
                        11:20 leo cancels the 200: EXB says too late to cancel, already filled
  keep the numbers:     expected 57, got 59: ResendRequest 57-58
                        seq 57 (PossDupFlag=Y): fill 200 XNAM at $52.40 for leo, applied
                        seq 58 (PossDupFlag=Y): new-order ack for another customer, applied
                        seq 57 again (PossDupFlag=Y): below 60, ignored
                        leo's order: filled 300, open 0
```

"Lowest ask" looks best on the screen and does worst: 100 filled and 200 left waiting. "Best price" splits the
order across all three and fills it for $3.80 less than sending everything to the listing exchange. In the second
half, restarting the numbering loses leo's fill without a single error. Keeping the numbers turns the gap into an
explicit request for messages 57 and 58, and a late repeat of 57 is ignored.

## How it works

- **A venue** has an asking price, a quantity on show and a fee for each share. Its real cost is the price plus
  the fee.
- **A strategy** is a class with one method, `route`, which turns an order and the venues into a list of smaller
  orders. There are three. They share nothing else.
- **Best price** keeps the venues that are reachable and within the limit, sorts them by real cost, takes what
  each one shows until the order is covered, and sends anything left over to the listing exchange.
- **A session** remembers the number it expects next. A lower number is a repeat. A higher number is a gap: the
  message is held and the missing range is asked for.
- **Each fill** has an ID of its own, so a fill that is replayed is applied once.

## Try it

Give `ATSC` a fee of $0.0040 and run it again. Does best price still use it, and where do those 150 shares go?
Then change `BestPrice` so that it never sends the remainder to `LIST`, and see what happens to an order that is
larger than everything on show.
