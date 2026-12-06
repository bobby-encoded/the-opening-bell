# /// script
# requires-python = ">=3.15"
# dependencies = ["httpx2"]
# ///

import asyncio
import sys

import httpx2

PORT = int(sys.argv[1]) if len(sys.argv) > 1 else 8001
BASE = f"http://127.0.0.1:{PORT}"


def money(cents):
    return ("-" if cents < 0 else "") + f"${abs(cents) / 100:,.2f}"


async def run(client, mode, orders):
    await client.post(f"{BASE}/reset")
    replies = await asyncio.gather(*(client.post(f"{BASE}/orders", params={"mode": mode}, json=o) for o in orders))
    accepted = sum(r.json()["status"] == "accepted" for r in replies)
    available = (await client.get(f"{BASE}/accounts/TB-1001")).json()["available_cents"]
    print(f"  {mode:<16} {accepted} of {len(orders)} accepted, available after: {money(available)}")


async def main():
    maya = [
        {"account_id": "TB-1001", "symbol": "LDLM", "qty": 40, "limit_price": 41.20},
        {"account_id": "TB-1001", "symbol": "XNAM", "qty": 20, "limit_price": 50.00},
    ]
    burst = [{"account_id": "TB-1001", "symbol": "XNAM", "qty": 10, "limit_price": 50.00}] * 10
    async with httpx2.AsyncClient(timeout=10) as client:
        print(f"API on port {PORT}: maya's two orders, $2,000 in a cash account")
        for mode in ("check-then-hold", "reserve"):
            await run(client, mode, maya)
        print("ten $500 orders at the same moment")
        for mode in ("check-then-hold", "reserve"):
            await run(client, mode, burst)


if __name__ == "__main__":
    asyncio.run(main())
