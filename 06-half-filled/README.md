# 06 · Half filled

## The idea

An order isn't either open or done. It can fill in pieces, and the exchange reports each piece separately. So an
order needs a small set of named states and a fixed list of allowed moves between them, driven by the exchange's
reports. Each report is applied once. Each piece that fills turns only its own share of the held money into a real
charge, and the rest stays held.

## The story

maya buys 40 shares of Ladle & Loom. At the bell 25 fill and 15 wait. The app says "filled", releases all the
money it was holding, and shows $973.75 to spend. She spends most of it. Ten minutes later the connection to the
exchange drops and comes back, the report for her 25 shares is sent again, and the app counts it a second time.
By the time her last 15 shares fill she appears to own 65 and to be $670.50 below zero.

## What it builds

| Part | What it shows |
|---|---|
| One morning's reports for one order | New, 25 filled, the same report resent, 15 filled, with a second order placed in between |
| A handler that treats a fill as "filled" | Shares counted twice, the hold released too early, a cash account below zero |
| A state machine | Named states, allowed moves, each report applied once, and the hold released a piece at a time |
| A check against the exchange | Both results beside what the exchange says happened |

## Run it

```bash
python3 order_state.py
dotnet run OrderState.cs
```

Both print the same output.

## What it prints

```
maya's order TB-88255: buy 40 LDLM, limit $41.20, $1,648.00 held from $2,000.00

naive handler ("a fill means filled")
  9:15:00.000  sent to the exchange         status accepted           LDLM  0  cash $2,000.00  available $352.00
  9:15:00.040  E1: new                      status accepted           LDLM  0  cash $2,000.00  available $352.00
  9:30:00.120  E2: trade 25 @ 41.05         status filled             LDLM 25  cash $973.75    available $973.75
  9:31:10.000  maya: buy 17 XNAM @ 52.30    accepted, $889.10 held
  9:41:02.300  E2 again (resent)            status filled             LDLM 50  cash -$52.50    available -$941.60
  9:52:30.500  E3: trade 15 @ 41.20         status filled             LDLM 65  cash -$670.50   available -$1,559.60

state machine (the exchange's reports drive it)
  9:15:00.000  sent to the exchange         status pending_new        LDLM  0  cash $2,000.00  available $352.00
  9:15:00.040  E1: new                      status new                LDLM  0  cash $2,000.00  available $352.00
  9:30:00.120  E2: trade 25 @ 41.05         status partially_filled   LDLM 25  cash $973.75    available $355.75
  9:31:10.000  maya: buy 17 XNAM @ 52.30    rejected: insufficient buying power
  9:41:02.300  E2 again (resent)            ignored: E2 already applied
  9:52:30.500  E3: trade 15 @ 41.20         status filled             LDLM 40  cash $355.75    available $355.75

the exchange says: 40 LDLM bought for $1,644.25; cash should be $355.75
  naive:          LDLM 65, cash -$670.50
  state machine:  LDLM 40, cash $355.75
```

Watch the "available" column. In the first run it jumps from $352.00 to $973.75 at the first fill, because the
whole hold was released, and that is what lets the second order through. In the second run it moves from $352.00
to $355.75 and stays there: the $3.75 is the saving from filling 25 shares 15 cents below the limit. The second
order is rejected, the resent report is ignored, and the final position matches the exchange to the cent.

## How it works

- **A report** carries an ID, the quantity and price of this piece, the total filled so far, and the quantity
  still open.
- **`ALLOWED`** lists, for each state, the states an order may move to. Anything else is flagged and not applied.
- **Applied once:** the IDs of reports already applied are kept. A known ID is ignored.
- **The status** comes from the quantity still open: none left means filled, otherwise partially filled.
- **A cross-check:** what we have counted plus this piece must equal the exchange's total. If not, the report is
  flagged and nothing changes.
- **The money:** each piece charges quantity times the fill price, and releases quantity times the limit price
  from the hold.

## Try it

Change E3's total filled from 40 to 45, a report that doesn't add up, and run it. The state machine flags it and
changes nothing. The first handler applies it without a blink.
