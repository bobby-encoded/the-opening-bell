# /// script
# requires-python = ">=3.15"
# dependencies = ["httpx2"]
# ///

import asyncio
import sys
import uuid

import httpx2

PORT = int(sys.argv[1]) if len(sys.argv) > 1 else 8105
BASE = f"http://127.0.0.1:{PORT}"
MAYA = {"account_id": "TB-1001", "symbol": "LDLM", "side": "buy", "qty": 40, "limit_price": 41.20}
LEO = {"account_id": "TB-2002", "symbol": "LDLM", "side": "sell", "qty": 50, "limit_price": 42.00}


async def count(client):
    return (await client.get(f"{BASE}/orders/count")).json()["orders"]


async def tap(client, mode, order):
    body = {**order, "client_order_id": str(uuid.uuid4())}
    answers = []
    for timeout in (0.3, 0.3, 3.0):
        try:
            r = await client.post(f"{BASE}/orders", params={"mode": mode}, json=body, timeout=timeout)
            answers.append(r.json())
            break
        except httpx2.TimeoutException:
            continue
    await asyncio.sleep(1.2)
    return answers


async def main():
    async with httpx2.AsyncClient() as client:
        print(f"API on port {PORT}")
        print("maya taps Buy once; the answer is slow, so the app retries twice")
        for mode in ("no-key", "key"):
            await client.post(f"{BASE}/reset")
            answers = await tap(client, mode, MAYA)
            print(f"  {mode:<7} orders placed: {await count(client)}   the app's answer: {answers[-1]['status']}")

        print("leo sells 50 LDLM twice, on purpose (two taps, two keys)")
        await client.post(f"{BASE}/reset")
        for _ in range(2):
            await client.post(f"{BASE}/orders", params={"mode": "key"},
                              json={**LEO, "client_order_id": str(uuid.uuid4())}, timeout=3.0)
        print(f"  key     orders placed: {await count(client)}")

        print("five copies of one request at the same moment")
        for mode in ("no-key", "key"):
            await client.post(f"{BASE}/reset")
            body = {**MAYA, "client_order_id": str(uuid.uuid4())}
            replies = await asyncio.gather(*(client.post(f"{BASE}/orders", params={"mode": mode}, json=body, timeout=5.0)
                                             for _ in range(5)))
            ids = {r.json().get("order_id") for r in replies}
            print(f"  {mode:<7} orders placed: {await count(client)}   different order IDs in the answers: {len(ids)}")

        print("the same key sent with a different quantity")
        await client.post(f"{BASE}/reset")
        body = {**MAYA, "client_order_id": str(uuid.uuid4())}
        await client.post(f"{BASE}/orders", params={"mode": "key"}, json=body, timeout=3.0)
        r = await client.post(f"{BASE}/orders", params={"mode": "key"}, json={**body, "qty": 400}, timeout=3.0)
        print(f"  key     HTTP {r.status_code}: {r.json()['reason']}")


if __name__ == "__main__":
    asyncio.run(main())
