# 03 · Is this order even allowed?

## The idea

Before an order leaves for the market it has to pass a list of checks: is it well formed, is the stock trading, is
the price anywhere near the market, does the customer own what they are selling. Those checks only protect anyone
if every order goes through all of them. So they live in one ordered chain on the server, and every way of placing
an order passes through it. A check in the app is a courtesy. The app is one door of several.

## The story

One morning at Tally & Bell, maya taps Sell where she meant Alert and sells ten shares she doesn't own. A customer
on the website types a limit of $4,120.00 where she meant $41.20. leo places a market order for a stock that is
halted, and the gateway holds it and sends it an hour and a half later at a very different price. Each of the
checks that would have stopped these existed somewhere. None was on the path the order took.

## What it builds

| Part | What it shows |
|---|---|
| Six orders from three entry points | Four that should never reach the market, two that should |
| Scattered checks | Each entry point running whichever checks it happens to have |
| One pipeline | Seven checks in a fixed order, applied to every order, with a reason for each rejection |

## Run it

```bash
python3 pre_trade.py
dotnet run PreTrade.cs
```

Both print the same output.

## What it prints

```
Six orders before the open, from the app, the website and the support desk. KTWK halted since 8:50.

1. app      maya        sell 10 LDLM, limit $45.00, day   <- should never reach the market
     scattered checks: accepted
     one pipeline:     rejected, holdings: owns 0 LDLM, 0 already promised to open sells
2. website  a customer  buy 5 LDLM, limit $4,120.00, day   <- should never reach the market
     scattered checks: accepted
     one pipeline:     rejected, price collar: $4,120.00 is 9,912.2% above the $41.15 ask
3. app      leo         buy 100 KTWK, market, day   <- should never reach the market
     scattered checks: accepted; the exchange gateway holds it until KTWK reopens
     one pipeline:     rejected, symbol status: KTWK is halted; not queued, place it again when it reopens
4. app      maya        buy 40 LDLM, limit $41.20, day
     scattered checks: accepted
     one pipeline:     accepted
5. website  a customer  buy 10 XNAM, limit $52.35, day
     scattered checks: accepted
     one pipeline:     accepted
6. support  leo         buy 20 LDLM, market, good-till-cancelled   <- should never reach the market
     scattered checks: accepted
     one pipeline:     rejected, order type: market orders are day orders only

scattered checks:  bad orders let through 4 of 4, good orders accepted 2 of 2
one pipeline:      bad orders let through 0 of 4, good orders accepted 2 of 2
pipeline order: shape -> order type -> symbol status -> price collar -> size -> holdings -> buying power
```

With scattered checks all four bad orders are accepted. With one pipeline all four are rejected and both good
orders still go through. Each rejection names the rule and the facts, such as "owns 0 LDLM" or "9,912.2% above
the $41.15 ask", which is what the support desk needs when the customer calls.

## How it works

- **A check** is a function that takes an order and an account and returns a reason, or nothing.
- **The pipeline** is a plain list of those functions. The first reason returned rejects the order.
- **The order of the list:** checks that need no account data come first, because they are cheap. The checks on
  holdings and buying power come last, because they also set aside what they approve.
- **Scattered checks** are modelled as a table of which checks each entry point runs. The support desk's tool runs
  none.
- **A halted stock** is rejected, not held. The customer places the order again when trading resumes, at a price
  they can see.

## Try it

Remove `check_holdings` from `PIPELINE` and see which order gets through. Then add a rule that rejects market
orders outside regular hours, and an order that tests it.
