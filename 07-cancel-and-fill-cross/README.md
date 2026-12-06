# 07 · Cancel and fill cross in the mail

## The idea

A cancel is a request. The order lives on the exchange, and only the exchange knows whether it was still open
when the cancel arrived. A fill and a cancel can pass each other on the way. So while a cancel is on its way the
order is "cancelling", not "cancelled": it keeps what was set aside for it, fills are still applied, and only the
exchange's answer ends it.

## The story

leo has an order to sell 150 shares. The price touches his limit and 100 fill. Two milliseconds later, with
nothing showing on his screen yet, he taps Cancel. The app says "Cancelled" and shows all 200 of his shares free,
so he sells 200 at a lower price. Then the report for the 100 arrives and is dropped, because the order is
"cancelled". He has sold 300 shares and owned 200. He is short 100 and nobody knows until the evening.

## What it builds

| Part | What it shows |
|---|---|
| One order, a cancel, and the exchange's late reports | The same events through three designs |
| "Cancel sent" means cancelled | The late fill ignored: our books and the exchange disagree by 100 shares |
| The same, with late fills applied | The books agree, and leo is still short |
| Cancelling until the exchange answers | The shares stay set aside, the second sale is refused, and it all adds up |
| A cancel that arrives too late | The order ends as filled |

## Run it

```bash
python3 cancel_fill.py
dotnet run CancelFill.cs
```

Both print the same output.

## What it prints

```
leo's order TB-88310: sell 150 LDLM, limit $42.00; he holds 200 LDLM
on the exchange: 100 filled at 10:12:00.008; the cancel arrived at 10:12:00.015; 50 cancelled

1. "cancel sent" means cancelled
  10:11:58.030  E1: TB-88310 new                 TB-88310 new                            LDLM  200  held 150  available   50
  10:12:00.010  leo taps cancel                  TB-88310 cancelled                      LDLM  200  held   0  available  200
  10:12:00.900  leo: sell 200 @ 41.80            accepted TB-88311                       LDLM  200  held 200  available    0
  10:12:01.150  E2: TB-88310 trade 100 @ 42.00   ignored: TB-88310 is not open           LDLM  200  held 200  available    0
  10:12:01.160  E3: TB-88310 cancelled, 50 open  ignored: TB-88310 is not open           LDLM  200  held 200  available    0
  10:12:01.500  leo: sell what's available       nothing available                       LDLM  200  held 200  available    0
  10:12:03.000  E4: TB-88311 trade 200 @ 41.80   TB-88311 filled                         LDLM    0  held   0  available    0
  books: LDLM 0, cash $23,360.00   exchange: LDLM -100, cash $27,560.00   break: 100 shares
  leo is short 100 LDLM he never meant to sell

2. the same, plus late fills applied
  10:11:58.030  E1: TB-88310 new                 TB-88310 new                            LDLM  200  held 150  available   50
  10:12:00.010  leo taps cancel                  TB-88310 cancelled                      LDLM  200  held   0  available  200
  10:12:00.900  leo: sell 200 @ 41.80            accepted TB-88311                       LDLM  200  held 200  available    0
  10:12:01.150  E2: TB-88310 trade 100 @ 42.00   late fill applied; still cancelled      LDLM  100  held 200  available -100
  10:12:01.160  E3: TB-88310 cancelled, 50 open  ignored: TB-88310 is not open           LDLM  100  held 200  available -100
  10:12:01.500  leo: sell what's available       nothing available                       LDLM  100  held 200  available -100
  10:12:03.000  E4: TB-88311 trade 200 @ 41.80   TB-88311 filled                         LDLM -100  held   0  available -100
  books: LDLM -100, cash $27,560.00   exchange: LDLM -100, cash $27,560.00   no break
  leo is short 100 LDLM he never meant to sell

3. pending_cancel until the exchange answers
  10:11:58.030  E1: TB-88310 new                 TB-88310 new                            LDLM  200  held 150  available   50
  10:12:00.010  leo taps cancel                  TB-88310 pending_cancel                 LDLM  200  held 150  available   50
  10:12:00.900  leo: sell 200 @ 41.80            rejected: only 50 available             LDLM  200  held 150  available   50
  10:12:01.150  E2: TB-88310 trade 100 @ 42.00   TB-88310 pending_cancel                 LDLM  100  held  50  available   50
  10:12:01.160  E3: TB-88310 cancelled, 50 open  TB-88310 cancelled                      LDLM  100  held   0  available  100
  10:12:01.500  leo: sell what's available       accepted TB-88311                       LDLM  100  held 100  available    0
  10:12:03.000  E4: TB-88311 trade 100 @ 41.80   TB-88311 filled                         LDLM    0  held   0  available    0
  books: LDLM 0, cash $23,380.00   exchange: LDLM 0, cash $23,380.00   no break

what if all 150 had filled before the cancel arrived? (version 3)
  10:11:58.030  E1: TB-88310 new                 TB-88310 new                            LDLM  200  held 150  available   50
  10:12:00.010  leo taps cancel                  TB-88310 pending_cancel                 LDLM  200  held 150  available   50
  10:12:01.150  E2: TB-88310 trade 150 @ 42.00   TB-88310 filled                         LDLM   50  held   0  available   50
  10:12:01.160  E3: TB-88310 cancel rejected     too late to cancel: TB-88310 filled     LDLM   50  held   0  available   50
```

The first design ends with our books saying leo has no shares and the exchange saying he is 100 short. The second
makes the books agree and leaves him short all the same, because the shares were freed the moment the cancel was
sent and he had already sold them again. In the third, the sale of 200 is refused with "only 50 available", the
fill and the cancel are both applied when they arrive, and he sells the 100 he really has left.

## How it works

- **Events** are listed in the order Tally & Bell sees them: the order confirmed, the tap on Cancel, leo's second
  sale, then the exchange's reports, which arrive about a second late.
- **Designs 1 and 2** set the order to cancelled on the tap and free its shares at once. Design 1 ignores a trade
  report for a closed order. Design 2 applies it.
- **Design 3** sets the order to `pending_cancel` on the tap and frees nothing. A trade report reduces what is
  held. The exchange's "cancelled" report frees what is left.
- **"Available"** is the shares leo holds, less the shares set aside for open sell orders.
- **The last block** replays design 3 with all 150 filled before the cancel arrives. The exchange rejects the
  cancel as too late.

## Try it

Delete both of leo's sell events from `EVENTS` and run it. Design 1 still disagrees with the exchange by 100
shares, but nobody is short. That separates the two bugs: ignoring the fill breaks the books, and freeing the
shares early is what let leo sell shares he no longer had.
