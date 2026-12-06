# 21 · A phone on a train

## The idea

When a reader is slower than the stream it is reading, something has to give. You can hold the difference, slow
the sender down, or drop some of it. For live prices only one of those is right. A price is useful only until a
newer one exists, so for each reader keep one slot for each stock and let a new price overwrite the old one. The
memory is fixed, and the screen is current. Holding every update for a slow phone ends with a full server and a
screen showing prices from a minute ago.

## The story

maya's train goes into a tunnel with ten prices on her screen. Her phone's connection is still open and nothing
gets through. The quote server doesn't know. It keeps every update for her, in order, about 190 a second. When
she comes out on one bar of signal, 11,000 are waiting and more arrive faster than her phone can read. Her screen
shows a price that is 84 seconds old with nothing to say so. Then the server, doing the same for 3,000 other slow
phones, runs out of memory and drops 25,000 customers.

## What it builds

| Part | What it shows |
|---|---|
| One phone, ten stocks, ten minutes | A tunnel for a minute, then a weak signal that carries 40 updates a second |
| A queue with no limit | The buffer, the age of the price on screen, and when the server runs out of memory |
| The same on a server with four times the memory | Eight more minutes |
| A queue of 1,000 that drops the oldest | A safe server and a wrong price for the quiet stock |
| One slot for each stock, latest wins | 2 KB for each phone and a screen 0.2 seconds behind |
| Closing a stuck connection | A reconnect that begins with a snapshot |

## Run it

```bash
python3 slow_client.py
dotnet run SlowClient.cs
```

Both print the same output.

## What it prints

```
maya's phone, 10 symbols, tunnel 9:30:10 to 9:31:10, weak signal after; her screen at 9:31:40
                                      buffer   LDLM age    XNAM    server   out of
                                  per client  on screen  behind    memory   memory
  unbounded queue (as it ran)         3.4 MB     83.7 s       6   12.0 GB  9:31:53
  unbounded, 48 GB server            15.7 MB     83.7 s       6   48.0 GB  9:39:02
  bounded 1,000, drop oldest        195.3 KB      5.3 s       1    2.6 GB    never
  conflate, latest wins               2.0 KB      0.2 s       0    2.0 GB    never
  + close at 30 s, snapshot           2.0 KB      0.2 s       0    2.0 GB    never

with close: connection closed at 9:30:40, resubscribed at 9:31:10 with a snapshot of 10 prices
```

With no limit, maya's price for `LDLM` is 83.7 seconds old at 9:31:40 and the server is dead by 9:31:53. Four
times the memory moves that to 9:39:02 and changes nothing on her screen. A queue of 1,000 saves the server, but
the screen is still 5.3 seconds behind and the quiet stock, `XNAM`, is wrong: its one update was dropped to make
room for the busy one. One slot for each stock uses 2 KB and shows every stock's latest price, 0.2 seconds
behind.

## How it works

- **Time** moves 50 ms at a time. The link carries 25 updates a step before the tunnel, none inside it, and 2 a
  step afterwards.
- **Ten stocks** update at different speeds. `LDLM` changes every 10 ms. `XNAM` changes once every 15 seconds.
- **The queue designs** add every update to a queue and send from the front. The bounded one drops the oldest
  when it passes 1,000.
- **The slot design** keeps the latest update for each stock and a note of which stocks have something unsent.
  It sends each stock at most four times a second, the longest-waiting first.
- **Closing:** after 30 seconds of sending nothing, the connection is closed. When the link returns, the phone
  gets the latest price of all ten stocks first.
- **Server memory** is 2 GB plus 3,000 slow phones' buffers.

## Try it

Set `MIN_GAP` to `1_000`, one update a second for each stock, and see what happens to the age of `LDLM`. Then
make the weak signal carry 10 updates a second, and try the bounded queue at 100.
