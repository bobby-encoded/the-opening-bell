# 24 · Trading halted

## The idea

Exchanges stop trading on purpose: one stock for five minutes when its price moves too fast, or the whole market
when it falls too far. These are normal events with published rules. A broker has to hear about a halt before
it handles its next order, and has to say no to orders for a halted stock. Holding them until trading resumes
feels kind and isn't. The price will be different when it reopens, and every held order goes out at once.

## The story

A stock jumps and the exchange pauses it for five minutes. Tally & Bell's quote screens say "Halted" within
milliseconds. Its order path checks a list that is refreshed once a minute, so for 25 seconds it keeps sending
orders that bounce. To spare customers the rejections, someone has halted orders held and sent at the reopen. The
next day a hundred market buys, placed at $26.95 on the screen, all go out in the same instant at $28.58.

## What it builds

| Part | What it shows |
|---|---|
| A five-minute pause and a hundred market buys | A status list refreshed every minute, with orders held for the reopen |
| The same pause with the status applied as it arrives | Every order during the pause rejected at once |
| The US rules for stopping the whole market | Six falls at six times of day, and what each one does |
| A market-wide halt reaching 64 partitions | How long the slowest keeps trading, with a refreshed copy and with an event |

## Run it

```bash
python3 halts.py
dotnet run Halts.cs
```

Both print the same output.

## What it prints

```
part 1: KTWK paused 10:41:00 to 10:46:00, 100 market buys arrive during the pause
  status cached for 60 s, queue until the reopen:
    sent into the pause, bounced by the exchange: 9
    queued until the cache saw the reopen:        100 (9 of them after it had reopened)
    all sent at once at:                          10:46:25
    paid $28.58 a share, had seen $26.95:         $16,676.53 more in total
    leo's 200 shares:                             $5,716.00 (he saw $5,390.00)
  status as an event, reject while halted:
    rejected at once with "KTWK halted":          100
    sent into the pause or queued:                0
    sent after the reopen, at the new price:      10

part 2: market-wide circuit breakers (S&P 500 drop from yesterday's close)
   6.9% at 10:00  ->  no halt
   7.2% at  9:38  ->  level 1: halt 15 minutes
   7.6% at 15:31  ->  level 1: after 15:25, no halt
  13.4% at 11:02  ->  level 2: halt 15 minutes
  13.1% at 15:40  ->  level 2: after 15:25, no halt
  20.1% at 14:00  ->  level 3: closed for the rest of the day

part 3: a market-wide halt reaching 64 account partitions
  each partition refreshes a cached copy: slowest stops after 59 s, 11,088 orders accepted while halted
  halt applied as an event:               slowest stops after  0 s, 0 orders accepted while halted
```

The refreshed list is wrong at both ends of the pause: nine orders are sent into it at the start, and nine more
are held after it has ended. The hundred held orders then go out together and pay $16,676.53 more than their
customers had seen. With the status applied as it arrives, all hundred are rejected at once with a reason, and
ten later orders go out normally, from customers who could see the new price. In the last part, a market-wide
halt takes up to 59 seconds to reach every partition by refreshing, and no time at all as an event.

## How it works

- **Orders** arrive through the pause and just after it, from a fixed seed.
- **The first design** looks at a status that is refreshed every 60 seconds, and holds an order when that status
  says halted. Held orders are all sent when the refreshed status says trading again.
- **The second design** takes the halt and the resume as events, applies each before the next order, and rejects
  while halted.
- **`market_wide`** is the US rule for the whole market: falls of 7%, 13% and 20% from the previous close, with
  the first two ignored after 15:25.
- **The last part** gives each of 64 partitions a refresh at a different moment in the minute.

## Try it

Change `CACHE_REFRESH` to `5`. How many orders still bounce, and how many are still held after the reopen? Then
ask whether "every 5 seconds" is good enough for a halt of the whole market across 64 partitions.
