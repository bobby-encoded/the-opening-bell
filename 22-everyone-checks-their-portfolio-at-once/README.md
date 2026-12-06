# 22 · Everyone checks their portfolio at once

## The idea

When something lines many clients up, a bell, a push alert, a service coming back, they all act in the same
second. If each of them then retries on a fixed timer, they stay lined up, and the crowd returns together every
time the service recovers. Three habits break that: ask a question once where several screens ask it, retry at
random times with a limit, and give the work that matters most its own capacity. Best of all, keep it from
depending on the busy thing at all.

## The story

The market opens 4% down and Tally & Bell's price alerts send 300,000 customers to the app in one second. Each
app open asks the account service the same question six times. The service tips over. Every app retries exactly
one second later, so each time the service comes back it is met by more than a million calls and falls again, 13
times in 15 minutes. The order path asks the same service whether an account may trade, so on the morning
customers most want to sell, nobody can.

## What it builds

| Part | What it shows |
|---|---|
| Fifteen minutes, a second at a time | An account service that handles 40,000 calls a second, and a spike of app opens at 9:31 |
| Retries in step | The peak load, how often the service fell over, and the opens and orders that failed |
| A separate share of capacity for orders | Orders surviving while the portfolio still fails |
| One call for each app open | The spike fitting inside capacity |
| A forced outage for a minute, four ways | Retries in step, retries at random times, an order path that doesn't call the service, and a read-only portfolio |

## Run it

```bash
python3 herd.py
dotnet run Herd.cs
```

Both print the same output.

## What it prints

```
Thursday 9:30 to 9:45; account service handles 40,000 calls a second; price alerts at 9:31:00
                                    peak load  fell over  opens failed  orders failed
  in-step retries (as it ran)       1,047,018         13     3,759,103      1,259,333
  + bulkhead for orders             1,044,858         13     3,758,777              0
  + coalescing, 1 call per open        18,000          0             0              0

and when it goes down anyway (a bad deploy, 9:33:00 to 9:34:00), with both fixes above:
                                    fell over  opens failed   read-only  orders failed
  in-step retries                           4     1,586,205           0         90,000
  + jittered backoff, 4 tries               0       309,000           0         90,000
  + orders don't call it                    0       309,000           0              0
  + read-only portfolio                     0             0     360,000              0
```

As it ran, the service met a peak of more than a million calls a second, fell over 13 times, and 1.26 million
orders failed. Giving orders their own capacity saves every order and nothing else. Asking once for each app open
takes the spike from 108,000 calls a second to 18,000, and nothing falls over. In the second table the service
is taken down on purpose for a minute. Retries in step knock it over four more times as it returns. Retries at
random times let it come back once. The last two rows take orders off the service and show customers the
portfolio they last saw.

## How it works

- **App opens** arrive at 6,000 a second, with 12,000 more a second for five seconds when the alerts fire.
- **Each open** makes six calls, or one when calls are shared.
- **Over capacity,** only part of the load succeeds, and the more the overload, the smaller the part. Five seconds
  of heavy overload and the service falls over for a minute, then runs below full capacity while it warms up.
- **Retries in step:** every failed open tries again one second later, up to 20 times.
- **Retries at random times:** the wait doubles each time and is spread across that window, with four tries at
  most.
- **A separate share for orders** means the order path's calls aren't counted against the portfolio's capacity.
- **Read-only** counts a failed open as one that showed the last known portfolio.

## Try it

Set `ALERT_OPENS` to `3_000` and run the first table. Does the service still fall over when calls aren't shared?
Then give the in-step policy 5 tries where it has 20, and see how much of the outage was retries.
