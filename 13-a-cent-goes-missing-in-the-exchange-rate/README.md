# 13 · A cent goes missing in the exchange rate

## The idea

Money in two currencies goes wrong in three separate ways. Amounts kept as floating-point numbers are never quite the
number you meant. Rounding gives a different total depending on how often you do it. And an amount worked out again
later, with a later exchange rate, is a different amount. The cure for all three is the same habit: whole numbers of
the smallest unit, a currency on every entry, and the rate written down with the conversion when it happens.

## The story

leo buys US-dollar units of an index fund from his Canadian-dollar account, 60 times in a quarter. In March he
downloads his January statement for his tax return and it shows $322.64 more than the copy he downloaded in February.
Nothing in his account changed. The statement works out the Canadian-dollar cost each time it prints, with that day's
rate.

## What it builds

| Part | What it shows |
|---|---|
| 60 orders, 116 fills | The same quarter of buys, from a fixed seed, with a different rate each day |
| Floating-point dollars | A customer who deposits exactly enough and has a payment refused |
| Whole cents, converted when needed | Two totals that differ by rounding, and a statement that changes when it is reprinted |
| A currency on every entry | Each conversion as four entries that add to zero in each currency, with its rate stored |

## Run it

```bash
python3 fx.py
dotnet run Fx.cs
```

Both print the same output.

## What it prints

```
leo's account TB-2002: 60 buys of XNAM.U in US dollars, 116 fills, paid for from Canadian dollars
  shares cost 53,772.01 USD

1. amounts as floating-point dollars
  leo deposits exactly what the 116 fills cost, then pays for each one
  payments refused for not enough money: 1
  balance at the end is exactly zero: no

2. whole cents, rounded on every fill, with the rate looked up when the statement prints
  charged, rounding each of 116 fills      73,925.26 CAD
  charged, rounding each of 60 orders       73,925.28 CAD   differs by -0.02 CAD
  January, as charged        26,181.40 CAD
  January, reprinted         26,504.04 CAD   moved 322.64 CAD with today's rate

3. a currency on every entry, four entries per conversion, the rate stored with it
  FX-001  day 1  rate 1.370445 (desk 16:00 fix)  rounding: half up, once per order
      customer:TB-2002        -419.23 CAD
      firm:fx                  419.23 CAD
      firm:fx                 -305.91 USD
      customer:TB-2002         305.91 USD
  charged to leo             73,925.28 CAD
  all CAD entries add to 0.00 CAD; all USD entries add to 0.00 USD
  conversions that don't balance in a currency: 0 of 60
  January, reprinted         26,181.40 CAD   the same as charged, from the stored rates
  the firm's side: holds 73,925.28 CAD, owes 53,772.01 USD
```

In the first block leo has paid in exactly what his fills cost, and one payment is still refused: the balance is
short by a sliver far smaller than a cent. In the second, rounding 116 times gives a different total from rounding
60 times, and January costs $322.64 more when it is reprinted in March. In the third, every conversion balances in
both currencies, January reprints to the cent, and the last line shows something the other two never did: the firm
is holding Canadian dollars and owes US dollars, which is a risk somebody has to manage.

## How it works

- **Amounts** are whole cents. The rate is a whole number of millionths, so 1.370445 is stored as 1370445.
- **Rounding** has a name and a place: half up, once per order. `half_up` does it with whole-number arithmetic.
- **A conversion** is one transaction with four entries. The customer's Canadian dollars go to the firm, and the
  firm's US dollars go to the customer. The Canadian entries add to zero and so do the US ones. The rate never
  appears inside an entry: it is written on the transaction, with where it came from.
- **The statement** adds up stored entries. It never multiplies by a rate.
- **The floating-point block** uses the same orders. It adds every charge to a balance, then pays them in the
  opposite order, and checks the balance before each payment.

## Try it

Change `half_up` to round down and see who gains two cents a quarter. Then add a currency with no minor unit, such
as the yen, to `money`: dividing by 100 is wrong for it, which is why the number of decimal places belongs with the
currency and not in the formatting code.
