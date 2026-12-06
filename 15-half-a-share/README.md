# 15 · Half a share

## The idea

Exchanges trade whole shares. A fraction of a share exists only in the broker's own books. So when a customer
buys $26 of a fund, the broker sells them a slice from a stock of whole shares it keeps for the purpose, at once,
at the price they saw. The broker then trades with the exchange only now and then, in whole shares, to keep that
stock inside a band. Two things keep it honest: one rounding rule that can never create a share, and a limit on
how much the firm may hold.

## The story

Tally & Bell launches "buy by amount" and sends 0.497 of a share to the exchange, which rejects it. The quick fix
buys one whole share for every order, gives the customer their slice, and keeps the rest "to use later". Nobody
writes the part that uses it. By the close the firm owns 9,545 shares, about $490,000, of an index fund it never
decided to buy. And rounding each customer's slice up, 20,000 times, has handed out a share that doesn't exist.

## What it builds

| Part | What it shows |
|---|---|
| One trading day of dollar orders | 20,000 orders for one fund, from a fixed seed, with the price falling through the day |
| One whole share for each buy | The orders sent, what the firm ends up holding, and the share that rounding created |
| An inventory with a band and a cap | Customers filled at once, a whole-share order every five minutes only when needed |
| maya's order | $26 of the fund at 10:12 |

## Run it

```bash
python3 fractional.py
dotnet run Fractional.cs
```

Both print the same output.

## What it prints

```
XNAM, one trading day: 20,000 dollar orders (16,943 buys, 3,057 sells), $553,000.88 in total
price $52.27 at the open, $51.33 at the close

1. one whole share per buy order, the rest kept by the firm
  orders sent to the exchange:          16,943
  firm's own XNAM at the close:         9,544.89 shares ($489,939.58)
  firm's result, XNAM valued at close:  -$4,721.67
  rounding in the customer's favour:    +1.004835 shares handed out unpaid
  records minus shares really held:     +1.004835 shares   <- the night's reconciliation break

2. inventory account, top-ups every 5 minutes, rounded down to 6 decimals, cap 400 shares
  orders sent to the exchange:          45 (42 on schedule, 3 early)
  firm's own XNAM, most at any time:    201.66 shares ($10,460.15)
  firm's result, XNAM valued at close:  -$74.89
  rounding down, kept by the firm:      $0.52 over 20,000 orders
  records minus shares really held:     0.000000 shares

maya, TB-1002: $26.00 of XNAM at 10:12
  filled at once from inventory: 0.498370 shares at $52.17
```

16,943 orders to the exchange become 45. The firm's own holding goes from 9,544.89 shares by accident to at most
201.66 by design. It still loses $74.89 when the price falls, because an inventory is a position, and the cap is
what keeps that small. Rounding up gave away 1.004835 shares and left the books out by exactly that. Rounding
down kept 52 cents across 20,000 orders, and the books match to the last millionth of a share.

## How it works

- **Quantities** are whole numbers of millionths of a share. Nothing is a floating-point number.
- **The inventory** starts at 200 shares. A buy takes the customer's slice out of it. A sell puts a slice back.
- **Every five minutes**, if the inventory is below 100 or above 300, one order for whole shares brings it back to
  200.
- **Between batches**, a buy larger than the inventory triggers a top-up at once, and the inventory is never
  allowed above 400.
- **Rounding:** a buyer's slice is rounded down, and a seller's is rounded up. Either way the customer never
  receives a millionth that the firm doesn't hold.
- **The check** on the last line of each block: shares in customers' accounts plus the firm's inventory, less the
  whole shares actually held.

## Try it

Set `BATCH_MINUTES` to `60` and `LOW` to `20`. How many early top-ups are there now, and what is the most the
firm holds? Then change the second design to round a buyer's slice up, and watch the last check stop being zero.
