# 33 · Held for review

## The idea

Some payments can't be sent and can't be refused. A payment whose name looks like one on a sanctions list has to
wait while a person looks at it, and while it waits the money must not go out, must not go back, and must not be
spent on something else. That needs a state of its own. And the decision to let it go must take two people, with
the system enforcing that the second is not the first.

## The story

Tally & Bell screens outgoing payments against a list of names. A match used to be refused and the money returned.
Then matches were held for the support desk, where one agent, behind on the queue, released three in four minutes.
One of the three was the person on the list.

## What it builds

| Part | What it shows |
|---|---|
| Five payments and a one-name list | Three names within two letters of the listed one. Only one is that person |
| Refuse and return | Two honest payments refused, and money handed back that should have been frozen |
| Hold, one person decides | Everything released, including the real match |
| Hold, two people decide | The money set aside, each case with the list version it was screened against, and a release that needs a second person |

## Run it

```bash
python3 held.py
dotnet run Held.cs
```

Both print the same output.

## What it prints

```
5 payments out. The screening list (version 2027-09-14.1) has one name: viktor testov.
Names within 2 letters of it are flagged: Viktor Testov, Victor Teston, Viktor Tostov. Only the first is the listed person.

1. a match is rejected and the money goes back to the customer
  returned 3, sent 2
  honest payments refused: 2; money that should have been frozen, handed back: $18,000.00

2. a match is held, and whoever picks it up can release it
  sent 5
  held and released by one person: 3; sent to a listed name: $18,000.00

3. a match is held with the money set aside, and two people decide
  held: 3 payments, $21,450.00 set aside: not sent, not returned, not spendable
  P-902  Viktor Testov  $18,000.00  list 2027-09-14.1  sam proposes release; sam tries to approve their own proposal: refused; ines rejects release: blocks the payment
  P-903  Victor Teston   $2,500.00  list 2027-09-14.1  sam proposes release; sam tries to approve their own proposal: refused; ines approves release
  P-904  Viktor Tostov     $950.00  list 2027-09-14.1  sam proposes release; sam tries to approve their own proposal: refused; ines approves release
  frozen 1, sent 4
  own proposals refused: 3; sent to a listed name: $0.00; frozen: $18,000.00, report due within 10 business days
```

Refusing every match fails twice: two customers are turned away for having a similar name, and the one payment
that mattered is handed back when the law wanted it frozen. One person deciding sends all five. With two people,
`sam` proposes releasing all three, is refused when he tries to approve his own proposals, and `ines` approves two
and blocks the third. $18,000 stays frozen and a report is due.

## How it works

- **Screening** compares each payee's name with each listed name by edit distance: how many single-letter changes
  turn one into the other. Two or fewer is a match. That is crude on purpose, so that it produces false matches.
- **A case** is opened for each match. It records the list version, so that later you can say what the list said
  on the day.
- **Set aside:** a held payment's money is counted as neither sent nor available.
- **Two people:** `propose` records who proposed. `decide` refuses the same person. An approval of "release" sends
  the payment. A rejection of "release" blocks it.
- **What the code can't do:** make the second person right. `ines` gets it right here because the data says who is
  really on the list. The code only guarantees that a second person looked.

## Try it

Set `MAX_DISTANCE` to `0` and see which payments are flagged, then to `4`. Which setting would you run with, and
what does each one cost? Then let `sam` both propose and decide, by removing the check, and run it again.
