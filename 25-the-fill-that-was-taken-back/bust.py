START_CASH = 5_000_00
BUY = {"id": "X-1001", "time": "09:31", "side": "buy", "qty": 200, "price": 18_40}
SELL = {"id": "X-1002", "time": "09:44", "side": "sell", "qty": 200, "price": 24_10}
COVER = {"id": "X-1003", "time": "11:52", "side": "buy", "qty": 200, "price": 23_90}
BUST_TIME = "11:20"
CLEARING_AFTER_BUST = {"cash": START_CASH + SELL["qty"] * SELL["price"], "shares": -200}


class Lcg:

    def __init__(self, seed):
        self.state = seed

    def next(self, n):
        self.state = (self.state * 1664525 + 1013904223) % 2**32
        return (self.state >> 8) % n


def money(cents):
    return ("-" if cents < 0 else "") + f"${abs(cents) / 100:,.2f}"


class Books:

    def __init__(self):
        self.journal = []
        self.next_seq = 1
        self.post("deposit", "opening", [("leo", "CAD", START_CASH), ("street", "CAD", -START_CASH)])

    def post(self, kind, ref, entries):
        self.journal.append({"seq": self.next_seq, "kind": kind, "ref": ref, "entries": entries})
        self.next_seq += 1

    def fill(self, trade):
        sign = 1 if trade["side"] == "buy" else -1
        value = trade["qty"] * trade["price"]
        self.post("fill", trade["id"], [
            ("leo", "KTWK", sign * trade["qty"]), ("street", "KTWK", -sign * trade["qty"]),
            ("leo", "CAD", -sign * value), ("street", "CAD", sign * value),
        ])

    def total(self, account, asset):
        return sum(amount for tx in self.journal for acct, a, amount in tx["entries"]
                   if acct == account and a == asset)

    def unbalanced(self):
        return sum(1 for asset in ("CAD", "KTWK")
                   if sum(amount for tx in self.journal for _, a, amount in tx["entries"] if a == asset) != 0)

    def gaps(self):
        seqs = [tx["seq"] for tx in self.journal]
        return [n for n in range(1, self.next_seq) if n not in seqs]

    def has(self, ref):
        return any(tx["ref"] == ref and tx["kind"] == "fill" for tx in self.journal)

    def cancelled(self, ref):
        return any(tx["ref"] == ref and tx["kind"] == "fill_cancelled" for tx in self.journal)


def realised(books, knows_about_shorts):
    if not books.has(SELL["id"]):
        return 0
    proceeds = SELL["qty"] * SELL["price"]
    if books.has(BUY["id"]) and not books.cancelled(BUY["id"]):
        return proceeds - BUY["qty"] * BUY["price"]
    return 0 if knows_about_shorts else proceeds


def breaks(books):
    cash = books.total("leo", "CAD") - CLEARING_AFTER_BUST["cash"]
    shares = books.total("leo", "KTWK") - CLEARING_AFTER_BUST["shares"]
    return cash, shares


def show(books, knows_about_shorts, note):
    cash, shares = books.total("leo", "CAD"), books.total("leo", "KTWK")
    cash_break, share_break = breaks(books)
    print(f"  our books: cash {money(cash)}, KTWK {shares:+d}; realised gain {money(realised(books, knows_about_shorts))}")
    print(f"  against the clearing firm: cash off by {money(cash_break)}, shares off by {share_break:+d}")
    print(f"  journal: {len(books.journal)} transactions, missing numbers {books.gaps() or 'none'}, "
          f"assets that don't add to zero: {books.unbalanced()}")
    print(f"  {note}\n")


def morning():
    books = Books()
    books.fill(BUY)
    books.fill(SELL)
    return books


def ignore_the_bust():
    print("1. a fill is final: the cancel message has no handler and is dropped")
    show(morning(), False, "found the next morning, by the reconciliation")


def delete_the_fill():
    print("2. undo it: delete the buy from the journal")
    books = morning()
    books.journal = [tx for tx in books.journal if tx["ref"] != BUY["id"]]
    show(books, False, f"confirmation for {BUY['id']} was sent at {BUY['time']} and now refers to nothing")


def bust_as_an_event():
    print("3. a cancel is a new event: reverse the buy with new entries, keep everything")
    books = morning()
    value = BUY["qty"] * BUY["price"]
    books.post("fill_cancelled", BUY["id"], [
        ("leo", "KTWK", -BUY["qty"]), ("street", "KTWK", BUY["qty"]),
        ("leo", "CAD", value), ("street", "CAD", -value),
    ])
    short = -books.total("leo", "KTWK")
    show(books, True, f"leo is short {short} KTWK: account restricted to buying them back, cancel notice sent")
    books.fill(COVER)
    gain = SELL["qty"] * SELL["price"] - COVER["qty"] * COVER["price"]
    print(f"  {COVER['time']} leo buys back {COVER['qty']} at {money(COVER['price'])}: KTWK {books.total('leo', 'KTWK'):+d}, "
          f"cash {money(books.total('leo', 'CAD'))}, realised gain {money(gain)}")
    print(f"  the gain he saw at {SELL['time']}: {money(SELL['qty'] * (SELL['price'] - BUY['price']))}\n")


def across_the_firm():
    rng = Lcg(2101)
    accounts = 340
    sold_some = shares_short = cash_already_out = 0
    for _ in range(accounts):
        bought = 10 * (1 + rng.next(40))
        sold = bought * rng.next(5) // 4 if rng.next(10) < 4 else 0
        sold = min(sold, bought)
        if sold:
            sold_some += 1
            shares_short += sold
            cash_already_out += rng.next(4) == 0
    print(f"Across the firm: {accounts} accounts bought KTWK between 09:30 and 09:36")
    print(f"  had already sold some or all by {BUST_TIME}: {sold_some}")
    print(f"  shares those accounts are now short: {shares_short:,}")
    print(f"  of those, accounts that had also spent the proceeds: {cash_already_out}")


if __name__ == "__main__":
    print(f"leo, TB-2002. {BUY['time']} buys {BUY['qty']} KTWK at {money(BUY['price'])}. "
          f"{SELL['time']} sells {SELL['qty']} at {money(SELL['price'])}.")
    print(f"{BUST_TIME}: the exchange cancels every KTWK trade made between 09:30 and 09:36. The sale stands.\n")
    ignore_the_bust()
    delete_the_fill()
    bust_as_an_event()
    across_the_firm()
