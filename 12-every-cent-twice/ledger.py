DEPOSIT = 15_000_00
FEE_NUM, FEE_DEN = 278, 10_000_000
FIX_DATE = 304
MONTHS = {1: "Jan", 2: "Feb", 3: "Mar"}


class Lcg:

    def __init__(self, seed):
        self.state = seed

    def next(self, n):
        self.state = (self.state * 1664525 + 1013904223) % 2**32
        return (self.state >> 8) % n


def money(cents):
    return ("-" if cents < 0 else "") + f"${abs(cents) / 100:,.2f}"


def signed(cents):
    return ("+" if cents >= 0 else "-") + f"${abs(cents) / 100:,.2f}"


def label(date):
    return f"{MONTHS[date // 100]} {date % 100:02d}"


def make_orders():
    rng = Lcg(1002)
    orders = []
    for i in range(52):
        if i < 24:
            date = 100 + 2 + i * 29 // 24
        elif i < 48:
            date = 200 + 2 + (i - 24) * 26 // 24
        else:
            date = 300 + 2 + (i - 48) // 2
        side = "sell" if rng.next(5) < 3 else "buy"
        qty = 20 + rng.next(181)
        price = 38_00 + rng.next(14_01)
        n = 1 + rng.next(3)
        fills = [qty // n] * (n - 1) + [qty - (qty // n) * (n - 1)]
        orders.append({"date": date, "side": side, "fills": [(q, price) for q in fills]})
    return orders


def fee_old(fills):
    return sum(-(-(q * p * FEE_NUM) // FEE_DEN) for q, p in fills)


def fee_new(fills):
    total = sum(q * p for q, p in fills) * FEE_NUM
    return (total * 2 + FEE_DEN) // (2 * FEE_DEN)


def balance_from_trades(orders, upto, fee_rule):
    cash = DEPOSIT
    for o in orders:
        if o["date"] > upto:
            continue
        value = sum(q * p for q, p in o["fills"])
        cash += value - fee_rule(o["fills"]) if o["side"] == "sell" else -value
    return cash


class Ledger:

    def __init__(self):
        self.entries = []
        self.txns = 0

    def post(self, date, memo, legs):
        if sum(amount for _, amount in legs) != 0:
            raise ValueError(f"unbalanced transaction: {memo}")
        self.txns += 1
        for account, amount in legs:
            self.entries.append((self.txns, date, account, amount, memo))

    def balance(self, account, upto=9999):
        return sum(e[3] for e in self.entries if e[2] == account and e[1] <= upto)

    def total(self):
        return sum(e[3] for e in self.entries)


CASH, CLEARING, FEES, BANK = "customer:TB-2002:cash", "firm:clearing", "firm:fees", "firm:bank"


def run_ledger(orders):
    book = Ledger()
    book.post(102, "deposit", [(CASH, DEPOSIT), (BANK, -DEPOSIT)])
    overcharged = 0
    for o in orders:
        for q, p in o["fills"]:
            value = q * p
            if o["side"] == "buy":
                book.post(o["date"], "buy fill", [(CASH, -value), (CLEARING, value)])
            else:
                book.post(o["date"], "sell fill", [(CASH, value), (CLEARING, -value)])
        if o["side"] == "sell":
            charged = fee_old(o["fills"]) if o["date"] < FIX_DATE else fee_new(o["fills"])
            book.post(o["date"], "regulatory fee", [(CASH, -charged), (FEES, charged)])
            overcharged += charged - fee_new(o["fills"])
    return book, overcharged


if __name__ == "__main__":
    orders = make_orders()
    sells = sum(1 for o in orders if o["side"] == "sell")
    fills = sum(len(o["fills"]) for o in orders)
    print(f"leo's account TB-2002, Jan 02 to Mar 03: {len(orders)} orders, {sells} sells, {fills} fills")
    print()

    print("1. no ledger: the balance is rebuilt from trades with today's code")
    for upto in (131, 228):
        sent = balance_from_trades(orders, upto, fee_old)
        today = balance_from_trades(orders, upto, fee_new)
        print(f"  {label(upto)} statement, as sent:     {money(sent):>11}")
        print(f"  {label(upto)}, shown after the fix:   {money(today):>11}   moved {signed(today - sent)}, no entry explains it")
    print()

    print("2. double-entry ledger: written once, as charged, never edited")
    book, overcharged = run_ledger(orders)
    for upto in (131, 228):
        print(f"  {label(upto)} balance, before and after the fix: {money(book.balance(CASH, upto)):>11}  (unchanged)")
    before = book.balance(CASH)
    book.post(FIX_DATE, "fee refund: rounding, Jan 02 to Mar 03", [(CASH, overcharged), (FEES, -overcharged)])
    print(f"  Mar 04 correction, a new entry:  fee refund: rounding, Jan 02 to Mar 03")
    print(f"      {CASH:<24}{signed(overcharged):>8}")
    print(f"      {FEES:<24}{signed(-overcharged):>8}")
    print(f"  balance now: {money(before)} + {money(overcharged)} = {money(book.balance(CASH))}")
    print(f"  {book.txns} transactions, {len(book.entries)} entries; all entries add to {money(book.total())}")
    print()

    print("3. someone edits one entry in place (UPDATE ledger SET amount = ...)")
    txn, date, account, amount, memo = book.entries[40]
    book.entries[40] = (txn, date, account, amount + 25, memo)
    print(f"  all entries add to {money(book.total())}   <- the nightly check that every entry adds to zero catches it")
