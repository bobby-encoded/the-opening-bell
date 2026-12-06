START_SHARES, START_CASH = 200, 15_000_00
LIMIT = 42_00


def money(cents):
    return ("-" if cents < 0 else "") + f"${abs(cents) / 100:,.2f}"


EVENTS = [
    ("10:11:58.030", "report", ("TB-88310", "E1", "new", 0, 0)),
    ("10:12:00.010", "leo taps cancel", "TB-88310"),
    ("10:12:00.900", "leo sells", 200),
    ("10:12:01.150", "report", ("TB-88310", "E2", "trade", 100, 42_00)),
    ("10:12:01.160", "report", ("TB-88310", "E3", "cancelled", 50, 0)),
    ("10:12:01.500", "leo sells what's available", None),
    ("10:12:03.000", "exchange fills $41.80 sell", None),
]

TOO_LATE = [
    ("10:11:58.030", "report", ("TB-88310", "E1", "new", 0, 0)),
    ("10:12:00.010", "leo taps cancel", "TB-88310"),
    ("10:12:01.150", "report", ("TB-88310", "E2", "trade", 150, 42_00)),
    ("10:12:01.160", "report", ("TB-88310", "E3", "cancel rejected", 0, 0)),
]


class Order:
    def __init__(self, oid, qty, price):
        self.id, self.qty, self.price = oid, qty, price
        self.status, self.filled = "new", 0


class Broker:

    def __init__(self, version):
        self.v = version
        self.shares, self.cash, self.held = START_SHARES, START_CASH, {}
        self.orders = {"TB-88310": Order("TB-88310", 150, LIMIT)}
        self.orders["TB-88310"].status = "pending_new"
        self.held["TB-88310"] = 150
        self.next_id = 88311

    def available(self):
        return self.shares - sum(self.held.values())

    def sell(self, qty, price):
        if qty <= 0:
            return "nothing available"
        if self.available() < qty:
            return f"rejected: only {self.available()} available"
        order = Order(f"TB-{self.next_id}", qty, price)
        self.next_id += 1
        self.orders[order.id] = order
        self.held[order.id] = qty
        return f"accepted {order.id}"

    def tap_cancel(self, oid):
        order = self.orders[oid]
        if self.v in (1, 2):
            order.status = "cancelled"
            self.held.pop(oid, None)
        else:
            order.status = "pending_cancel"
        return None

    def on_report(self, oid, kind, qty, price):
        order = self.orders[oid]
        if kind == "new":
            order.status = "new"
            return None
        final = order.status in ("cancelled", "filled")
        if kind == "trade":
            if final and self.v == 1:
                return f"ignored: {oid} is not open"
            if final and self.v == 3:
                return f"flagged: a trade for closed {oid}"
            self.shares -= qty
            self.cash += qty * price
            order.filled += qty
            if oid in self.held:
                self.held[oid] -= qty
            if final:
                return "late fill applied; still cancelled"
            if order.filled == order.qty:
                order.status = "filled"
                self.held.pop(oid, None)
            elif order.status != "pending_cancel":
                order.status = "partially_filled"
            return None
        if kind == "cancelled":
            if final:
                return f"ignored: {oid} is not open"
            order.status = "cancelled"
            self.held.pop(oid, None)
            return None
        if kind == "cancel rejected":
            if order.status == "pending_cancel":
                order.status = "partially_filled" if order.filled else "new"
            return f"too late to cancel: {oid} {order.status}"
        return None

    def open_sell_at_4180(self):
        return next((o for o in self.orders.values() if o.price == 41_80 and o.status not in ("filled", "cancelled")), None)


def describe(event, detail):
    if event == "report":
        oid, eid, kind, qty, price = detail
        if kind == "trade":
            return f"{eid}: {oid} trade {qty} @ {price / 100:.2f}"
        if kind == "cancelled":
            return f"{eid}: {oid} cancelled, {qty} open"
        return f"{eid}: {oid} {kind}"
    if event == "leo sells":
        return f"leo: sell {detail} @ 41.80"
    if event == "leo sells what's available":
        return "leo: sell what's available"
    if event == "leo taps cancel":
        return "leo taps cancel"
    return event


def run(version, events):
    b = Broker(version)
    truth_shares, truth_cash = START_SHARES, START_CASH
    lines = []
    for time, event, detail in events:
        note = None
        what = describe(event, detail)
        if event == "report":
            oid, eid, kind, qty, price = detail
            if kind == "trade":
                truth_shares -= qty
                truth_cash += qty * price
            note = b.on_report(oid, kind, qty, price)
        elif event == "leo taps cancel":
            note = b.tap_cancel(detail)
        elif event == "leo sells":
            note = b.sell(detail, 41_80)
        elif event == "leo sells what's available":
            note = b.sell(b.available(), 41_80)
        else:
            order = b.open_sell_at_4180()
            if order is None:
                continue
            qty = order.qty
            what = f"E4: {order.id} trade {qty} @ 41.80"
            truth_shares -= qty
            truth_cash += qty * 41_80
            note = b.on_report(order.id, "trade", qty, 41_80) or f"{order.id} {order.status}"
        state = f"TB-88310 {b.orders['TB-88310'].status}"
        numbers = f"LDLM {b.shares:>4}  held {sum(b.held.values()):>3}  available {b.available():>4}"
        lines.append(f"  {time:<14}{what:<33}{(note or state):<40}{numbers}")
    return lines, b, truth_shares, truth_cash


if __name__ == "__main__":
    print("leo's order TB-88310: sell 150 LDLM, limit $42.00; he holds 200 LDLM")
    print("on the exchange: 100 filled at 10:12:00.008; the cancel arrived at 10:12:00.015; 50 cancelled")
    titles = {1: '1. "cancel sent" means cancelled',
              2: "2. the same, plus late fills applied",
              3: "3. pending_cancel until the exchange answers"}
    for v in (1, 2, 3):
        print()
        print(titles[v])
        lines, b, ts, tc = run(v, EVENTS)
        print("\n".join(lines))
        brk = b.shares - ts
        verdict = f"break: {abs(brk)} shares" if brk else "no break"
        print(f"  books: LDLM {b.shares}, cash {money(b.cash)}   exchange: LDLM {ts}, cash {money(tc)}   {verdict}")
        if ts < 0:
            print(f"  leo is short {-ts} LDLM he never meant to sell")
    print()
    print("what if all 150 had filled before the cancel arrived? (version 3)")
    lines, *_ = run(3, TOO_LATE)
    print("\n".join(lines))
