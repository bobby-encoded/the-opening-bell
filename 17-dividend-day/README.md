# 17 · Dividend day

## The idea

A dividend is paid to whoever owned the shares on one particular evening, the record date, and the money arrives
days or weeks later. Owning means settled, and a trade settles a business day after it is made. So the list of who
gets paid has to be taken on the record date, from settled positions, and kept. Working it out on the day the money
arrives pays the wrong people.

## The story

Ladle & Loom pays its first dividend, 30 cents a share. Tally & Bell's job runs on the payment date and pays
everyone who holds the shares that morning. leo sold 150 of his 2,000 shares on the record date and is paid for 1,850.
A customer who bought on the record date is paid for shares that weren't theirs yet. Another who sold a week later
gets nothing. And the amount paid out doesn't match what the company sent.

## What it builds

| Part | What it shows |
|---|---|
| Five accounts and four trades around the record date | Who really owned the shares that evening |
| Three ways to decide who is paid | Holders on the payment date, buyers by the record date, and settled holders on the record date |
| A check against the money received | Whether what we pay equals what the company paid us |
| Tax and a second run | Tax held back for a customer who lives abroad, and a job that runs twice and pays once |

## Run it

```bash
python3 dividend.py
dotnet run Dividend.cs
```

Both print the same output.

## What it prints

```
LDLM pays $0.30 a share. Record date: Fri (day 3). Paid: day 13. Trades settle one business day later.
  day  2 (Thu)  TB-1001  buys 40
  day  3 (Fri)  TB-4410  buys 100
  day  3 (Fri)  TB-2002  sells 150
  day  8 (Fri)  TB-4477  sells 60

1. pay whoever holds the shares on the day the dividend is paid
  TB-1001   320 shares    $96.00
  TB-2002  1850 shares   $555.00   should be $600.00
  TB-4410   100 shares    $30.00   should be $0.00
  TB-4477     0 shares     $0.00   should be $18.00
  TB-5120   300 shares    $90.00
  paid $771.00, received from the issuer $804.00, difference -$33.00; accounts paid wrongly: 3
  tax withheld $0.00, tax due $22.50

2. pay whoever had bought by the record date, settled or not
  TB-1001   320 shares    $96.00
  TB-2002  1850 shares   $555.00   should be $600.00
  TB-4410   100 shares    $30.00   should be $0.00
  TB-4477    60 shares    $18.00
  TB-5120   300 shares    $90.00
  paid $789.00, received from the issuer $804.00, difference -$15.00; accounts paid wrongly: 2
  tax withheld $0.00, tax due $22.50

3. who had settled shares at the close of the record date, saved that night, paid from the saved rows
  TB-1001   320 shares    $96.00
  TB-2002  2000 shares   $600.00
  TB-4477    60 shares    $18.00
  TB-5120   300 shares    $90.00   tax withheld $22.50, paid $67.50
  owed $804.00, received from the issuer $804.00, difference $0.00
  to customers $781.50 + to the tax authority $22.50 = $804.00
  the job runs again by mistake: 4 payments the first time, 0 the second
```

The first two rules get the total wrong as well as the people, and that is the useful part: the company paid
$804.00, so any rule that pays out a different amount is wrong before you look at a single account. The third rule
pays out exactly what came in, splits one payment between the customer and the tax authority, and does nothing
when it is run a second time.

## How it works

- **Days** are business days, numbered. Day 3 is the record date. A trade made on day N settles on day N + 1.
- **`traded_position`** counts a trade from the day it is made. **`settled_position`** counts it from the day it
  settles. The difference between the two is the whole chapter.
- **Received from the issuer** is 30 cents for every share that was settled in our customers' names at the close of
  the record date. That is what the company's own list says.
- **The snapshot** is taken on the record date: one row per account with the event, the shares and the customer's
  tax status. The payment job reads those rows and nothing else.
- **Paying once:** each payment is remembered by event and account, so a second run finds nothing left to pay.
- **Tax:** 25% is held back for the customer who lives outside Canada. The rate is a setting per tax status here. A
  real system reads it from the customer's country and the tax treaty that applies.

## Try it

Move `TB-4410`'s purchase from day 3 to day 2 and run it again: one day earlier, and they are owed $30.00. Then make
`TB-2002` short 50 shares on the record date (opening 0, a sale of 50 on day 2). A short seller owes the dividend
to whoever lent the shares, so the payment should be negative. What does each design do?
