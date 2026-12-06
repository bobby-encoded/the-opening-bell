# 36 · What an exchange does differently

## The idea

An exchange sells one thing: a fair order. Whoever offers the better price trades first, and at the same price,
whoever arrived first. To keep that promise the exchange needs one agreed order of arrival, so it does the
opposite of scaling out. It numbers every incoming order, writes it down, and has one thread apply them one at a
time to a book held in memory. Because that thread's work depends on nothing but its inputs, a standby that
reads the same numbered list arrives at exactly the same book.

## The story

leo has an order to buy 300 shares at $18.40. He watches three trades go through at $18.40 and his order
doesn't move. He thinks it is stuck, and the support desk is about to cancel it and send it again. Nothing is
stuck. Three buyers at the same price were there before him. Sending it again would have put him at the back of
the line, behind a fourth who arrived later, and he would not have been filled at all.

## What it builds

| Part | What it shows |
|---|---|
| A small order book for one stock | Ten orders applied by one thread in sequence, with every trade and every market data message |
| leo's place in line | Filled if he waits, and not filled if his order is cancelled and sent again |
| The same ten orders on sixteen threads with a lock | Five runs and five different results |
| A standby replaying the journal | The same book as the primary, from the start or from part way |

## Run it

```bash
python3 matching_engine.py
dotnet run MatchingEngine.cs
```

Both print the same output.

## What it prints

```
KTWK at the exchange: one thread, inputs in sequence order
  in#1   sell   500 @ $18.45  firm A  rests (1st at $18.45)
  in#2   sell   400 @ $18.50  firm A  rests (1st at $18.50)
  in#3   buy    800 @ $18.40  firm B  rests (1st at $18.40)
  in#4   buy    600 @ $18.38  firm C  rests (1st at $18.38)
  in#5   buy    700 @ $18.40  firm D  rests (2nd at $18.40)
  in#6   buy    300 @ $18.40  leo     rests (3rd at $18.40)
  in#7   buy    200 @ $18.41  firm C  rests (1st at $18.41)
  in#8   sell 1,200 @ $18.40  firm E  filled 1,200
           md#8   trade   200 @ $18.41  firm E sells to firm C
           md#9   trade   800 @ $18.40  firm E sells to firm B
           md#10  trade   200 @ $18.40  firm E sells to firm D
  in#9   buy    500 @ $18.40  firm F  rests (3rd at $18.40)
  in#10  sell   900 @ $18.39  firm E  filled 900
           md#12  trade   500 @ $18.40  firm E sells to firm D
           md#13  trade   300 @ $18.40  firm E sells to leo
           md#14  trade   100 @ $18.40  firm E sells to firm F
  market data: 14 messages, md#1 to md#14, no gaps

leo's buy 300 @ $18.40 (in#6, 3rd in line at $18.40)
  trades printed at $18.40 before his turn: 3
  kept his place:     filled 300
  cancel and resend:  filled 0, now behind firm F

the same ten orders on sixteen threads and one lock (the scheduler picks who goes first)
  run 1   leo filled 300   6 trades   fingerprint c69673b7
  run 2   leo filled   0   5 trades   fingerprint 219baf36
  run 3   leo filled 300   6 trades   fingerprint 11f1e160
  run 4   leo filled 300   6 trades   fingerprint 1c48e16d
  run 5   leo filled 300   6 trades   fingerprint 9f961aa4
  5 runs, 5 different results, and no journal to replay any of them

one thread, and a standby replaying the journal
  primary                     leo filled 300   fingerprint 6e65baa1
  standby, full replay        leo filled 300   fingerprint 6e65baa1  same
  standby, took over at in#9  leo filled 300   fingerprint 6e65baa1  same
```

At input 8, a seller of 1,200 trades first with the buyer at $18.41, who arrived last, and then with the
buyers at $18.40 in the order they came. leo is third at that price and has to wait for input 10. Kept in line,
he is filled for 300. Cancelled and sent again, he is behind firm F and gets nothing. On sixteen threads the
same ten orders give five different sets of trades in five runs. With one thread, the primary and the standby
have the same fingerprint, whether the standby replays everything or takes over at input 9.

## How it works

- **The book** has, for each side and each price, a line of orders with the oldest at the front.
- **`apply`** takes one numbered input. While the new order's price reaches the best price on the other side, it
  trades with the order at the front of that line, at that order's price. Whatever is left joins the back of the
  line at its own price.
- **Every change** is published with a market data number of its own.
- **The journal** is the list of inputs with their numbers. `one_thread` applies it in order.
- **Sixteen threads** are imitated by a seeded generator that chooses which order goes next, the way a scheduler
  would. Each run uses a different seed.
- **The fingerprint** is a short hash of all the trades, so that two books can be compared at a glance.

## Try it

Change leo's price to $18.41 and run it. Where does he stand now, and when is he filled? Then add the clock
time to each order and include it in the fingerprint. Run it twice, and watch the standby lines stop saying
"same".
