# 10 · The deposit that hasn't arrived

## The idea

When a customer deposits by bank transfer, the brokerage has asked the bank for the money. It doesn't have it
yet, and the bank can send the request back unpaid days later. So an account doesn't have one cash balance. It has
several, each answering a different question: what can be traded with, and what can be withdrawn. Both should be
worked out from one list of entries, each with a status. A second balance kept in step by hand will drift.

## The story

Tally & Bell advertises instant deposits: deposit and trade in seconds. maya deposits $1,000 from a bank account
she has since closed, buys shares with it the next morning, and on Friday the bank returns the request. Her cash
account is $984 below zero. She is an honest customer who forgot to update her bank details. The risk team then
finds six accounts that did the same thing on purpose, with bank details that weren't theirs, and withdrew the
proceeds before the deposit came back.

## What it builds

| Part | What it shows |
|---|---|
| One week, two accounts | maya, and an account opened with stolen bank details |
| One cash number | Money that never arrived being traded and withdrawn |
| A second counter kept by hand | Two numbers that disagree within five steps |
| One ledger | Entries with a status, and both balances worked out from them |

## Run it

```bash
python3 funds.py
dotnet run Funds.cs
```

Both print the same output.

## What it prints

```
design 1: one cash number (as built), maya
  Mon 19:40  deposit $1,000.00        credited                     cash $1,000.00, can withdraw $1,000.00
  Tue 09:31  buy 24 LDLM at $41.00    accepted                     cash $16.00, can withdraw $16.00
  Wed 16:00  Tue's trades settle      settled                      cash $16.00, can withdraw $16.00
  Fri 10:00  deposit returned         returned                     cash -$984.00, can withdraw $0.00

design 1: one cash number, an account opened with stolen bank details
  Mon 20:05  deposit $3,000.00        credited                     cash $3,000.00, can withdraw $3,000.00
  Tue 09:35  buy 70 LDLM at $41.00    accepted                     cash $130.00, can withdraw $130.00
  Tue 09:36  buy 24 LDLM at $41.00    rejected                     cash $130.00, can withdraw $130.00
  Wed 09:40  sell all at $41.10       sold for $2,877.00           cash $3,007.00, can withdraw $3,007.00
  Wed 16:00  Tue's trades settle      settled                      cash $3,007.00, can withdraw $3,007.00
  Thu 09:00  withdraw it all          paid $3,007.00               cash $0.00, can withdraw $0.00
  Thu 16:00  Wed's trades settle      settled                      cash $0.00, can withdraw $0.00
  Fri 10:00  deposit returned         returned                     cash -$3,000.00, can withdraw $0.00
  nothing left to sell; the firm is out $3,000.00

design 2: a second counter, kept in step by hand
  deposit $500.00 (pending)   cash $500.00, withdrawable $0.00
  the deposit clears          cash $500.00, withdrawable $500.00
  dividend $3.10              cash $503.10, withdrawable $500.00      the dividend job only knows about cash
  deposit $200.00 (pending)   cash $703.10, withdrawable $500.00
  that deposit is returned    cash $503.10, withdrawable $300.00      subtracted from a number that never had it
  the entries say: $503.10 settled, all of it can be withdrawn

design 3: one ledger, balances projected from it, maya
  Mon 19:40  deposit $1,000.00        pending                      to trade $1,000.00, to withdraw $0.00
  Tue 09:31  buy 24 LDLM at $41.00    accepted                     to trade $16.00, to withdraw $0.00
  Wed 16:00  Tue's trades settle      settled                      to trade $16.00, to withdraw $0.00
  Fri 10:00  deposit returned         returned                     to trade $0.00, to withdraw $0.00, owed $984.00
  her 24 LDLM stay in the account; she can sell them to cover, or deposit $984.00

design 3: one ledger, the stolen-details account
  Mon 20:05  deposit $3,000.00        pending                      to trade $1,000.00, to withdraw $0.00
  Tue 09:35  buy 70 LDLM at $41.00    rejected                     to trade $1,000.00, to withdraw $0.00
  Tue 09:36  buy 24 LDLM at $41.00    accepted                     to trade $16.00, to withdraw $0.00
  Wed 09:40  sell all at $41.10       sold for $986.40             to trade $1,002.40, to withdraw $0.00
  Wed 16:00  Tue's trades settle      settled                      to trade $1,002.40, to withdraw $0.00
  Thu 09:00  withdraw it all          rejected, $0.00 has settled  to trade $1,002.40, to withdraw $0.00
  Thu 16:00  Wed's trades settle      settled                      to trade $1,002.40, to withdraw $2.40
  Fri 10:00  deposit returned         returned                     to trade $2.40, to withdraw $2.40
  the firm is out $0.00
```

With one cash number the stolen-details account deposits $3,000 it doesn't have, trades, withdraws $3,007 on
Thursday, and leaves the firm $3,000 short on Friday. The second counter is wrong twice in five steps. With one
ledger, maya can still trade with her deposit at once, as the app promised. The other account can trade with only
$1,000 of its $3,000 and can withdraw nothing that hasn't settled, and when the deposit is returned the firm has
lost nothing.

## How it works

- **An entry** has a kind (deposit, buy, sell, withdraw), an amount and a status: pending, settled or returned.
- **To trade** adds settled cash, money already committed, sale proceeds on their way, and pending deposits up to
  a limit of $1,000.
- **To withdraw** counts settled money only.
- **Owed** is how far below zero the account is.
- **A returned deposit** changes one entry's status. Every balance follows, because none of them is stored.
- **Trades settle** one business day after they are made.

## Try it

Set `INSTANT_LIMIT` to `250_00`. What happens to maya's Tuesday buy, and to the other account? Then add a settled
dividend entry of $3.10 to the ledger design and check that both balances move without any other change.
