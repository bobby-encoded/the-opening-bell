"""The ledger service is stopped in the middle of the day.

It stops and starts containers, so it needs the Python services (Docker Compose) to be up:

    python3 restart.py

Orders are still taken and filled, because nothing waits for the ledger. Its copy of each report waits in
its queue, and it catches up when it comes back, with everything it had saved before still there.
"""
import json
import pathlib
import subprocess
import time
import urllib.request

COMPOSE_FOLDER = pathlib.Path(__file__).resolve().parent.parent / "python"
ORDERS, LEDGER, EXCHANGE = 55461, 55462, 55463


def call(port, path, body=None, method=None):
    data = json.dumps(body).encode() if body is not None else None
    request = urllib.request.Request(f"http://localhost:{port}{path}", data=data,
                                     method=method or ("POST" if data is not None else "GET"),
                                     headers={"Content-Type": "application/json"})
    with urllib.request.urlopen(request, timeout=10) as response:
        return json.loads(response.read())


def compose(*args):
    subprocess.run(["docker", "compose", *args], check=True, capture_output=True, cwd=COMPOSE_FOLDER)


def wait_until(check):
    for _ in range(600):
        try:
            if check():
                return
        except Exception:
            pass
        time.sleep(0.1)
    raise SystemExit("the services did not settle")


def place(account, key, side, qty, limit_cents):
    return call(ORDERS, "/orders", {"account": account, "client_order_id": key, "side": side, "symbol": "LDLM",
                                    "qty": qty, "limit_cents": limit_cents})["answer"]


for port in (ORDERS, EXCHANGE, LEDGER):
    call(port, "/admin/reset", method="POST")
call(EXCHANGE, "/bell", method="POST")

print(f"  maya buys 40 LDLM at $41.20   -> {place('TB-1001', 'maya-ph-0001', 'buy', 40, 4120)}")
wait_until(lambda: call(LEDGER, "/close")["trades_posted"] == 2)
print(f"  ledger: {call(LEDGER, '/close')['entries']} entries")

compose("stop", "ledger")
print("the ledger service is stopped")
print(f"  leo sells 150 LDLM at $42.00  -> {place('TB-2002', 'leo-ph-0002', 'sell', 150, 4200)}")
wait_until(lambda: call(ORDERS, "/orders/88202")["status"] == "partially_filled")
print(f"  order status: {call(ORDERS, '/orders/88202')['status']}")

compose("start", "ledger")
print("the ledger service is started again")
wait_until(lambda: call(LEDGER, "/close")["trades_posted"] == 3)
ledger = call(LEDGER, "/close")
print(f"  ledger: {ledger['entries']} entries, assets that don't add to zero: {ledger['assets_off']}")
