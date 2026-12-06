# 26 · The deploy that sent a million orders

## The idea

One day a bad release will get through. Design for that day. Three things make it less likely: every server
runs the same checked version before a switch is turned on, a switch's name is never reused, and code that is
no longer meant to run is deleted. One thing limits the damage when it happens anyway: limits on what any server
may send, and a switch that stops all sending, both placed outside the code that might be wrong, and tested.

## The story

A new feature for Tally & Bell's order routers is turned on by a switch. To save a configuration change, the
developer reuses an old switch name that once turned on a test tool, long unused and still in the code. The
release is copied to eight servers by hand and misses one. At the open, seven servers read the switch as the new
feature. The eighth reads it as the old tool and sends orders without stopping. Then someone rolls the release
back, and all eight do. Ten minutes, 1.1 million orders, and 1.1 million shares no customer asked for.

## What it builds

| Part | What it shows |
|---|---|
| Eight routers, one on the old version | Eight minutes of one router sending 800 orders a second |
| A rollback with the switch left on | All eight sending, until the connections are pulled |
| The same bad release with limits at the gateway | The misbehaving router cut off after three seconds |
| A release that checks versions first | The switch never turned on |

## Run it

```bash
python3 deploy.py
dotnet run Deploy.cs
```

Both print the same output.

## What it prints

```
the summer deploy: 8 routers, router 8 missed, the old SWEEP flag reused for the venue split
  9:30:00 to 9:38:00  router 8 sweeps:                     384,040 orders sent
  9:38:00             'roll back' routers 1-7, flag left on: all 8 sweep
  9:40:00             someone pulls the exchange sessions
  customer orders: 1,200   orders sent: 1,143,240   shares no customer asked for: 1,106,153

the same bad deploy, with limits in the gateway (outside the router)
  router 8 over 50/s for 2 s: kill switch cut it off at 9:30:03; routers cut off: 1
  customer orders: 1,200   orders sent: 1,299   refused: 1,500   shares no customer asked for: 0

automated deploy, version check, new flag name, sweep code deleted
  versions: 4.12 4.12 4.12 4.12 4.12 4.12 4.12 4.11
  turn on VENUE_SPLIT? no: router 8 reports 4.11, deploy stopped
  customer orders: 1,200   orders sent: 1,200   shares no customer asked for: 0
```

One router for eight minutes sends 384,040 orders. Rolling the other seven back, with the switch still on,
takes the total to 1,143,240 in two more minutes. With limits at the gateway, the same broken router is cut off
at 9:30:03, and no customer gets a share they didn't ask for. With a release that checks every server's version
before the switch goes on, the mismatch is seen and nothing unusual happens at all.

## How it works

- **A customer order** arrives at each router every four seconds, for 10 to 200 shares.
- **A router on the old version** with the switch on puts the order into a loop that sends one-share orders and
  never counts them as filled. Each such router sends 800 a second, the most its connection carries.
- **The rollback** puts every router on the old version at 9:38. The switch is configuration, so it stays on.
- **The gateway's limits:** at most 50 orders a second from one router, and never more shares sent for an order
  than the order asked for. Two seconds over the rate and that router is cut off.
- **The release check** compares the versions the eight routers report. If they aren't all the same, the switch
  isn't turned on.

## Try it

Set `RATE_LIMIT` to `800`, as though nobody had set one. With the gateway's check on quantity still in place,
how many shares does nobody ask for? Then think about what a check on quantity can't stop.
