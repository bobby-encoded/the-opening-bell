# 30 · Whose money is it?

## The idea

A brokerage holds money and shares that belong to its customers. It has to be able to show, every day, that what it
owes them is really there: the cash in a bank account kept apart from its own, and the shares where it can reach
them. Comparing two totals doesn't show that. Timing differences make the totals disagree every day, so the check
gets a tolerance, and a real shortfall hides inside it. Matching line by line, and explaining every line left over,
does.

## The story

Tally & Bell compares what it owes customers with the balance of the client bank account each morning, and passes
the check if they agree within $75,000, because deposits and withdrawals in transit are always worth about that.
Someone in finance pays a $40,000 supplier invoice from the client account by mistake. The check passes that day,
and the next, and the next.

## What it builds

| Part | What it shows |
|---|---|
| Three days of a customer ledger and a bank statement | Deposits and withdrawals that reach the bank a day later, one that never does, and one bank line with no customer behind it |
| A check on totals | The same three days passing a tolerance |
| A check on lines | Every difference split into "on its way" and "unexplained", with each item's age |
| A count of shares | Shares customers own outright against shares the firm can put its hands on |

## Run it

```bash
python3 client_money.py
dotnet run ClientMoney.cs
```

Both print the same output.

## What it prints

```
Client money over three days. The check passes if the totals agree within $75,000.00.

1. compare two totals, with a tolerance for money in transit
  day 1  owed to customers $2,484,300.00   in the client bank account $2,427,500.00   difference -$56,800.00   pass
  day 2  owed to customers $2,542,300.00   in the client bank account $2,485,000.00   difference -$57,300.00   pass
  day 3  owed to customers $2,533,400.00   in the client bank account $2,468,000.00   difference -$65,400.00   pass

2. match every line by its reference, and explain what is left
  day 1  difference -$56,800.00 = on its way -$16,800.00 + unexplained -$40,000.00
         DEP-501    $31,200.00  in our ledger, not at the bank, 0 day(s) old
         DEP-506     $4,300.00  in our ledger, not at the bank, 0 day(s) old
         WD-301    -$18,700.00  in our ledger, not at the bank, 0 day(s) old
         INV-7731  -$40,000.00  at the bank, not in our ledger   <- no customer behind it: alert now
         the firm pays $40,000.00 into the client account from its own money; it arrives tomorrow
  day 2  difference -$17,300.00 = on its way -$17,300.00 + unexplained $0.00
         DEP-506     $4,300.00  in our ledger, not at the bank, 1 day(s) old
         DEP-503    $22,000.00  in our ledger, not at the bank, 0 day(s) old
         WD-303     -$9,000.00  in our ledger, not at the bank, 0 day(s) old
  day 3  difference -$25,400.00 = on its way -$25,400.00 + unexplained $0.00
         DEP-506     $4,300.00  in our ledger, not at the bank, 2 day(s) old   <- older than a day: alert
         DEP-505    $27,500.00  in our ledger, not at the bank, 0 day(s) old
         WD-305     -$6,400.00  in our ledger, not at the bank, 0 day(s) old

Shares of LDLM
  customers own outright: 560   pledged by margin customers, may be lent: 200
  at the depository in our name: 760   of which lent out: 400   on hand: 360
  shares owned outright that we can't put our hands on: 200   <- recall 200 from the borrower today
```

The totals check passes on all three days with $40,000 of customers' money missing. The line check finds it on day
1: one bank line, `INV-7731`, that matches nothing in the customer ledger. The firm replaces the money the same day.
On day 3 it finds a second, slower problem: `DEP-506`, a deposit the ledger has counted for two days that the bank
has never seen. The last block is the same question asked of shares. Customers own 560 outright and only 360 are
on hand. 400 shares are out on loan and only 200 were allowed to be.

## How it works

- **The ledger** is what Tally & Bell owes customers: an opening balance and each day's deposits and withdrawals,
  each with a reference.
- **The bank statement** is what the bank says is in the client account, line by line, with the same references.
- **The totals check** compares the two balances and passes inside the tolerance.
- **The line check** pairs lines by reference. A line only in the ledger is on its way: normal for a day, an
  alert after that. A line only at the bank has no customer behind it and is an alert at once. When one is found,
  the firm pays the same amount in from its own money, and both lines are marked as explained.
- **The shares:** the depository holds 760 in the firm's name: 560 that customers own outright and 200 that margin
  customers have pledged. Only the pledged 200 may be lent. The firm lent 400, so 200 of the loan came out of
  shares it had no right to lend.

## Try it

Lower `TOLERANCE` until the totals check fails on day 1. Does it fail on days when nothing is wrong? Then add a
bank line for `DEP-506` on day 4 with a different amount and decide what the line check should say.
