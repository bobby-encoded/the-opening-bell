LIMIT, QTY = 41_20, 40
CASH = 2_000_00


def money(cents):
    return ("-" if cents < 0 else "") + f"${abs(cents) / 100:,.2f}"


EVENTS = [
    ("9:15:00.040", "report", "E1", 0, 0, 0, 40),
    ("9:30:00.120", "report", "E2", 25, 41_05, 25, 15),
    ("9:31:10.000", "maya buys", None, 17, 52_30, None, None),
    ("9:41:02.300", "report", "E2", 25, 41_05, 25, 15),
    ("9:52:30.500", "report", "E3", 15, 41_20, 40, 0),
]


class Account:
    def __init__(self):
        self.cash, self.reserved, self.ldlm = CASH, QTY * LIMIT, 0

    def available(self):
        return self.cash - self.reserved

    def buy_xnam(self, qty, price):
        cost = qty * price
        if self.available() < cost:
            return "rejected: insufficient buying power"
        self.reserved += cost
        return f"accepted, {money(cost)} held"


class NaiveOrder:
    def __init__(self, account):
        self.a, self.status, self.hold = account, "accepted", QTY * LIMIT

    def on_report(self, exec_id, qty, price, cum, leaves):
        if qty == 0:
            return "ok"
        self.status = "filled"
        self.a.cash -= qty * price
        self.a.ldlm += qty
        self.a.reserved -= self.hold
        self.hold = 0
        return "ok"


ALLOWED = {
    "pending_new": {"new", "rejected"},
    "new": {"partially_filled", "filled", "expired", "pending_cancel"},
    "partially_filled": {"partially_filled", "filled", "expired", "pending_cancel"},
    "filled": set(), "rejected": set(), "expired": set(),
}


class Order:
    def __init__(self, account):
        self.a, self.status, self.hold = account, "pending_new", QTY * LIMIT
        self.filled, self.applied = 0, set()

    def on_report(self, exec_id, qty, price, cum, leaves):
        if exec_id in self.applied:
            return f"ignored: {exec_id} already applied"
        if qty == 0:
            target = "new"
        else:
            target = "filled" if leaves == 0 else "partially_filled"
        if target not in ALLOWED[self.status]:
            return f"flagged: {self.status} -> {target} is not allowed"
        if self.filled + qty != cum:
            return f"flagged: we'd have {self.filled + qty} filled, the exchange says {cum}"
        if qty:
            self.a.cash -= qty * price
            self.a.ldlm += qty
            self.a.reserved -= qty * LIMIT
            self.hold -= qty * LIMIT
            self.filled += qty
        self.applied.add(exec_id)
        self.status = target
        return "ok"


def run(order_cls):
    account = Account()
    order = order_cls(account)
    lines = [f"  {'9:15:00.000':<13}{'sent to the exchange':<29}{'status ' + order.status:<26}"
             f"LDLM {account.ldlm:>2}  cash {money(account.cash):<10} available {money(account.available())}"]
    for i, (time, kind, exec_id, qty, price, cum, leaves) in enumerate(EVENTS):
        if kind == "maya buys":
            what = f"maya: buy {qty} XNAM @ {price / 100:.2f}"
            lines.append(f"  {time:<13}{what:<29}{account.buy_xnam(qty, price)}")
            continue
        resent = any(e[2] == exec_id for e in EVENTS[:i])
        what = f"{exec_id}: new" if qty == 0 else f"{exec_id}: trade {qty} @ {price / 100:.2f}"
        if resent:
            what = f"{exec_id} again (resent)"
        result = order.on_report(exec_id, qty, price, cum, leaves)
        if result != "ok":
            lines.append(f"  {time:<13}{what:<29}{result}")
            continue
        lines.append(f"  {time:<13}{what:<29}{'status ' + order.status:<26}"
                     f"LDLM {account.ldlm:>2}  cash {money(account.cash):<10} available {money(account.available())}")
    return lines, account


if __name__ == "__main__":
    print(f"maya's order TB-88255: buy {QTY} LDLM, limit {money(LIMIT)}, {money(QTY * LIMIT)} held from {money(CASH)}")
    print()
    print("naive handler (\"a fill means filled\")")
    lines, naive = run(NaiveOrder)
    print("\n".join(lines))
    print()
    print("state machine (the exchange's reports drive it)")
    lines, fixed = run(Order)
    print("\n".join(lines))
    print()
    paid = 25 * 41_05 + 15 * 41_20
    print(f"the exchange says: 40 LDLM bought for {money(paid)}; cash should be {money(CASH - paid)}")
    print(f"  naive:          LDLM {naive.ldlm}, cash {money(naive.cash)}")
    print(f"  state machine:  LDLM {fixed.ldlm}, cash {money(fixed.cash)}")
