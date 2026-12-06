UNIT = 10_000


def money(units, places=2):
    sign = "-" if units < 0 else ""
    units = abs(units)
    whole, frac = divmod(units, UNIT)
    frac_text = f"{frac:04d}"[:places]
    return f"{sign}${whole:,}.{frac_text}"


class Venue:
    def __init__(self, name, ask, size, fee):
        self.name, self.ask, self.size, self.fee = name, ask, size, fee
        self.session_up = True

    def cost_per_share(self):
        return self.ask + self.fee


def venues():
    return [Venue("LIST", 52_3400, 500, 30),
            Venue("EXB", 52_3200, 100, 30),
            Venue("ATSC", 52_3300, 150, 10)]


class ListingOnly:
    name = "listing only"

    def route(self, qty, limit, book):
        return [("LIST", qty)]


class LowestAsk:
    name = "lowest ask"

    def route(self, qty, limit, book):
        best = min(book, key=lambda v: v.ask)
        return [(best.name, qty)]


class BestPrice:
    name = "best price"

    def route(self, qty, limit, book):
        usable = [v for v in book if v.session_up and v.ask <= limit]
        usable.sort(key=lambda v: (v.cost_per_share(), v.name))
        children, left = [], qty
        for v in usable:
            take = min(v.size, left)
            if take:
                children.append((v.name, take))
                left -= take
        if left:
            children.append(("LIST", left))
        return children


def execute(children, limit, book):
    by_name = {v.name: v for v in book}
    filled = resting = paid = 0
    for name, qty in children:
        v = by_name[name]
        fill = min(qty, v.size) if v.ask <= limit else 0
        filled += fill
        resting += qty - fill
        paid += fill * (v.ask + v.fee)
    return filled, resting, paid


def describe(children):
    return ", ".join(f"{name} {qty}" for name, qty in children)


def part1():
    qty, limit = 300, 52_4000
    book = venues()
    print("leo buys 300 XNAM, limit $52.40, at 10:40")
    print("  venue  ask     shown  fee/share  ask + fee")
    for v in book:
        print(f"  {v.name:<5}  {money(v.ask)}  {v.size:>5}  {money(v.fee, 4)}    {money(v.cost_per_share(), 4)}")
    print()
    results = {}
    for strategy in (ListingOnly(), LowestAsk(), BestPrice()):
        children = strategy.route(qty, limit, book)
        filled, resting, paid = execute(children, limit, book)
        results[strategy.name] = paid
        print(f"  {strategy.name:<12} sent {describe(children):<26} filled {filled:>3}, resting {resting:>3}, paid {money(paid)}")
    saved = results["listing only"] - results["best price"]
    print(f"  best price saves {money(saved)} on this order against listing only")

    book = venues()
    book[1].session_up = False
    children = BestPrice().route(qty, limit, book)
    filled, resting, paid = execute(children, limit, book)
    print(f"  EXB down:    sent {describe(children):<26} filled {filled:>3}, resting {resting:>3}, paid {money(paid)}")
    print()
    book = venues()
    seen = " ".join(f"{v.name} {money(v.ask)[1:]}x{v.size}" for v in book)
    up = " ".join(v.name for v in book if v.session_up)
    print(f"  recorded with the order: strategy=best-price-v1, quotes seen {seen},")
    print(f"                           sessions up {up}, children {describe(BestPrice().route(qty, limit, book))}")


class Session:

    def __init__(self, expected):
        self.expected = expected
        self.held = {}
        self.seen_exec_ids = set()
        self.filled = 100
        self.open = 200

    def receive(self, seq, msg, poss_dup=False):
        if seq < self.expected:
            return f"seq {seq} again (PossDupFlag=Y): below {self.expected}, ignored" if poss_dup else f"seq {seq}: too low, end the session"
        if seq > self.expected:
            self.held[seq] = msg
            return f"expected {self.expected}, got {seq}: ResendRequest {self.expected}-{seq - 1}"
        line = self.apply(seq, msg, poss_dup)
        while self.expected in self.held:
            self.apply(self.expected, self.held.pop(self.expected), False)
        return line

    def apply(self, seq, msg, poss_dup):
        self.expected = seq + 1
        if msg is None:
            return f"seq {seq}: session message"
        if msg["exec_id"] in self.seen_exec_ids:
            return f"seq {seq}: {msg['exec_id']} already applied"
        self.seen_exec_ids.add(msg["exec_id"])
        if msg["order"] == "leo":
            self.filled += msg["qty"]
            self.open -= msg["qty"]
        return f"seq {seq}{' (PossDupFlag=Y)' if poss_dup else ''}: {msg['text']}, applied"


MISSED = {57: {"exec_id": "EXB-E-913", "order": "leo", "qty": 200, "text": "fill 200 XNAM at $52.40 for leo"},
          58: {"exec_id": "EXB-E-914", "order": "other", "qty": 0, "text": "new-order ack for another customer"}}


def part2():
    print("11:02:00 the EXB session drops for 6 seconds; EXB sends seq 57 (leo's 200 fill) and 58 while it's down")

    s = Session(expected=57)
    s.expected = 1
    print("  reset to 1 on logon:  EXB's logon is seq 1, we expect 1: no gap seen")
    s.receive(1, None)
    print(f"                        leo's order: filled {s.filled}, open {s.open}")
    print("                        11:20 leo cancels the 200: EXB says too late to cancel, already filled")

    s = Session(expected=57)
    print(f"  keep the numbers:     {s.receive(59, None)}")
    for seq in (57, 58):
        print(f"                        {s.receive(seq, MISSED[seq], poss_dup=True)}")
    print(f"                        {s.receive(57, MISSED[57], poss_dup=True)}")
    print(f"                        leo's order: filled {s.filled}, open {s.open}")


if __name__ == "__main__":
    part1()
    print()
    part2()
