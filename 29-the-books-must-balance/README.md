# 29 · The books must balance

## The idea

A brokerage and its clearing firm both keep records of the same customers' shares, built from different streams
of events. Every night the two are compared. A difference means one side missed something. The clearing firm's
file is evidence, not an instruction: check the file before trusting it, compare every line, open a case for
each difference, find the cause, and correct the side that is wrong with a new entry. Never overwrite your
numbers to make the report agree.

## The story

An exchange cancels four seconds of trades after the close. Tally & Bell doesn't hear of it that evening, so its
books still show seven customers holding shares they never bought. The nightly comparison with the clearing firm
finds the seven differences. An engineer, with the next open hours away, sets the seven positions to the clearing
firm's numbers. The report goes green. The customers' cash still shows what they paid for the shares, the
positions no longer show the shares, and nothing says why. Two weeks later the clearing firm sends the wrong
day's file by mistake.

## What it builds

| Part | What it shows |
|---|---|
| One trading day | 2,002 accounts and 3,101 fills from a fixed seed, with 7 cancelled by the exchange after the close |
| The nightly comparison | 6,006 lines, and the 7 that differ |
| The wrong fix | Positions overwritten to match, and what that breaks |
| Another night: yesterday's file sent again | 2,453 differences that aren't real, and the one check that catches it |
| The right way | The file checked, a case for each difference, corrections as entries |

## Run it

```bash
python3 reconcile.py
dotnet run Reconcile.cs
```

Both print the same output.

## What it prints

```
Tuesday: 2,002 accounts, 3,101 fills, 7 busted by the exchange after the close

1. Tuesday night: our positions vs the clearing firm's file (6,006 rows)
  matched 5,999, breaks 7
    TB-2002  LDLM  ours  315  theirs  300  diff +15
    TB-3075  LDLM  ours  137  theirs   97  diff +40
    TB-3300  LDLM  ours  445  theirs  380  diff +65
    TB-3302  LDLM  ours   45  theirs    0  diff +45
    TB-3486  LDLM  ours  132  theirs  122  diff +10
    TB-3586  LDLM  ours   90  theirs    0  diff +90
    TB-4699  LDLM  ours  235  theirs  190  diff +45

2. The wrong fix: UPDATE our positions to match their file
  breaks after the update: 0
  positions that no longer match the journal: 7
  cash paid for shares the positions no longer show: $13,643.85
  entries explaining the change: 0

3. Another night: the clearing firm resends the previous day's file by mistake
  compared anyway: 2,453 breaks; 'make ours match' would rewrite 2,453 positions
  checked first:
    FAIL  business date is today
    pass  sender is the clearing firm
    pass  row count matches the trailer
    pass  quantities add up to the trailer total
    pass  no duplicate account and symbol
    pass  every account and symbol is known
    pass  row count within 5% of yesterday's
  -> file quarantined, clearing firm asked to resend; nothing compared

4. The right way, on Tuesday's file
  file checks: 7 of 7 pass
  TB-2002  LDLM  -15 shares  $661.50 back  BRK-001 reverses F-02365 (exchange bust)
  correcting entries posted: 7 (each points at its case)
  breaks after corrections: 0
  cases: 7 closed, 0 open; positions edited by hand: 0
  cash returned to customers: $13,643.85
```

All seven differences are in one stock and point the same way, which is a clue in itself. Overwriting the
positions gets to no differences, and leaves $13,643.85 of customers' cash paid for shares the positions no
longer show, with no entry to explain it. The file sent by mistake passes six checks of seven: it is a real
file, only the wrong day's. Done properly, the night ends at no differences as well, and every change has a case
and two sides: shares out, cash back.

## How it works

- **Our positions** are the opening positions and every entry in our journal.
- **The clearing firm's file** has one line for each account and stock, and a last line giving the number of
  lines and the total of the quantities. It leaves out the cancelled trades.
- **`compare`** looks at every account and stock on either side and lists those whose quantities differ.
- **`file_checks`** asks seven questions of a file before it is compared: the date, the sender, the count, the
  total, duplicates, unknown accounts, and whether its size is near yesterday's.
- **A correction** is an entry that reverses the cancelled fill: the shares out and the cash back, with the
  case's number in its note.

## Try it

In `build_day`, leave one fill that wasn't cancelled out of the clearing firm's file, as though the clearing
firm had missed it. Run it again. Which case is "not explained", and what should happen to it?
