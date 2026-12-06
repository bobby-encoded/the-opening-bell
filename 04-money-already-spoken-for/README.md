# 04 · Money that's already spoken for

## The idea

Checking that a customer has enough money and then setting it aside are two steps, and another order can slip in
between them. Both orders see the same balance, both pass, and together they spend more than there is. The cure is
to make the check and the hold one step, owned by one place: a single statement in the database, or a single
writer that handles all of an account's orders one at a time.

## The story

maya has $2,000 in her cash account. On the first business day of the month her phone order for $1,648 of Ladle &
Loom and her monthly plan's $1,000 purchase arrive milliseconds apart. Both read $2,000. Both are accepted. At the
bell both fill, and a cash account that can't borrow is $648 below zero. So are 311 others.

## What it builds

| Part | What it shows |
|---|---|
| Check, then hold | Every order reads the balance before any of them holds, so the race happens on every run |
| One writer | An inbox per account and one worker that takes orders one at a time |
| Ten orders at once | The same two designs with ten $500 orders against $2,000 |
| [A lab](lab/) | The same race against a real Postgres, fixed with one conditional `UPDATE` |

## Run it

```bash
python3 reservation.py
dotnet run Reservation.cs
```

Both print the same output.

## What it prints

```
maya's two orders, $2,000 in a cash account
  check, then hold:  2 of 2 accepted, available after: -$648.00
  one writer:        1 of 2 accepted, available after: $352.00
                     the plan's order: rejected: insufficient buying power

ten $500 orders at the same moment
  check, then hold:  10 of 10 accepted, available after: -$3,000.00
  one writer:        4 of 10 accepted, available after: $0.00
```

With check-then-hold both of maya's orders are accepted and she is left with −$648. Ten orders of $500 against
$2,000 are all accepted, which leaves −$3,000. With one writer, exactly as many orders are accepted as the money
covers: one of maya's two, and four of the ten.

## How it works

- **The race is forced.** A barrier makes every order read the balance before any of them holds it. Without it
  the race would happen only sometimes, which is what makes it hard to find.
- **Check, then hold** reads `cash - reserved`, waits at the barrier, then adds to `reserved` if the earlier
  reading was enough.
- **One writer** puts every order into the account's inbox. A single worker takes them in turn: if enough is
  available it holds the cost and accepts, and otherwise it rejects. Nothing else touches the account in between.
- **In C#** the inbox is a `Channel` with a single reader.

## Try it

Change maya's orders to `[900_00, 1_000_00]`. Both fit in $2,000, so both designs should accept both. Then add a
third order of $200 and predict what each design prints before you run it.
