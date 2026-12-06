# 01 · The quotes come in before anyone's awake

## The idea

An exchange doesn't send the whole list of prices every time something changes. It sends the full picture once and
then a stream of small changes, and you keep your own copy by applying each one. That only works if you apply every
change, once, in order. Miss one and your copy is wrong for good, with nothing to tell you. So every message carries
a number, and a gap in the numbers means: stop trusting the price, and rebuild.

## The story

Ladle & Loom publishes good results at 7:00 and its shares jump from about $38 to about $41. One message, the one
that removes the old $38.10 offer, never reaches Tally & Bell. For the rest of the morning the app shows a price
that no longer exists, and the check that protects customers from typing mistakes rejects sensible orders because
they look 8% away from the market.

## What it builds

| Part | What it shows |
|---|---|
| A small feed | Three symbols, 2,000 messages from 6:00 to 9:20, with message 600 lost and message 1,200 sent twice |
| A handler that applies whatever arrives | A book that is wrong at 9:20, and no alert |
| A handler that checks the numbers | The gap noticed, the channel marked stale, a snapshot loaded, buffered messages replayed |
| A price check on one order | The same buy rejected with the bad book and accepted with the good one |

## Run it

```bash
python3 quotes.py
dotnet run Quotes.cs
```

Both print the same output.

## What it prints

```
A toy feed for 3 symbols: 2,000 messages from 6:00 to 9:20, one every 6 seconds
Message 600 (7:00:00) is lost on the way. It removed LDLM's $38.10 ask when the results came out.

1. apply every message that arrives
  LDLM  bid $41.00 x 700    ask $38.10 x 400     <- crossed: the bid is above the ask
  KTWK  bid $18.85 x 1500   ask $18.90 x 900
  XNAM  bid $52.30 x 1800   ask $52.32 x 2000
  books that match the exchange at 9:20:00: 2 of 3, and no alert fired
  maya's buy 40 LDLM at $41.20, 5% price check: rejected, too far from the market (8.1% above the $38.10 ask)

2. check sequence numbers, recover from a snapshot
  7:00:06  expected message 600, got 601: gap, channel marked stale
  7:00:30  snapshot as of message 604 arrives; 1 buffered message replayed after it; channel live again
  stale for 24 seconds: quotes shown as stale, market orders paused
  8:00:00  message 1,200 arrived twice; the second copy is ignored
  LDLM  bid $41.00 x 700    ask $41.15 x 400
  KTWK  bid $18.85 x 1500   ask $18.90 x 900
  XNAM  bid $52.30 x 1800   ask $52.32 x 2000
  books that match the exchange at 9:20:00: 3 of 3
  maya's buy 40 LDLM at $41.20, 5% price check: accepted (0.1% above the $41.15 ask)
```

In the first run 1,999 of 2,000 messages arrived and one book is still wrong more than two hours later. The bid is
above the ask, which can't happen on a real exchange. In the second run the handler sees 601 where it expected 600,
stops trusting the channel for 24 seconds, and ends with all three books right. The duplicate at 8:00 is dropped
by the same check.

## How it works

- **The feed:** each message has a sequence number, a symbol, a side, a price and a size. A size of zero removes
  that price.
- **The first handler** applies every message it receives.
- **The second handler** keeps the number it expects next. A lower number is a duplicate and is dropped. A higher
  number is a gap: the channel is marked stale and arriving messages are buffered.
- **The snapshot** arrives a few messages later, labelled with the number it is correct as of. The handler loads
  it, replays the buffered messages with higher numbers, and goes live.
- **The price check** rejects a buy more than 5% above the best offer.

## Try it

Change `LOST` to a message that only changes a size (any number other than 600 to 603). The first handler is still
wrong, but nothing is crossed, so nothing on screen shows it. Then set `SNAPSHOT_DELAY` to 40 and see how long the
channel stays stale.
