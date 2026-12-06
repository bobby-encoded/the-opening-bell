# 32 · The transfer that wasn't the customer

## The idea

Money can leave an account by more than one door: a withdrawal to a bank, and a transfer of the whole account to
another firm. Every door needs the same checks. And proving who someone is must not rest on something a thief
can take over with a phone call, such as a text message to a phone number. The fix is in layers: a stronger
second factor, a fresh check for sensitive actions, a waiting period after anything changes, a score built from
weak signals, and a confirmation sent by a route the attacker didn't just change.

## The story

Someone persuades leo's mobile carrier to move his number to a new SIM card. With the number they reset his
Tally & Bell password by text message, change his email address, and try a withdrawal, which is held. Then they
open an account in his name at another firm and ask for leo's whole account to be transferred there. The details
match, so the transfer is approved by a job that nobody watches. It is stopped only because the other firm's
fraud team notices.

## What it builds

| Part | What it shows |
|---|---|
| One afternoon of events on leo's account | The same seven events, before and after the fix |
| Before | A reset by text message, and a transfer nobody checks |
| After | A reset that needs the registered phone, a session that can't move money, a "not me" tap, and a held transfer |
| The thief's transfer, step by step | Scored, frozen, confirmed with the customer, refused, and undone |
| An ordinary customer's transfer | The same steps, straight through |

## Run it

```bash
python3 takeover.py
dotnet run Takeover.cs
```

Both print the same output.

## What it prints

```
leo's margin account TB-2002, an October afternoon ($38,400.00 in cash and shares)

before: SMS codes, no checks on transfers out
  13:58  carrier    -    leo's number moved to a new SIM               nothing listens for it
  14:03  thief      D-9  password reset with an SMS code               allowed: the code went to the new SIM
  14:04  thief      D-9  login with a phished password and app code    not needed, already in
  14:05  thief      D-9  change the email address                      allowed, notice sent to the new address
  14:07  thief      D-9  withdraw $9,000 to a new bank account         held: new bank accounts wait 5 days
  14:12  leo        D-1  leo sells 50 LDLM                             allowed
  14:40  other firm -    transfer the whole account to another firm    validated automatically
  result: $38,400.00 of leo's cash and shares left for another firm

after: app MFA, step-up, cooling-off, fraud score, out-of-band confirmation
  13:58  carrier    -    leo's number moved to a new SIM               signal recorded: sim swap
  14:03  thief      D-9  password reset with an SMS code               rejected: reset needs the app on a registered device
  14:04  thief      D-9  login with a phished password and app code    allowed, new device: no money movement for 24 h
  14:05  thief      D-9  change the email address                      step-up on D-1: leo taps Not me; sessions revoked
  14:07  thief      D-9  withdraw $9,000 to a new bank account         rejected: session revoked
  14:12  leo        D-1  leo sells 50 LDLM                             allowed (leo signs in again on D-1)
  14:40  other firm -    transfer the whole account to another firm    score 80: hold, confirm out of band (money movement locked)
  result: $0.00 left; the transfer waits for leo

transfer saga: the thief's request for TB-2002
  1. received       request from another firm, whole account
  2. scored         80 (sim swap in the last 3 days, step-up denied today, whole account)
  3. freeze         assets frozen in the account
  4. confirm        push to the registered phone and the old email; not by SMS
     answer         "not me"
  5. reject         take exception: the request is refused
     undo freeze    assets released, account unchanged
  final: rejected, nothing left the account

transfer saga: an ordinary customer moving to another firm
  1. received       request from another firm, whole account
  2. scored         10 (whole account)
  3. freeze         assets frozen in the account
  4. confirm        not needed, notice sent to the customer
  5. deliver        assets delivered to the other firm
  final: completed
```

Before, the reset by text message gives the thief everything, the withdrawal is held, and it doesn't matter:
$38,400 leaves by the other door. After, the thief can still get in with a phished password and code, and gets a
session that can look and trade and can't move money. The first sensitive action asks leo's own phone, and leo
says no. The transfer scores 80, is held, and is refused when leo answers "not me". An ordinary customer's
transfer scores 10 and goes straight through.

## How it works

- **The afternoon** is a list of events: the carrier's change of SIM, the reset, the sign-in, the change of
  email, the withdrawal, a trade by leo, and the transfer request.
- **Registered devices:** `D-1` is leo's phone. `D-9` is new.
- **The score** adds a weight for each signal: a recent change of SIM, a new device, a refused check, changed
  contact details, a whole-account transfer. 60 or more means hold and confirm. 30 or more means ask for a fresh
  check.
- **The transfer** is a series of steps, each noted as it is done. If the customer says "not me", the steps
  done so far are undone in reverse.

## Try it

Add a signal, "receiving account opened in the last 7 days", worth 20. Then score a customer who changed their
email yesterday and asks to move half their account. Is that the answer you want? Then lower the hold threshold
to 40 and see which of the two transfers would be held.
