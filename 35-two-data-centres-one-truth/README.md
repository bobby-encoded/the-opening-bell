# 35 · Two data centres, one truth

## The idea

A plan for losing a data centre needs two numbers: how much recent data you can afford to lose, and how long
until you are working again. For orders a customer has been told were accepted, the first number must be none.
That means an order is acknowledged only after the second site has it too. The second site has to be near enough
for that to be quick, and it has to do real work every day, because a standby that has never worked won't work
on the day.

## The story

A fire alarm cuts the power to Tally & Bell's main data centre in the middle of trading. The second one takes
over, 24 minutes later where the plan said 15: the plan was last practised 14 months ago, and a certificate had
expired. Worse, the copy of the journal in the second site was sent a moment after each customer was told
"accepted". That morning the moment was 1.8 seconds, because a backup job was sharing the link. 120 accepted
orders don't exist in the second site, and 40 of them had already filled.

## What it builds

| Part | What it shows |
|---|---|
| 40 seconds of orders, then the power is cut | One order every 15 ms |
| A copy sent afterwards | Orders acknowledged to customers and missing in the second site |
| A copy confirmed before answering | Nothing missing, one order never acknowledged, and what it costs each order |
| Where accounts live | All in one site, or half in each |
| The first site coming back | An old leader's message refused by its number |

## Run it

```bash
python3 failover.py
dotnet run Failover.cs
```

Both print the same output.

## What it prints

```
DC A loses power at 11:00:40.000; one order every 15 ms; every 3rd one fills at once

async copy to DC B (40 ms behind, 1.8 s behind during the backup job)
  acknowledged to customers before the cut:  4,001
  in DC B's journal when it took over:       3,881
  acknowledged but missing in DC B:            120   filled at an exchange: 40
  in flight at the cut, never acknowledged:      0

sync copy to DC B (acknowledge after DC B has it)
  acknowledged to customers before the cut:  4,000
  in DC B's journal when it took over:       4,000
  acknowledged but missing in DC B:              0   filled at an exchange: 0
  in flight at the cut, never acknowledged:      1
  added to every acknowledgement:            1.0 ms of a 100 ms budget

where accounts live: 64 partitions, DC A fails
  all active in DC A     64 of 64 partitions fail over; 100% of accounts wait
  half active in each    32 of 64 partitions fail over; 50% of accounts wait

15:10, DC A gets power back and its order manager restarts
  DC B epoch 8: new order for TB-1001 sent
  DC A epoch 7: resend of an order it still thinks is open refused (current epoch 8)
  DC A rejoins as the passive copy and catches up from DC B
```

With the copy sent afterwards, 4,001 orders were acknowledged and 3,881 reached the second site. 120 are
missing, and 40 of those had filled. With the copy confirmed first, every acknowledged order is in both sites.
One order was on its way when the power went, and its customer was never told "accepted", which is correct. The
cost is 1 ms on each order, out of a budget of 100. With half the accounts living in each site, a lost site
moves half of them.

## How it works

- **Orders** arrive every 15 ms until the cut. Each takes 2 ms to write in the first site.
- **Copy afterwards:** the customer is answered after the local write. The copy reaches the second site 40 ms
  later, or 1.8 seconds later while the backup job runs.
- **Copy first:** the customer is answered when the second site has written the entry, 1 ms later.
- **Missing** means acknowledged before the cut, and not in the second site by then. Every third order is
  treated as already filled at an exchange.
- **The gateway** keeps the current leader's number and refuses a message carrying a lower one.

## Try it

Set `LAG_BUSY` to `40`, as though there were no backup job. How many orders are lost now? Then set the round
trip to 5 ms, a site 500 km away, with an order every 1 ms. How many are on their way at the cut, and what
happens to them?
