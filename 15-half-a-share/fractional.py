MICRO = 1_000_000
ORDERS = 20_000
LOW, TARGET, HIGH, MAX = 100, 200, 300, 400
BATCH_MINUTES = 5


class Lcg:

    def __init__(self, seed):
        self.state = seed

    def next(self, n):
        self.state = (self.state * 1664525 + 1013904223) % 2**32
        return (self.state >> 8) % n


def price(minute):
    return 52_30 - minute // 4 + (minute * 7919) % 7 - 3


def clock(minute):
    return f"{9 + (30 + minute) // 60}:{(30 + minute) % 60:02d}"


def shares(micro):
    sign = "-" if micro < 0 else ""
    m = abs(micro)
    return f"{sign}{m // MICRO:,}.{m % MICRO // 10_000:02d}"


def shares6(micro):
    sign = "+" if micro > 0 else "-" if micro < 0 else ""
    m = abs(micro)
    return f"{sign}{m // MICRO}.{m % MICRO:06d}"


def money(micro_cents):
    sign = "-" if micro_cents < 0 else ""
    cents = (abs(micro_cents) + MICRO // 2) // MICRO
    return f"{sign}${cents // 100:,}.{cents % 100:02d}"


def make_orders():
    rng = Lcg(1302)
    orders, maya = [], None
    for i in range(ORDERS):
        minute = i * 390 // ORDERS
        side = "sell" if rng.next(100) < 15 else "buy"
        amount = 5_00 + rng.next(45_01)
        if maya is None and minute == 42:
            side, amount, maya = "buy", 26_00, i
        orders.append((minute, side, amount))
    return orders, maya


def one_share_each(orders):
    held = customers = inventory_record = cash = 0
    exchange = given_away = 0
    for minute, side, amount in orders:
        p = price(minute)
        exact = amount * MICRO // p
        if side == "buy":
            alloc = -(-amount * 10_000 // p) * 100
            held += MICRO
            exchange += 1
            cash += amount * MICRO - p * MICRO
            customers += alloc
            inventory_record += MICRO - exact
        else:
            alloc = amount * 10_000 // p * 100
            cash -= amount * MICRO
            customers -= alloc
            inventory_record += exact
        given_away += abs(alloc - exact)
    close = price(390)
    firm = held - customers
    return {"exchange": exchange, "firm": firm, "firm_value": firm * close,
            "result": cash + firm * close, "given_away": given_away,
            "break": customers + inventory_record - held}


def inventory_batches(orders):
    p0 = price(0)
    inventory = held = TARGET * MICRO
    cash = -TARGET * p0 * MICRO
    customers = kept = 0
    scheduled = early = 0
    peak, peak_value = inventory, inventory * p0
    fills = {}

    def trade(p):
        nonlocal inventory, held, cash
        if inventory < TARGET * MICRO:
            whole = -(-(TARGET * MICRO - inventory) // MICRO)
            inventory, held, cash = inventory + whole * MICRO, held + whole * MICRO, cash - whole * p * MICRO
        else:
            whole = (inventory - TARGET * MICRO) // MICRO
            inventory, held, cash = inventory - whole * MICRO, held - whole * MICRO, cash + whole * p * MICRO

    next_batch = BATCH_MINUTES
    for i, (minute, side, amount) in enumerate(orders):
        while minute >= next_batch:
            if inventory < LOW * MICRO or inventory > HIGH * MICRO:
                trade(price(next_batch))
                scheduled += 1
            next_batch += BATCH_MINUTES
        p = price(minute)
        if side == "buy":
            qty = amount * MICRO // p
            if qty > inventory:
                trade(p)
                early += 1
            inventory -= qty
            customers += qty
            cash += amount * MICRO
            kept += amount * MICRO - qty * p
            fills[i] = (qty, p)
        else:
            qty = -(-amount * MICRO // p)
            inventory += qty
            customers -= qty
            cash -= amount * MICRO
            kept += qty * p - amount * MICRO
            if inventory > MAX * MICRO:
                trade(p)
                early += 1
        if inventory > peak:
            peak, peak_value = inventory, inventory * p
    close = price(390)
    return {"exchange": scheduled + early, "scheduled": scheduled, "early": early,
            "peak": peak, "peak_value": peak_value, "result": cash + inventory * close,
            "kept": kept, "break": customers + inventory - held, "fills": fills}


if __name__ == "__main__":
    orders, maya = make_orders()
    buys = sum(1 for o in orders if o[1] == "buy")
    total = sum(o[2] for o in orders)
    print(f"XNAM, one trading day: {ORDERS:,} dollar orders ({buys:,} buys, {ORDERS - buys:,} sells), {money(total * MICRO)} in total")
    print(f"price {money(price(0) * MICRO)} at the open, {money(price(390) * MICRO)} at the close")
    print()
    a = one_share_each(orders)
    print("1. one whole share per buy order, the rest kept by the firm")
    print(f"  orders sent to the exchange:          {a['exchange']:,}")
    print(f"  firm's own XNAM at the close:         {shares(a['firm'])} shares ({money(a['firm_value'])})")
    print(f"  firm's result, XNAM valued at close:  {money(a['result'])}")
    print(f"  rounding in the customer's favour:    {shares6(a['given_away'])} shares handed out unpaid")
    print(f"  records minus shares really held:     {shares6(a['break'])} shares   <- the night's reconciliation break")
    print()
    b = inventory_batches(orders)
    print(f"2. inventory account, top-ups every {BATCH_MINUTES} minutes, rounded down to 6 decimals, cap {MAX} shares")
    print(f"  orders sent to the exchange:          {b['exchange']:,} ({b['scheduled']} on schedule, {b['early']} early)")
    print(f"  firm's own XNAM, most at any time:    {shares(b['peak'])} shares ({money(b['peak_value'])})")
    print(f"  firm's result, XNAM valued at close:  {money(b['result'])}")
    print(f"  rounding down, kept by the firm:      {money(b['kept'])} over {ORDERS:,} orders")
    print(f"  records minus shares really held:     {shares6(b['break'])} shares")
    print()
    qty, p = b["fills"][maya]
    minute = orders[maya][0]
    print(f"maya, TB-1002: $26.00 of XNAM at {clock(minute)}")
    print(f"  filled at once from inventory: {shares6(qty)[1:]} shares at {money(p * MICRO)}")
