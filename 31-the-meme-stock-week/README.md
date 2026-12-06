# 31 · The meme-stock week

## The idea

Every customer can be within their own limits while the firm as a whole takes on too much. So some limits have
to be for the whole firm: how much unsettled buying it will carry in one stock. Restricting a stock has to be a
setting changed while the system runs, not a code change. A firm-wide limit can be enforced without one shared
counter by handing each partition a budget to spend. And a restriction must never trap a customer: selling and
cancelling always work, and the message says what is really happening.

## The story

Ladle & Loom's shares go viral, and Tally & Bell's customers buy $97 million more than they sell in one day.
Every order passes every check. At 4:50 the next morning the clearing firm asks for $38 million of collateral
where it usually asks for four. The firm can cover it once. To keep the next day's buying down, an engineer adds
a line of code that rejects every order in the stock. It goes live 22 minutes after the open, and it blocks
selling as well as buying, with a message that says "Something went wrong".

## What it builds

| Part | What it shows |
|---|---|
| One trading day in one stock | 147,995 orders from a fixed seed, most of them buys, and what the firm can cover |
| No limit | What the collateral demand would be that night |
| The line of code | Live late, blocking sells, with an untrue message |
| A switch to "closing only" | No buying, all selling, in force before the open |
| A firm limit split across 64 partitions | Buying up to the limit, all selling, and how rarely the shared pool is touched |

## Run it

```bash
python3 firm_risk.py
dotnet run FirmRisk.cs
```

Both print the same output.

## What it prints

```
Tuesday, LDLM: 147,995 orders (119,726 buys, 28,269 sells), limit on net buys $54,000,000

1. No limit
  buys accepted 119,726 ($187,125,326)   buys rejected       0
  sells filled   28,269   sells blocked       0
  net LDLM buys $147,053,533   collateral tonight $55,468,736   OVER by $30,468,736
  maya sells 20 at 9:41: filled
  leo sells 300 at 9:53: filled

2. The hotfix (hard-coded block on LDLM, live at 9:52)
  buys accepted  16,684 ($26,518,838)   buys rejected 103,042
  sells filled    2,481   sells blocked  25,788
  net LDLM buys $22,861,479   collateral tonight $12,001,518   within $25,000,000
  first rejection at 9:52; customers saw: "Something went wrong. Please try again later."
  maya sells 20 at 9:41: filled
  leo sells 300 at 9:53: blocked

3. Closing-only switch, flipped at 9:00
  buys accepted       0 ($0)   buys rejected 119,726
  sells filled   28,269   sells blocked       0
  net LDLM buys -$40,071,793   collateral tonight $4,000,000   within $25,000,000
  first rejection at 9:30; customers saw: "LDLM is closing-only today: you can sell or cancel, not buy. Why: tallyandbell.example/ldlm"
  maya sells 20 at 9:41: filled
  leo sells 300 at 9:53: filled

4. Firm limit, split across 64 partitions, closing-only when used up
  buys accepted  67,363 ($94,005,004)   buys rejected  52,363
  sells filled   28,269   sells blocked       0
  net LDLM buys $53,933,212   collateral tonight $22,876,624   within $25,000,000
  first rejection at 10:01; customers saw: "LDLM buying is limited today: you can sell or cancel. Why: tallyandbell.example/ldlm"
  maya sells 20 at 9:41: filled
  leo sells 300 at 9:53: filled

  budget requests to the firm pool: 108 (one per $500,000 chunk), not one per buy (67,363)
  budget left idle in partitions at the close: $66,788
```

With no limit, that night's demand would be $55.5 million against $25 million the firm can put up. The line of
code keeps the firm inside its limit and gets there by blocking 25,788 sells, leo's among them, after letting
$26.5 million of buying through. The switch blocks every buy and no sell. The firm limit accepts 67,363 buys,
uses $53,933,212 of the $54,000,000 allowed, begins refusing buys at 10:01, and never refuses a sell. It asks
the shared pool for budget 108 times, not 67,363.

## How it works

- **Collateral** is worked out here as $4 million plus 35% of the day's net buying in the stock. The real
  formula is more involved.
- **`run`** takes a rule that says, for each order, whether it is accepted and what the customer is told.
- **The line of code** rejects everything from 9:52.
- **The switch** is a table with one entry. Buys are refused while it says "closing only".
- **The firm limit** starts as one pool of $54 million. Each partition takes $500,000 at a time and spends it on
  the buys it accepts. A sell gives budget back to its partition. A partition that can't get more refuses buys.

## Try it

Change `CHUNK` to `5_000_000_00`, then to `50_000_00`. How do the requests to the pool and the idle budget
change, and how near does the firm get to its limit? Then set `HOTFIX_LIVE` to `OPEN` and compare the line of
code with the switch.
