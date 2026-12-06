# 25 · The fill that was taken back

## The idea

A fill is not the end of a trade. An exchange can cancel a trade after the fact, when it rules that the price was a
clear error, and the cancel can arrive hours later. By then the customer may have sold the shares. So a fill has to be
something you can reverse, and reversing it must be a new event that leaves the first one in the record.

## The story

leo buys 200 shares of Kettle Works at $18.40 in a disorderly open and sells them thirteen minutes later at $24.10.
At 11:20 the exchange cancels every trade in that stock from the first six minutes. His buy never happened. His sale
did. He is now short 200 shares he believed he had owned, and the $1,140 gain on his screen was never real.

## What it builds

| Part | What it shows |
|---|---|
| A small journal | Every movement as entries that add to zero, in cash and in shares |
| Three ways to handle the cancel | Drop it, delete the fill, or record the cancel as a new event |
| A check against the clearing firm | Whether our books agree with the outside record after each one |
| A count across the firm | How many accounts are in leo's position, from a made-up population with a fixed seed |

## Run it

```bash
python3 bust.py
dotnet run Bust.cs
```

Both print the same output.

## What it prints

```
leo, TB-2002. 09:31 buys 200 KTWK at $18.40. 09:44 sells 200 at $24.10.
11:20: the exchange cancels every KTWK trade made between 09:30 and 09:36. The sale stands.

1. a fill is final: the cancel message has no handler and is dropped
  our books: cash $6,140.00, KTWK +0; realised gain $1,140.00
  against the clearing firm: cash off by -$3,680.00, shares off by +200
  journal: 3 transactions, missing numbers none, assets that don't add to zero: 0
  found the next morning, by the reconciliation

2. undo it: delete the buy from the journal
  our books: cash $9,820.00, KTWK -200; realised gain $4,820.00
  against the clearing firm: cash off by $0.00, shares off by +0
  journal: 2 transactions, missing numbers [2], assets that don't add to zero: 0
  confirmation for X-1001 was sent at 09:31 and now refers to nothing

3. a cancel is a new event: reverse the buy with new entries, keep everything
  our books: cash $9,820.00, KTWK -200; realised gain $0.00
  against the clearing firm: cash off by $0.00, shares off by +0
  journal: 4 transactions, missing numbers none, assets that don't add to zero: 0
  leo is short 200 KTWK: account restricted to buying them back, cancel notice sent

  11:52 leo buys back 200 at $23.90: KTWK +0, cash $5,040.00, realised gain $40.00
  the gain he saw at 09:44: $1,140.00

Across the firm: 340 accounts bought KTWK between 09:30 and 09:36
  had already sold some or all by 11:20: 124
  shares those accounts are now short: 14,442
  of those, accounts that had also spent the proceeds: 24
```

Dropping the cancel leaves the books wrong by $3,680 and 200 shares, and nobody knows until the next morning.
Deleting the fill makes the totals agree and breaks three other things: the journal has a hole in it, a confirmation
that was sent now refers to nothing, and the gain is reported as $4,820 because the sale has no purchase to match.
Recording the cancel keeps the totals right, the journal whole and the gain honest. It is $0.00 until leo buys the
shares back, and then $40.00.

## How it works

- **The journal** numbers every transaction. A fill is four entries: shares and cash, each with the customer on one
  side and the street on the other.
- **Design 1** has no handler for a cancel, so nothing changes.
- **Design 2** removes the buy's transaction.
- **Design 3** posts a `fill_cancelled` transaction with the buy's entries reversed. The buy stays in the journal.
  The sale is then a short sale, so the account is restricted to buying the shares back.
- **The clearing firm's record** after the cancel is the opening cash plus the sale's proceeds, and 200 shares short.
  Each design is compared with it.
- **Realised gain** is proceeds minus cost when the sale has a purchase to match. Designs 1 and 2 know nothing about
  short positions, so a sale with no purchase is treated as pure gain.

## Try it

Change `SELL` so that leo sold only 120 of his 200 shares before the cancel. What is he short, and what happens to
the 80 he still thought he held? Then add a second cancel message for the same trade and make design 3 apply it once.
