# 20 · The opening bell

## The idea

The busiest second of the day is on the calendar: the market opens at 9:30. Capacity that reacts to load arrives
after the load has gone, and in a system with one writer for each account a new server can't take over in the
middle of a burst anyway. So be ready before the bell. Then keep one account from filling a whole queue, refuse
an order at the door when it couldn't be handled in time, and let cancels go ahead of new orders.

## The story

On a morning of bad news, one of Tally & Bell's account partitions gets twice the orders its single writer can
handle. Nothing fails. Orders simply wait, up to 12 seconds, and fill at prices their customers never saw. leo
taps Cancel a second after the bell, and his cancel waits 2.6 seconds behind new orders while his order fills. A
single customer's trading script is sending 400 orders a second into the same queue. The extra servers added in a
hurry are ready five minutes after it is all over.

## What it builds

| Part | What it shows |
|---|---|
| Thirty seconds of one partition | A writer that handles 500 orders a second, arrivals of up to 1,800, and one script sending 400 a second |
| The queue as it ran | Everything accepted, and a 12-second wait |
| Four changes, added one at a time | Splitting the partition before the open, a limit for each account, a check at the door, and a lane for cancels |
| The autoscaler | When its new servers were ready, and when the queue had already emptied |

## Run it

```bash
python3 opening_burst.py
dotnet run OpeningBurst.cs
```

Both print the same output.

## What it prints

```
partition 17, 9:30:00 to 9:30:30, one writer at 500 orders a second
                               accepted   busy  limited   p99 wait      worst leo cancel
  one queue (as it ran)          17,600      0        0  12,172 ms  12,203 ms   2,604 ms
  + split partitions at 9:00     12,800      0        0   4,592 ms   4,604 ms   1,204 ms
  + per-account rate limit        5,019      0    7,781     480 ms     482 ms     462 ms
  + admission control             4,803    216    7,781      50 ms      50 ms      52 ms
  + cancels first                 4,803    216    7,781      50 ms      52 ms       0 ms

CPU autoscaler: new servers ready at 9:35:40; partition 17 had drained by 9:30:35.2
```

Read down the "p99 wait" column: 12,172 ms, 4,592 ms, 480 ms, 50 ms, 50 ms. Splitting the partition helps and
still leaves waits of seconds. The limit for each account turns away 7,781 of the script's orders and brings the
wait under half a second. The check at the door caps every wait at 50 ms, at the price of 216 orders told to try
again. The lane for cancels takes leo's cancel from 52 ms to none. The last line is the autoscaler, five minutes
late.

## How it works

- **Time** moves a millisecond at a time. The writer takes 2 ms for each order.
- **Splitting** halves the customers' orders that reach this partition.
- **The limit for each account** is a token bucket: 10 tokens a second, 20 at most. An order with no token is
  turned away.
- **The check at the door** estimates the wait as the orders ahead times 2 ms. Over 50 ms, a new order is refused
  at once.
- **The cancel lane** is a second queue, served before the main one.
- **The columns:** accepted, refused as busy, turned away by the limit, the wait that 99% of orders beat, the
  worst wait, and how long leo's cancel waited.

## Try it

Set `BUDGET_MS` to `10` and then to `200`. How many orders are refused as busy, and what happens to the wait?
Then give the script a limit of 50 orders a second and see how much of the partition one account can take.
