# 19 · What did I pay for this?

## The idea

Statements, history and tax figures are answers worked out from the record of what happened. Each is kept in a
table shaped for reading, built by going through the journal's events in order. Such a table is a copy, and a
copy is right only if every event that changes the answer reaches it. So a reader that meets an event it doesn't
understand must stop, not skip. And when the copy is wrong you don't patch it. You throw it away and build it
again from the first event.

## The story

After Ladle & Loom's 2-for-1 split, maya's March statement says her shares cost $41.86 each. The app says
$20.93. The statement also says she lost $929 on a sale she thought had made a little money. The service that
works out costs for statements reads the journal, and when the new "split" event arrived it didn't recognise the
type, so it skipped it. 31,400 statements are wrong. A hand fix to the table puts the average right and leaves
the stored loss, and everything else, as wrong as before.

## What it builds

| Part | What it shows |
|---|---|
| maya's journal for one stock | Six purchases, the split, and a sale |
| A cost table that skips what it doesn't know | Book cost doubled, a gain turned into a loss |
| One projection rebuilt from the journal | The right figures, two ways: average cost, and oldest purchases first |
| The position on an earlier date | The same replay, stopped sooner |
| An event of an unknown type | A projection that stops and says so |

## Run it

```bash
python3 statements.py
dotnet run Statements.cs
```

Both print the same output.

## What it prints

```
maya's LDLM journal (TB-1001), as the account partition wrote it
  #1  fill    buy  40 @ $41.20
  #2  fill    buy  40 @ $41.20
  #3  fill    buy  25 @ $41.05
  #4  fill    buy  15 @ $41.20
  #5  fill    buy  24 @ $41.00
  #6  fill    buy  20 @ $47.00
  #7  split   2-for-1 (CA-0311)
  #8  fill    sell 48 @ $22.50

statement v1: a cost table that skips events it doesn't know; shares from the positions service
  skipped: #7 split
  LDLM  280 shares  average cost $41.8553  book cost $11,719.47
  realized this year -$929.04   market value at $22.10: $6,188.00   unrealized -$5,531.47

statement v2: one projection, rebuilt from the journal (#1 to #8)
  average cost (Canada)  280 shares  $20.9276 a share  book cost $5,859.73  realized $75.48  unrealized $328.27
  FIFO lots (US)         280 shares  $20.9838 a share  book cost $5,875.45  realized $91.20  unrealized $312.55
    lots left: 32 @ $20.6000, 80 @ $20.6000, 50 @ $20.5250, 30 @ $20.6000, 48 @ $20.5000, 40 @ $23.5000

as of a date (replay up to that event, average cost)
  end of February (#1-#6):  164 shares, book cost $6,864.25, $41.8552 a share
  end of March    (#1-#8):  280 shares, book cost $5,859.73, $20.9276 a share

a projection that meets an event type it doesn't know stops and says so
  stopped at #9: unknown event type 'spinoff' (teach the projection, then rebuild from #1)
```

One skipped event gives three wrong numbers: a book cost of $11,719.47 where it should be $5,859.73, a loss of
$929.04 where there was a gain of $75.48, and a paper loss of $5,531.47 where there was a paper gain. Nothing
crashed, which is why it reached customers. Rebuilt from the journal, the same eight events give the right
figures under both ways of counting cost. And the last line is the behaviour you want from now on: an unknown
event stops the projection at once.

## How it works

- **The journal** is a list of numbered events: purchases and sales, and the split.
- **The first version** handles the events it knows and passes over the rest. It also takes the number of shares
  from somewhere else, so it multiplies a right count by a wrong cost.
- **`project`** goes through the journal in order and keeps a list of purchases still held, each with its
  quantity and total cost.
- **Average cost** pools every purchase into one. **Oldest first** keeps them apart, and a sale uses up the
  oldest.
- **A split** multiplies each quantity and leaves each total cost alone.
- **`upto`** stops the replay at an event number, which gives the position as it was then.
- **`strict`** raises an error on an event type the projection doesn't know.

## Try it

Add a cash dividend event to the journal, and a second split, and teach the projection both. Then run it with
`strict=False` and an unknown event, and see how quietly it goes wrong.
