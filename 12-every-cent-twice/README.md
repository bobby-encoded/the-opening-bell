# 12 · Every cent, twice

## The idea

A record of money has to be a fact written down when it happened. If a balance is worked out afresh from old
trades each time someone asks, then changing the code changes the past. A ledger fixes that. Every movement is
written once, as entries that add to zero: what leaves one account arrives in another. Nothing is edited
afterwards. A mistake is put right with a new entry, dated today, and a balance is the sum of the entries.

## The story

Tally & Bell fixes a small bug in how it rounds a fee on sales. The next morning leo's February statement, sent
weeks ago, no longer matches what the app shows for the same date. It is 13 cents out, and so are 38,214 other
accounts. Nothing recorded what he was actually charged in February. The balance was a calculation over his
trades, run with whatever fee code is live today.

## What it builds

| Part | What it shows |
|---|---|
| Two months of leo's orders | 52 orders and 105 fills, from a fixed seed |
| No ledger | January and February balances that move when the fee code changes |
| A double-entry ledger | The same balances before and after the fix, and the refund as one new entry |
| An entry edited in place | The check that every entry adds to zero, catching it |

## Run it

```bash
python3 ledger.py
dotnet run Ledger.cs
```

Both print the same output.

## What it prints

```
leo's account TB-2002, Jan 02 to Mar 03: 52 orders, 26 sells, 105 fills

1. no ledger: the balance is rebuilt from trades with today's code
  Jan 31 statement, as sent:      $36,164.16
  Jan 31, shown after the fix:    $36,164.23   moved +$0.07, no entry explains it
  Feb 28 statement, as sent:       $6,848.68
  Feb 28, shown after the fix:     $6,848.81   moved +$0.13, no entry explains it

2. double-entry ledger: written once, as charged, never edited
  Jan 31 balance, before and after the fix:  $36,164.16  (unchanged)
  Feb 28 balance, before and after the fix:   $6,848.68  (unchanged)
  Mar 04 correction, a new entry:  fee refund: rounding, Jan 02 to Mar 03
      customer:TB-2002:cash     +$0.17
      firm:fees                 -$0.17
  balance now: $11,850.22 + $0.17 = $11,850.39
  133 transactions, 266 entries; all entries add to $0.00

3. someone edits one entry in place (UPDATE ledger SET amount = ...)
  all entries add to $0.25   <- the nightly check that every entry adds to zero catches it
```

Without a ledger, a correct fix to today's rounding moves January by 7 cents and February by 13, and nothing
explains why. With a ledger the past doesn't move. The 17 cents leo was overcharged comes back as one visible
entry on 4 March, taken from the firm's fee account. And when someone edits a single entry, the whole ledger no
longer adds to zero.

## How it works

- **The fee** is a tiny share of each sale. The old rule rounded up on every fill. The new rule rounds once for
  each order.
- **Without a ledger**, the balance on a date is worked out from the orders with whichever fee rule is passed in.
- **`post`** takes a date, a note and a list of account and amount pairs. It refuses any transaction whose amounts
  don't add to zero.
- **A balance** is the sum of one account's entries up to a date.
- **The refund** is a transaction of two entries: 17 cents to leo's cash, and 17 cents from the firm's fees.
- **The check** adds up every entry in the ledger. It must be zero.

## Try it

In the third part, change both entries of one transaction by the same 25 cents in opposite directions. The total
still adds to zero. What would catch that?
