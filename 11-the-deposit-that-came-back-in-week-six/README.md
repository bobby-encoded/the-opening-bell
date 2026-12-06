# 11 · The deposit that came back in week six

## The idea

A deposit that has settled is not always final. When a brokerage pulls money from a customer's bank account, the bank
can take it back long after it arrived, if the account holder says they never agreed to it. A wire or an instant
payment can't be taken back at all. So how long money can still come back depends on the rail it arrived by, and a
hold that ends when the money arrives ends too early.

## The story

Tally & Bell holds a new deposit for five days and then treats it as the customer's own. A customer pulls $2,400 from
their bank, waits out the hold, and withdraws all of it. Six weeks later they tell their bank the debit was never
authorised. The bank takes the $2,400 back from Tally & Bell. The customer has now had the money twice, and the code
that handles returns can't find a pending deposit to return.

## What it builds

| Part | What it shows |
|---|---|
| Four accounts over one quarter | An established customer, a customer who wires money in, a new honest customer, and one who will dispute their own deposit |
| Three designs | A five-day hold, a hold for the whole return window, and a design that knows which rail each deposit came by |
| An exposure report | How much money can still come back on a given day, and how much of it has already been paid out |

## Run it

```bash
python3 finality.py
dotnet run Finality.cs
```

Both print the same output.

## What it prints

```
Four accounts, one quarter. TB-3107 will dispute its own deposit on day 41.

1. hold five days, then the deposit is final
  day  1  TB-2002  asks for  $5,000.00  refused, nothing available
  day  7  TB-1001  asks for    $600.00  paid
  day  9  TB-3107  asks for  $2,400.00  paid
  day 10  TB-3108  asks for    $300.00  paid
  day 41  TB-3107  bank takes back $2,400.00: no pending deposit to return: sent to a manual queue, written off
  day 92  TB-3108  asks for    $500.00  paid
  the firm is out $2,400.00; honest withdrawals refused: 1

2. hold every deposit for 90 days
  day  1  TB-2002  asks for  $5,000.00  refused, nothing available
  day  7  TB-1001  asks for    $600.00  refused, nothing available
  day  9  TB-3107  asks for  $2,400.00  refused, nothing available
  day 10  TB-3108  asks for    $300.00  refused, nothing available
  day 41  TB-3107  bank takes back $2,400.00: reversed with a new entry
  day 92  TB-3108  asks for    $500.00  paid
  the firm is out $0.00; honest withdrawals refused: 3

3. finality by rail, a limit on money that can still come back
  day  1  TB-2002  asks for  $5,000.00  paid
  day  7  TB-1001  asks for    $600.00  paid
  day  9  TB-3107  asks for  $2,400.00  refused, takes the $250.00 on offer
  day 10  TB-3108  asks for    $300.00  refused, takes the $250.00 on offer
  day 41  TB-3107  bank takes back $2,400.00: reversed with a new entry, account restricted
  day 92  TB-3108  asks for    $500.00  paid
  the firm is out $250.00; honest withdrawals refused: 1

Money that can still come back, day 10 (design 3)
  TB-1001  can come back  $1,000.00   already paid out against it  $600.00
  TB-2002  can come back      $0.00   already paid out against it    $0.00
  TB-3107  can come back  $2,400.00   already paid out against it  $250.00
  TB-3108  can come back    $800.00   already paid out against it  $250.00
  total    can come back  $4,200.00   the most the firm can lose   $1,100.00
```

The five-day hold loses the whole $2,400, and it also refuses a wire that could never have come back. Holding
everything for 90 days loses nothing and refuses every honest customer. The third design pays the wire at once, pays
the established customer, and caps what a new account can take out early at $250. It still loses $250. That is the
price it chose, and the report says so before it happens.

## How it works

- **Rails:** each deposit records how it arrived. A pulled deposit (a pre-authorised debit) can come back for 90
  days. A wire or an instant payment can't come back, so its window is zero.
- **Design 1** subtracts deposits younger than five days from what can be withdrawn, whatever the rail. A return that
  arrives after that finds nothing to undo.
- **Design 2** does the same with 90 days.
- **Design 3** splits the balance into money that is final and money that can still come back. Final money can
  always leave. Money that can still come back can leave up to the account's trust: the total of its past pulled
  deposits that stayed, or $250 for an account with no history.
- **A return** is a new entry that takes the money back out. The original deposit is not edited.
- **Days** are calendar days here. Business days, cut-off times and holidays have a chapter of their own.

## Try it

Set `NEW_ACCOUNT_TRUST` to `0` and see what the firm loses and who is refused. Then change `TB-3107`'s deposit rail to
`"instant"` and run it again: the dispute on day 41 can no longer happen on that rail, so remove the return event too.
