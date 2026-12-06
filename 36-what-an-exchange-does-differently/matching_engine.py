ORDERS = [
    ("sell", 500, 18_45, "firm A"),
    ("sell", 400, 18_50, "firm A"),
    ("buy", 800, 18_40, "firm B"),
    ("buy", 600, 18_38, "firm C"),
    ("buy", 700, 18_40, "firm D"),
    ("buy", 300, 18_40, "leo"),
    ("buy", 200, 18_41, "firm C"),
    ("sell", 1_200, 18_40, "firm E"),
    ("buy", 500, 18_40, "firm F"),
    ("sell", 900, 18_39, "firm E"),
]
LEO = 6


def money(cents):
    return f"${cents // 100}.{cents % 100:02d}"


def ordinal(n):
    return {1: "1st", 2: "2nd", 3: "3rd"}.get(n, f"{n}th")


def fnv1a(text):
    h = 0x811C9DC5
    for byte in text.encode():
        h = ((h ^ byte) * 0x01000193) & 0xFFFFFFFF
    return h


class OrderBook:

    def __init__(self):
        self.levels = {"buy": {}, "sell": {}}
        self.md_seq = 0
        self.trades = []
        self.filled = {}

    def publish(self):
        self.md_seq += 1
        return self.md_seq

    def best(self, side):
        prices = self.levels[side]
        if not prices:
            return None
        return max(prices) if side == "buy" else min(prices)

    def apply(self, seq, msg, out=None):
        if msg[0] == "cancel":
            return self.cancel(msg[1], out)
        side, qty, price, who = msg
        order = {"id": seq, "side": side, "qty": qty, "price": price, "who": who}
        other = "sell" if side == "buy" else "buy"
        lines = []

        while order["qty"] > 0:
            best = self.best(other)
            crosses = best is not None and (price >= best if side == "buy" else price <= best)
            if not crosses:
                break
            line = self.levels[other][best]
            resting = line[0]
            n = min(order["qty"], resting["qty"])
            order["qty"] -= n
            resting["qty"] -= n
            for o in (order, resting):
                self.filled[o["id"]] = self.filled.get(o["id"], 0) + n
            seller, buyer = (order, resting) if side == "sell" else (resting, order)
            self.trades.append((seller["who"], buyer["who"], n, best))
            lines.append(f"           md#{self.publish():<3} trade {n:>5,} @ {money(best)}  "
                         f"{seller['who']} sells to {buyer['who']}")
            if resting["qty"] == 0:
                line.pop(0)
                if not line:
                    del self.levels[other][best]

        if order["qty"] > 0:
            line = self.levels[side].setdefault(price, [])
            line.append(order)
            self.publish()
            done = qty - order["qty"]
            status = (f"filled {done:,}, rests {order['qty']:,}" if done else "rests") + \
                f" ({ordinal(len(line))} at {money(price)})"
        else:
            status = f"filled {qty:,}"

        if out is not None:
            out.append(f"  in#{seq:<3} {side:<4} {qty:>5,} @ {money(price)}  {who:<7} {status}")
            out.extend(lines)

    def cancel(self, order_id, out=None):
        for side in ("buy", "sell"):
            for price, line in self.levels[side].items():
                for i, o in enumerate(line):
                    if o["id"] == order_id:
                        line.pop(i)
                        if not line:
                            del self.levels[side][price]
                        self.publish()
                        return

    def fingerprint(self):
        text = ";".join(f"{s}>{b}:{n}@{p}" for s, b, n, p in self.trades)
        return f"{fnv1a(text):08x}"


def journal_of(msgs):
    return [(seq, msg) for seq, msg in enumerate(msgs, start=1)]


def one_thread(journal, out=None):
    book = OrderBook()
    for seq, msg in journal:
        book.apply(seq, msg, out)
    return book


def lcg(seed):
    state = seed
    while True:
        state = (state * 1_103_515_245 + 12_345) % 2_147_483_648
        yield state


def sixteen_threads(msgs, run):
    order = list(range(len(msgs)))
    rng = lcg(run)
    for i in range(len(order) - 1, 0, -1):
        j = next(rng) % (i + 1)
        order[i], order[j] = order[j], order[i]
    book = OrderBook()
    for i in order:
        book.apply(i + 1, msgs[i])
    return book


if __name__ == "__main__":
    print("KTWK at the exchange: one thread, inputs in sequence order")
    out = []
    primary = one_thread(journal_of(ORDERS), out)
    print("\n".join(out))
    print(f"  market data: {primary.md_seq} messages, md#1 to md#{primary.md_seq}, no gaps")
    print()

    resend = ORDERS[:9] + [("cancel", LEO), ("buy", 300, 18_40, "leo")] + ORDERS[9:]
    again = one_thread(journal_of(resend))
    print(f"leo's buy 300 @ $18.40 (in#{LEO}, 3rd in line at $18.40)")
    first = next(i for i, t in enumerate(primary.trades) if t[1] == "leo")
    ahead = sum(1 for t in primary.trades[:first] if t[3] == 18_40)
    print(f"  trades printed at $18.40 before his turn: {ahead}")
    print(f"  kept his place:     filled {primary.filled.get(LEO, 0)}")
    print(f"  cancel and resend:  filled {again.filled.get(11, 0)}, now behind firm F")
    print()

    print("the same ten orders on sixteen threads and one lock (the scheduler picks who goes first)")
    results = set()
    for run in range(1, 6):
        book = sixteen_threads(ORDERS, run)
        results.add(book.fingerprint())
        print(f"  run {run}   leo filled {book.filled.get(LEO, 0):>3}   {len(book.trades)} trades   "
              f"fingerprint {book.fingerprint()}")
    print(f"  5 runs, {len(results)} different results, and no journal to replay any of them")
    print()

    print("one thread, and a standby replaying the journal")
    journal = journal_of(ORDERS)
    standby = one_thread(journal)
    takeover = one_thread(journal[:8])
    for seq, msg in journal[8:]:
        takeover.apply(seq, msg)
    for name, book in (("primary", primary), ("standby, full replay", standby),
                       ("standby, took over at in#9", takeover)):
        same = "" if book is primary else "  same" if book.fingerprint() == primary.fingerprint() else "  DIFFERENT"
        print(f"  {name:<27} leo filled {book.filled.get(LEO, 0):>3}   fingerprint {book.fingerprint()}{same}")
