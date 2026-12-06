# 14 · When a position turns against you

## The idea

A customer who borrows to buy shares must keep a minimum share of the position as their own money. Whether they
do changes every time the price changes. A job that checks every account on a timer is blind for as long as its
interval. So do the work when the price moves, and only for the accounts that hold that stock. And when the firm
has to sell a customer's shares, it should sell only enough, for the accounts most at risk first, at a steady
pace.

## The story

Ladle & Loom's shares fall 18% in an hour. Tally & Bell checks its margin accounts every 30 minutes. leo's
account dips under the minimum at 10:34, when $45 would have put it right. Nobody tells him until 11:00, by which
time he needs $2,775. At 11:00 the check also finds every account that is too far gone, all at once, and sells
their whole positions at market in the same minute, which pushes the price down further.

## What it builds

| Part | What it shows |
|---|---|
| One hour of a falling price | $50.00 to $41.00, a minute at a time |
| 3,000 margin accounts | From a fixed seed. 1,139 of them hold the stock |
| A sweep every 30 minutes | How long accounts sit below the minimum, and what the forced sales look like |
| Work on each price change | The same accounts found at once, and sold from carefully |
| leo's account | The same call, 26 minutes apart |

## Run it

```bash
python3 margin.py
dotnet run Margin.cs
```

Both print the same output.

## What it prints

```
LDLM falls from $50.00 to $41.00 between 10:05 and 11:05
3,000 margin accounts, 1,139 hold LDLM; minimum 30% equity, forced sale below 20%

1. sweep every 30 minutes (10:30, 11:00, 11:30), reading every account
  accounts below the minimum:       471
  minutes below before the call:    average 13.3, worst 27
  forced sales:                     157 accounts, 81,686 shares (everything)
  most forced sales in one minute:  121
  work:                             3 sweeps x 3,000 = 9,000 account reads
  to call within a minute instead:  91 sweeps x 3,000 = 273,000 account reads

2. recompute on every price change, only for accounts that hold LDLM
  accounts below the minimum:       471
  minutes below before the call:    average 0.0, worst 0
  forced sales:                     157 accounts, 35,784 shares (only enough for 35%)
  most forced sales in one minute:  25 (pace limit 25)
  work:                             68,340 in-memory updates, spread over the hour

leo, TB-2002: 1,000 LDLM, $32,000.00 borrowed
  falls below the minimum at 10:34
  sweep:       call at 11:00, deposit needed $2,775.00
  incremental: call at 10:34, deposit needed $45.00
```

Both designs find the same 471 accounts. The sweep finds them 13 minutes late on average and 27 at worst. Both
have to sell from the same 157 accounts. The sweep sells all 81,686 of their shares, 121 accounts in a single
minute. The other design sells 35,784, never more than 25 accounts in a minute. And leo's call asks for $45 or
for $2,775, depending only on when it is made.

## How it works

- **Equity** is the shares at the current price, less the loan. An account is below the minimum when equity is
  under 30% of the shares' value, and below the floor under 20%.
- **The sweep** looks at every account at minutes 30, 60 and 90. Accounts below the floor are sold out entirely.
- **The other design** looks at the holders of the stock whenever its price changes. An account that crosses the
  minimum is called at once. One that crosses the floor joins a queue.
- **The queue** is sorted with the worst-off first. Each minute at most 25 accounts are sold from, and each sale
  is only enough to bring that account back to 35%.
- **"Work"** counts account reads for the sweep and in-memory updates for the other design.

## Try it

Set `PACE` to `1_000` and `TARGET` to `100`. How close does the second design come to the sweep's selling, and
what is still better about it? Then work out by hand the price at which leo's account crosses 30%, and check it
against the 10:34 in the output.
