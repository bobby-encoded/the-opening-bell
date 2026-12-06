# 34 · Every timestamp, to the millisecond

## The idea

To prove what happened, and when, you need two different things. The order of events comes from a sequence
number, because clocks on different machines disagree by more than the gap between events. The time of each
event comes from clocks that are kept within a known tolerance and watched. And the record itself has to be one
that nobody can quietly change: only ever added to, chained so that any edit shows, and kept in storage that
can't be rewritten.

## The story

A regulator asks Tally & Bell for the full history of one of leo's orders, to the millisecond, and points out
that the firm's reported time for sending it to the exchange is after the exchange received it. Sorted by
timestamp, the events read like nonsense. One server's clock had drifted 186 ms fast over a month, after its
time source was switched off. A colleague suggests subtracting 186 from its timestamps. And one audit record
turns out to have been "fixed" weeks ago by a support tool, to a number that was wrong.

## What it builds

| Part | What it shows |
|---|---|
| One order's 14 events from five machines | Sorted by each machine's timestamp: three events before their causes |
| The same events by sequence number | Cause before effect, with each clock's error beside its timestamp |
| A clock check | Each machine against a 50 ms tolerance, and how one drifted over a month |
| A chained audit trail | An edit found at the record that was changed, and a correction added as a new record |

## Run it

```bash
python3 audit.py
dotnet run Audit.cs
```

Both print the same output.

## What it prints

```
leo's order TB-58841, sorted by each server's timestamp
  10:14:07.104  #1  api-gw       received from leo's app
  10:14:07.106  #2  partition-17 risk checked, shares reserved
  10:14:07.107  #4  order-mgr    picked up from the journal      <- before its cause (#3)
  10:14:07.108  #3  partition-17 written to the journal
  10:14:07.113  #6  exchange     received                        <- before its cause (#5)
  10:14:07.114  #7  exchange     acknowledged
  10:14:07.298  #5  exch-gw      sent to the exchange
  10:14:07.302  #8  exch-gw      ack received
  10:14:09.450  #9  exchange     filled 120 at $72.50
  10:14:09.502  #11 api-gw       cancel request from leo
  10:14:09.508  #13 exchange     cancelled the other 180         <- before its cause (#12)
  10:14:09.638  #10 exch-gw      fill received
  10:14:09.692  #12 exch-gw      cancel sent
  10:14:09.696  #14 exch-gw      cancel confirmed
  3 of 14 events appear before the event that caused them

the same order by sequence (cause before effect), with each clock's offset
  #1  10:14:07.104  api-gw       received from leo's app          +2 ms
  #2  10:14:07.106  partition-17 risk checked, shares reserved    +1 ms
  #3  10:14:07.108  partition-17 written to the journal           +1 ms
  #4  10:14:07.107  order-mgr    picked up from the journal       -3 ms
  #5  10:14:07.298  exch-gw      sent to the exchange           +186 ms  OVER tolerance
  #6  10:14:07.113  exchange     received                         +0 ms
  #7  10:14:07.114  exchange     acknowledged                     +0 ms
  #8  10:14:07.302  exch-gw      ack received                   +186 ms  OVER tolerance
  #9  10:14:09.450  exchange     filled 120 at $72.50             +0 ms
  #10 10:14:09.638  exch-gw      fill received                  +186 ms  OVER tolerance
  #11 10:14:09.502  api-gw       cancel request from leo          +2 ms
  #12 10:14:09.692  exch-gw      cancel sent                    +186 ms  OVER tolerance
  #13 10:14:09.508  exchange     cancelled the other 180          +0 ms
  #14 10:14:09.696  exch-gw      cancel confirmed               +186 ms  OVER tolerance

clock check before the open (tolerance 50 ms, alert at 25 ms)
  api-gw          +2 ms  ok
  partition-17    +1 ms  ok
  order-mgr       -3 ms  ok
  exch-gw       +186 ms  OVER
exch-gw since its time server was switched off (+6 ms a day)
  day  5:  +30 ms  an alert at 25 ms would have fired here
  day  9:  +54 ms  over the tolerance
  day 31: +186 ms  the day of leo's order

audit trail: each record's hash covers the record and the previous hash
  verify: ok, 14 records, last hash 2379c79ca9ec
  a support tool edits record #9 in place (filled 120 -> filled 150)
  verify: broken at record #9
  instead: append record #15, a note that refers to #9 and changes nothing
  verify: ok, 15 records, last hash 04a6430bfb67
```

By timestamp, three of 14 events come before the event that caused them, and one of those is from a clock only
3 ms out. By sequence the story is plain, and every timestamp is still there, unaltered, beside its clock's
error. The clock check shows the gateway 186 ms out, and that an alert at 25 ms would have fired on day 5 of
31. The last block shows why an edit can't hide: changing record 9 breaks the check at record 9, and adding a
note as record 15 doesn't.

## How it works

- **Each event** has a sequence number, the machine it happened on, and the true time. Each machine's clock has
  an error, and the timestamp it writes is the true time plus that error.
- **Sorting by timestamp** uses what the machines wrote. **Sorting by sequence** uses the number.
- **"Before its cause"** means an event appears above an event with a lower sequence number that it depends on.
- **The chain:** each record's hash is worked out from the record and the hash before it. Checking recomputes
  every hash from the start and reports the first that doesn't match.
- **A correction** is a new record that refers to the old one.

## Try it

Change the gateway's drift to 1 ms a day. On which day does the alert fire, and is the order on day 31 over the
tolerance? Then give `order-mgr` an error of 0 and count how many events still appear before their cause.
