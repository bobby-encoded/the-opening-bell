"""The script: what this stand-in exchange does with each order, so the day comes out the same every time."""

# By client order ID: a list of (exec ID, quantity, price in cents). E-1 appears twice on purpose:
# a real venue resends reports after a reconnect.
FILLS = {
    "maya-ph-0001": [("E-1", 25, 4105), ("E-1", 25, 4105), ("E-2", 15, 4120)],
    "leo-ph-0002": [("E-3", 100, 4200)],
}

# A report about an order nobody here placed. It is sent after leo's fills.
STRAY_AFTER = "leo-ph-0002"
STRAY = {"exec_id": "E-9", "order_id": 99999, "kind": "trade", "qty": 10, "price_cents": 4100,
         "account": "TB-0000", "side": "buy", "symbol": "LDLM"}
