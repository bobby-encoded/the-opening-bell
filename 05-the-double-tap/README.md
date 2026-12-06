# 05 · The double tap

## The idea

When an app sends an order and hears nothing back, it can't tell whether the order was placed. So it tries again,
and the server must be able to recognise the second attempt as the same order. The only one who knows that two
requests are the same order is the sender. So the app names the order once, when the customer taps, and sends that
name with every attempt. The server remembers the name and answers a repeat with its first answer.

## The story

maya's train goes into a tunnel as she taps Buy. The app hears nothing, retries twice, and finally shows
"rejected: insufficient buying power". Her first attempt had got through and been accepted. The two retries were
treated as new orders and rejected because the first had already set her money aside. The order she was told had
failed fills at the bell. leo, with more cash in his account, gets three orders from one tap.

## What it builds

| Part | What it shows |
|---|---|
| Four taps, eight requests, four lost replies | The same traffic sent through four designs, across six gateway servers |
| No key | Every retry becomes a new order |
| "Same details within 5 seconds is a retry" | A guess that is wrong in both directions |
| A key remembered on each server | A retry that lands on another server looks new |
| A key remembered where the order is decided | One order per tap, and every repeat gets the first answer |
| [A lab](lab/) | Real retries against a real Postgres, fixed with a unique insert |

## Run it

```bash
python3 client_order_ids.py
dotnet run ClientOrderIds.cs
```

Both print the same output.

## What it prints

```
8:51 on the train: 4 orders tapped, 8 requests sent, 4 replies lost

  version                                  placed  extra  lost   maya's app shows
  1. no key, the app retries                    6      2     0   rejected: insufficient buying power
  2. same details within 5 s = retry            4      1     1   rejected: insufficient buying power
  3. client order ID, kept per server           6      2     0   accepted TB-88201
  4. client order ID, kept in partition         4      0     0   accepted TB-88201

version 4, request by request
   0.0 s  maya buy 40 LDLM @ 41.20   maya-ph-0001  server 1  new   -> accepted TB-88201  (reply lost)
   1.0 s  leo  sell 50 LDLM @ 42.00  leo-ph-0001   server 2  new   -> accepted TB-88202
   2.5 s  leo  sell 50 LDLM @ 42.00  leo-ph-0002   server 3  new   -> accepted TB-88203
   3.0 s  maya buy 40 LDLM @ 41.20   maya-ph-0001  server 4  seen  -> accepted TB-88201  (reply lost)
   4.0 s  leo  buy 20 XNAM @ 52.40   leo-ph-0003   server 5  new   -> accepted TB-88204  (reply lost)
   7.0 s  leo  buy 20 XNAM @ 52.40   leo-ph-0003   server 6  seen  -> accepted TB-88204  (reply lost)
   9.0 s  maya buy 40 LDLM @ 41.20   maya-ph-0001  server 1  seen  -> accepted TB-88201
  13.0 s  leo  buy 20 XNAM @ 52.40   leo-ph-0003   server 2  seen  -> accepted TB-88204

same key, different order (maya-ph-0001: buy 400 LDLM @ 41.20)
  -> rejected: client order ID already used for a different order
```

Four taps should place four orders. With no key there are six. The five-second rule also gets four, for the wrong
reasons: it drops a sale leo made on purpose and lets one of his retries through. A key kept on each server is no
better than no key. Only the last design places four, loses none, and shows maya the truth.

## How it works

- **A tap** has a client order ID made once, such as `maya-ph-0001`. Every request for that tap carries it.
- **Requests** are handed to six gateway servers in turn. Some replies are marked as lost, so the app retries.
- **The partition** is where an order is checked and placed. It holds the cash, as in chapter 4.
- **Design 4** looks up the account and the ID in the partition's own memory. A new ID is placed and its answer
  remembered. A known ID gets the remembered answer. A known ID with different details is rejected.
- **"Extra"** counts orders placed beyond one per tap. **"Lost"** counts taps that placed nothing.

## Try it

Set `SERVERS` to `1` and run it again. Design 3 now behaves like design 4. Why, and why is that no reason to use
it? Then raise `WINDOW` to `10.0` and see what the five-second rule does to leo's orders.
