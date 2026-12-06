# 16 · The stock split at midnight

## The idea

When a company splits its shares two for one, every holder's position has to double overnight, exactly once. A
job that multiplies can't simply be run again after a crash, because multiplying twice gives a different answer.
So the job records, for each account, that it has been done, in the same step as the change. It finds the
security by an identifier that can't be confused with another company's, and it keeps each purchase's total cost,
which a split doesn't change.

## The story

Ladle & Loom splits its shares 2-for-1, effective at Monday's open. The job that applies the split starts at
midnight, loses its database connection at 00:41 with about 19,000 of 31,400 accounts done, and is run again from
the start. Those 19,000 accounts now have four times their shares. The job found the stock by its ticker, `LDLM`,
which a mining company on another board also uses, so 212 of its holders were doubled too. And everyone's cost
figures have quietly lost a few cents.

## What it builds

| Part | What it shows |
|---|---|
| Four accounts and one open order | maya, leo, a third holder, and a holder of the other company with the same ticker |
| A naive job that crashes and is rerun | Positions multiplied twice, the wrong company split, cents lost from the cost |
| A job that can be rerun | A mark for each account, the security found by its identifier, total cost kept |
| maya's position by date | 164 shares on Friday and 328 on Monday, both true |

## Run it

```bash
python3 split_job.py
dotnet run SplitJob.cs
```

Both print the same output.

## What it prints

```
corporate action CA-0311: Ladle & Loom splits 2-for-1, effective at Monday's open
  the file names ISIN CA0000LDLM07 -> instrument INS-0417 (LDLM, main board)

naive job: match on ticker, halve price per share, crash after 2 accounts, rerun from the start
  TB-1001  LDLM   164 ->  656 shares   cost $6,864.25 -> $6,864.00
  TB-2002  LDLM  1000 -> 4000 shares   cost $38,750.00 -> $38,720.00
  TB-3001  LDLM    15 ->   30 shares   cost $660.00 -> $660.00
  TB-5150  LDLM   500 -> 1000 shares   cost $420.00 -> $420.00   <- a different company (Lode Lime Mining)
  leo's good-till-cancelled buy: 100 @ $38.00 -> 400 @ $9.50

idempotent job: match on instrument ID, keep total cost, mark each account, same crash and rerun
  TB-1001  LDLM   164 ->  328 shares   cost $6,864.25 -> $6,864.25
  TB-2002  LDLM  1000 -> 2000 shares   cost $38,750.00 -> $38,750.00
  TB-3001  LDLM    15 ->   30 shares   cost $660.00 -> $660.00
  TB-5150  LDLM   500 ->  500 shares   cost $420.00 -> $420.00   <- a different company (Lode Lime Mining)
  leo's good-till-cancelled buy: 100 @ $38.00 -> 200 @ $19.00
  the rerun: 2 accounts skipped (already applied), 1 applied

maya's LDLM by date (the split is a dated entry, not an edit)
  Friday close:  164 shares, cost $6,864.25, $41.8552 a share
  Monday open:   328 shares, cost $6,864.25, $20.9276 a share
  lots: 80 @ $20.6000, 80 @ $20.6000, 50 @ $20.5250, 30 @ $20.6000, 48 @ $20.5000, 40 @ $23.5000
```

In the first block maya goes from 164 shares to 656 and leo from 1,000 to 4,000: the two accounts the job had
reached before the crash were split again by the rerun. leo's order becomes 400 at $9.50. `TB-5150`, which holds
a different company, is doubled. And leo's cost falls by $30. In the second block the same crash and the same
rerun give 328 and 2,000, the order becomes 200 at $19.00, the other company is untouched, and no cost changes
by a cent.

## How it works

- **The action** names the security by its ISIN, an international identifier. The job looks up the internal
  instrument ID for that ISIN and matches positions on it.
- **The naive job** matches on the ticker, works out a price per share, halves it, and multiplies back. It keeps
  no record of which accounts it has finished.
- **The other job** keeps a set of (action, account) pairs. An account already in the set is skipped. Otherwise
  the quantity of each purchase is multiplied, its total cost is left alone, and the pair is added.
- **The split is an entry with a date:** "+164 shares, effective Monday's open". Friday's position is still 164.
- **Both jobs crash** after two accounts and are run again from the start.

## Try it

Change the ratio to `3` and add a purchase of 25 shares. Then think about a 3-for-2 split: what happens to 25
times 1.5 shares, and what would you pay the customer for the half?
