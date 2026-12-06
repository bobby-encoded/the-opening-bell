"""The scripted day for build 2: an HTTP client, nothing more. It works against the Python or the C# services.

Run it:  python3 day.py
"""
import json
import time
import urllib.request

ORDERS, LEDGER, EXCHANGE = "http://localhost:55461", "http://localhost:55462", "http://localhost:55463"


def call(base, path, body=None, method=None):
    data = json.dumps(body).encode() if body is not None else None
    request = urllib.request.Request(base + path, data=data, method=method or ("POST" if data is not None else "GET"),
                                     headers={"Content-Type": "application/json"})
    with urllib.request.urlopen(request, timeout=10) as response:
        return json.loads(response.read())


def money(cents):
    return f"${cents // 100:,}.{cents % 100:02d}"


def place(account, key, side, symbol, qty, limit_cents):
    return call(ORDERS, "/orders", {"account": account, "client_order_id": key, "side": side, "symbol": symbol,
                                    "qty": qty, "limit_cents": limit_cents})["answer"]


def wait_for(order_id, status):
    # Reports arrive through the broker, a moment after the order is placed. Nothing here sleeps for a
    # fixed time and hopes: it asks until the order reaches the state it is waiting for.
    for _ in range(200):
        if call(ORDERS, f"/orders/{order_id}")["status"] == status:
            return
        time.sleep(0.05)
    raise SystemExit(f"TB-{order_id} never became {status}")


def wait_until(check):
    for _ in range(200):
        if check():
            return
        time.sleep(0.05)
    raise SystemExit("the services did not settle")


def main():
    # The order service first: once its outbox is empty, nothing new can reach the other two.
    for base in (ORDERS, EXCHANGE, LEDGER):
        call(base, "/admin/reset", method="POST")
    say = lambda what, result: print(f"  {what:<44} -> {result}")

    print("orders")
    say("maya buys 40 LDLM at $41.20", place("TB-1001", "maya-ph-0001", "buy", "LDLM", 40, 4120))
    say("her app retries the same tap", place("TB-1001", "maya-ph-0001", "buy", "LDLM", 40, 4120))
    say("maya's plan buys 19 XNAM at $52.40", place("TB-1001", "maya-plan-0301", "buy", "XNAM", 19, 5240))
    say("leo buys 100 KTWK at $18.90", place("TB-2002", "leo-ph-0001", "buy", "KTWK", 100, 1890))
    say("leo sells 150 LDLM at $42.00", place("TB-2002", "leo-ph-0002", "sell", "LDLM", 150, 4200))

    wait_until(lambda: call(ORDERS, "/close")["outbox_waiting"] == 0 and call(EXCHANGE, "/record")["resting"] == 2)
    print("\n9:30, the opening bell")
    call(EXCHANGE, "/bell", method="POST")
    wait_for(88201, "filled")
    wait_for(88205, "partially_filled")
    say("leo taps cancel", call(ORDERS, "/orders/88205/cancel", method="POST")["answer"])
    wait_for(88205, "cancelled")
    wait_until(lambda: call(LEDGER, "/close")["trades_posted"] == 3 and call(LEDGER, "/close")["dead_letters"] == 1
               and call(ORDERS, "/close")["dead_letters"] == 1)

    print("\nreports from the exchange, as each order saw them")
    for order_id in (88201, 88205):
        for line in call(ORDERS, f"/orders/{order_id}")["history"]:
            print(f"  TB-{order_id}  {line}")

    orders, ledger, exchange = call(ORDERS, "/close"), call(LEDGER, "/close"), call(EXCHANGE, "/record")["trades"]
    print("\nat the close")
    for a in orders["accounts"]:
        print(f"  {a['account']} {a['owner']:<5} cash {money(a['cash_cents']):>10}   held {money(a['reserved_cents'])}   LDLM {a['ldlm']}")
    print("  orders        " + ", ".join(orders["orders"]))
    drift = sum(1 for a in orders["accounts"] if ledger["cash_cents"].get(a["account"]) != a["cash_cents"])
    print(f"  ledger        {ledger['entries']} entries, assets that don't add to zero: {ledger['assets_off']}, "
          f"cash balances that differ from the ledger: {drift}")
    breaks = {t["exec_id"] for t in exchange} ^ set(ledger["trades"])
    print(f"  reconciliation {len(exchange)} trades at the exchange, {ledger['trades_posted']} in our books, "
          f"breaks: {len(breaks)}")

    print("\nwhat the broker carried")
    print(f"  order service  {orders['outbox_sent']} messages sent from the outbox, {orders['outbox_waiting']} waiting")
    print(f"  order service  {orders['reports_applied']} reports applied, {orders['dead_letters']} in its dead-letter queue")
    print(f"  ledger service {ledger['trades_posted']} trades posted, {ledger['dead_letters']} in its dead-letter queue")


if __name__ == "__main__":
    main()
