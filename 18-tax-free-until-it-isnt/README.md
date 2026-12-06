# 18 · Tax-free, until it isn't

## The idea

Some rules belong to a kind of account. A tax-free savings account has a yearly limit on what can be paid in,
whichever way the money arrives. If that rule is written into each screen, every new way of moving money has to
copy it, and the copies drift. So each kind of account is a small policy object that answers the question, and
every way of putting money in goes through one function that asks the policy before it writes anything.

## The story

Tally & Bell ships "Move money": move cash between your own accounts in two taps. maya moves $900 into her
tax-free account because the screen says she has $900 of room. She has $500. The new feature worked the limit
out its own way, and wrongly. 186 customers are over their limit by the next morning, and the tax authority
charges them every month the excess stays. The team copies the right check into each path and gets it wrong
again, in both directions, within two days.

## What it builds

| Part | What it shows |
|---|---|
| maya's tax-free account | $1,000 of room, $500 paid in, $400 taken out, so $500 of room left |
| Four ways to put $900 in, each with its own check | Three different answers to the same question |
| One policy for each kind of account, and one way in | The same answer on every path, with the one real exception handled |
| The same call for other kinds of account | Cash, margin, a Canadian retirement plan and a US one |
| A nightly report from the ledger | Which accounts are over |

## Run it

```bash
python3 account_policies.py
dotnet run AccountPolicies.cs
```

Both print the same output.

## What it prints

```
maya's tax-free savings account TB-1002: room at Tally & Bell this year $1,000.00
  contributions $500.00, withdrawal $400.00
  room left: $500.00 (a withdrawal adds room back next January, not now)

$900.00 into TB-1002, scattered checks (each path tried alone, same account)
  deposit screen         rejected: over room by $400.00
  move money             accepted (its check: $1,000.00 - net $100.00 = $900.00 room)
  support tool           accepted (no check)
  transfer from a TFSA   rejected: over room by $400.00   <- wrong: a direct transfer uses no room

$900.00 into TB-1002, one policy per account type (every path calls money_in)
  deposit screen         rejected: over room by $400.00 (room left $500.00)
  move money             rejected: over room by $400.00 (room left $500.00)
  support tool           rejected: over room by $400.00 (room left $500.00)
  transfer from a TFSA   accepted (direct transfer, uses no room)

the same $900.00, other account types, same call
  cash      TB-1001      accepted (no yearly limit)
  margin    TB-2002      accepted (no yearly limit)
  RRSP      example      accepted with a warning: $400.00 over room, inside the cushion
  IRA (US)  example      accepted for last year (limit left $2,100.00)

nightly room report (rebuilt from the ledger)
  scattered checks: 1 account over room: TB-1002 by $400.00 (taxed 1% a month while it stays)
  one policy:       0 accounts over room
```

With a check in each path, the same $900 is rejected by the deposit screen, accepted by Move money and by the
support tool, and wrongly rejected as a transfer from another tax-free account, which uses no room. Through one
way in, the first three are rejected for the same reason, with the same numbers, and the transfer is accepted.
The same function then gives a different, correct answer for each other kind of account.

## How it works

- **The ledger** is a list of entries: account, year, kind (contribution, withdrawal, transfer) and amount.
- **A policy** is a class with one method, `check`, that says whether this money may come in, and why. There is
  one for each kind of account.
- **`money_in`** finds the policy for the account's kind, asks it, and writes the ledger entry only on a yes.
  Every path calls it.
- **The tax-free policy** subtracts this year's contributions from the room. Withdrawals don't count: they give
  room back next January. A direct transfer from another tax-free account is let through.
- **The report** works the room out again for every account from the ledger alone.

## Try it

Add a monthly plan that sends $100 into `TB-1002` each month, and send it through `money_in`. Then add a policy
for a new kind of account. Notice that the paths don't change.
