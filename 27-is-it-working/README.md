# 27 · Is it working?

## The idea

Most monitoring can see only things that happen: an error, a slow reply, a dropped connection. The worst
failures in trading are things that don't happen: an order sent that is never answered. To see those, measure
the step the customer cares about, which is the exchange saying it has the order, and judge every order at a
deadline, so that silence counts as bad. Then add two checks that work when nothing errors: a small test order
sent through the whole path on a schedule, and the age of the oldest thing still waiting.

## The story

One of Tally & Bell's gateways to an exchange stops sending. Nothing crashes. Its heartbeat runs on a separate
thread, so the connection looks healthy. For six minutes every order routed that way is checked, journaled and
shown to its customer as "Accepted", and then sits in a buffer. The dashboard is green throughout: orders
answered quickly, no errors, all connections up. 2,257 orders are stuck, and the support desk finds out from a
customer before any alert does.

## What it builds

| Part | What it shows |
|---|---|
| Ninety minutes of orders to three venues | 350,146 orders from a fixed seed, with one venue silent for six minutes |
| What the dashboard watched | Speed of acceptance, rejections, errors, heartbeats: all normal |
| What customers needed | For each venue, the share of orders acknowledged within a second |
| Six alert rules run over the same log | How often each pages, how many are false alarms, and when each caught the stall |

## Run it

```bash
python3 ack_slo.py
dotnet run AckSlo.cs
```

Both print the same output.

## What it prints

```
10:00-11:30: 350,146 orders, 343,203 accepted and routed

1. What the dashboard watched
  accepted or rejected within 100 ms   100.00%   p99 57 ms
  reject rate                          1.98%   (normal: about 2%)
  order service errors (5xx)           0
  FIX sessions                         3 of 3 logged on, 540 of 540 heartbeats on time

2. What customers needed (SLI = orders the venue acknowledged within 1 s; SLO 99.9%)
  LIST  171,427 orders     12 late or missing    99.99%
  EXB   137,420 orders      5 late or missing   100.00%
  ATSC   34,356 orders  2,260 late or missing    93.42%
  ATSC, minute by minute:
    10:40   374 orders     0 not acknowledged
    10:41   378 orders     0 not acknowledged
    10:42   393 orders   393 not acknowledged   <- below SLO
    10:43   411 orders   411 not acknowledged   <- below SLO
    10:44   360 orders   360 not acknowledged   <- below SLO
    10:45   363 orders   363 not acknowledged   <- below SLO
    10:46   338 orders   338 not acknowledged   <- below SLO
    10:47   392 orders   392 not acknowledged   <- below SLO
    10:48   422 orders     0 not acknowledged
    10:49   378 orders     0 not acknowledged
  stuck at the restart: 2,257 orders, oldest 359s, average 182s old

3. Alert rules on the same log
  rule                                     pages  false   caught the stall    clears
  order service error rate > 1%                0      0   never               -
  a FIX session logged off                     0      0   never               -
  any order unacknowledged after 2s           11     10   10:42:03 (+3s)      10:48:00
  ack burn rate, 5 min AND 30 s > 14.4         1      0   10:42:06 (+6s)      10:48:31
  synthetic order, no ack in 2s                1      0   10:42:17 (+17s)     10:48:17
  oldest pending order > 10s                   1      0   10:42:11 (+11s)     10:48:00
```

Block 1 is true and useless: 100% answered within 100 ms, no errors, 540 heartbeats of 540 on time. Block 2 is
the same morning seen from the customer's side: one venue at 93.42%, with every order in six whole minutes
unacknowledged. In block 3, the two rules that existed never fire. Paging on any single late order catches the
stall and also pages ten times for nothing. The other three each page once, 6 to 17 seconds in, with no false
alarms.

## How it works

- **The log** has, for every order, when it was sent, to which venue, and how long the venue took to acknowledge
  it. During the stall the third venue never does.
- **The measure:** an order is good if its venue acknowledged it within one second. Each order is counted at the
  moment its deadline passes, answered or not.
- **The burn-rate rule** pages when the share of bad orders at one venue is more than 14.4 times the allowed
  0.1%, over both the last five minutes and the last 30 seconds.
- **The synthetic order** goes to every venue twice a minute. The rule pages if one isn't acknowledged in two
  seconds.
- **The age rule** pages when the oldest unacknowledged order at any venue is more than ten seconds old.
- **`evaluate`** turns a rule's second-by-second answers into a count of pages, and checks each page against the
  stall.

## Try it

Set `SYNTHETIC_EVERY` to `60` and `SYNTHETIC_AT` to `50`. How late does the synthetic order catch the stall now?
Then shorten the stall to twenty seconds with `STALL_TO`. Which rules still page, and should they?
