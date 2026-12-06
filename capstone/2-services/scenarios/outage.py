"""The broker goes down in the middle of the day.

It stops and starts containers, so it needs the Python services (Docker Compose) to be up:

    python3 outage.py

An order placed while the broker is down is still accepted, because the message to the exchange is saved
in the order service's own database. It is delivered when the broker comes back.
"""
import json
import pathlib
import subprocess
import time
import urllib.request

COMPOSE_FOLDER = pathlib.Path(__file__).resolve().parent.parent / "python"
ORDERS = "http://localhost:55461"


def call(path, body=None, method=None):
    data = json.dumps(body).encode() if body is not None else None
    request = urllib.request.Request(ORDERS + path, data=data, method=method or ("POST" if data is not None else "GET"),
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


for port in (55461, 55463, 55462):
    urllib.request.urlopen(urllib.request.Request(f"http://localhost:{port}/admin/reset", method="POST"), timeout=10)

urllib.request.urlopen(urllib.request.Request("http://localhost:55463/bell", method="POST"), timeout=10)
compose("stop", "broker")
print("the broker is stopped")
answer = call("/orders", {"account": "TB-1001", "client_order_id": "maya-ph-0001", "side": "buy", "symbol": "LDLM",
                          "qty": 40, "limit_cents": 4120})["answer"]
print(f"  maya buys 40 LDLM at $41.20   -> {answer}")
waiting = call("/close")["outbox_waiting"]
print(f"  messages waiting in the outbox: {waiting}   order status: {call('/orders/88201')['status']}")

compose("start", "broker")
print("the broker is started again")
wait_until(lambda: call("/orders/88201")["status"] == "filled")
print(f"  messages waiting in the outbox: {call('/close')['outbox_waiting']}   order status: {call('/orders/88201')['status']}")
for line in call("/orders/88201")["history"]:
    print(f"  TB-88201  {line}")
