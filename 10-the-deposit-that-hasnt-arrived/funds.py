INSTANT_LIMIT = 1_000_00


def money(cents):
    return ("-" if cents < 0 else "") + f"${abs(cents) // 100:,}.{abs(cents) % 100:02d}"


MAYA_WEEK = [
    ("Mon 19:40", "deposit", 1_000_00),
    ("Tue 09:31", "buy", (24, 41_00)),
    ("Wed 16:00", "settle", "Tue"),
    ("Fri 10:00", "return", None),
]

STOLEN_WEEK = [
    ("Mon 20:05", "deposit", 3_000_00),
    ("Tue 09:35", "buy", (70, 41_00)),
    ("Tue 09:36", "buy", (24, 41_00)),
    ("Wed 09:40", "sell", 41_10),
    ("Wed 16:00", "settle", "Tue"),
    ("Thu 09:00", "withdraw", None),
    ("Thu 16:00", "settle", "Wed"),
    ("Fri 10:00", "return", None),
]


def label(kind, arg):
    if kind == "deposit":
        return f"deposit {money(arg)}"
    if kind == "buy":
        return f"buy {arg[0]} LDLM at {money(arg[1])}"
    if kind == "sell":
        return f"sell all at {money(arg)}"
    if kind == "settle":
        return f"{arg}'s trades settle"
    return {"withdraw": "withdraw it all", "return": "deposit returned"}[kind]


class OneNumber:
    def __init__(self):
        self.cash = self.shares = self.deposit = 0

    def step(self, day, kind, arg):
        if kind == "deposit":
            self.cash += arg
            self.deposit = arg
            return "credited"
        if kind == "buy":
            shares, price = arg
            if self.cash < shares * price:
                return "rejected"
            self.cash -= shares * price
            self.shares += shares
            return "accepted"
        if kind == "sell":
            proceeds = self.shares * arg
            self.cash += proceeds
            self.shares = 0
            return f"sold for {money(proceeds)}"
        if kind == "withdraw":
            amount = self.cash
            self.cash -= amount
            return f"paid {money(amount)}"
        if kind == "return":
            self.cash -= self.deposit
            return "returned"
        return "settled"

    def balances(self):
        return f"cash {money(self.cash)}, can withdraw {money(max(0, self.cash))}"

    def firm_loss(self):
        return max(0, -self.cash) if self.shares == 0 else 0


class Ledger:
    def __init__(self):
        self.entries = []
        self.shares = 0

    def total(self, status, kinds=None):
        return sum(e[1] for e in self.entries if e[2] == status and (kinds is None or e[0] in kinds))

    def to_trade(self):
        settled = self.total("settled")
        owed_out = self.total("pending", ("buy", "withdraw"))
        coming_in = self.total("pending", ("sell",))
        on_the_way = min(self.total("pending", ("deposit",)), INSTANT_LIMIT)
        return settled + owed_out + coming_in + on_the_way

    def to_withdraw(self):
        return max(0, self.total("settled") + self.total("pending", ("buy", "withdraw")))

    def owed(self):
        return max(0, -(self.total("settled") + self.total("pending")))

    def step(self, day, kind, arg):
        if kind == "deposit":
            self.entries.append(["deposit", arg, "pending", day])
            return "pending"
        if kind == "buy":
            shares, price = arg
            if self.to_trade() < shares * price:
                return "rejected"
            self.entries.append(["buy", -shares * price, "pending", day])
            self.shares += shares
            return "accepted"
        if kind == "sell":
            proceeds = self.shares * arg
            self.entries.append(["sell", proceeds, "pending", day])
            self.shares = 0
            return f"sold for {money(proceeds)}"
        if kind == "withdraw":
            amount = self.to_trade()
            if self.to_withdraw() < amount:
                return f"rejected, {money(self.to_withdraw())} has settled"
            self.entries.append(["withdraw", -amount, "pending", day])
            return f"paid {money(amount)}"
        if kind == "return":
            for e in self.entries:
                if e[0] == "deposit" and e[2] == "pending":
                    e[2] = "returned"
            return "returned"
        for e in self.entries:
            if e[0] in ("buy", "sell") and e[3] == arg and e[2] == "pending":
                e[2] = "settled"
        return "settled"

    def balances(self):
        return (f"to trade {money(max(0, self.to_trade()))}, to withdraw {money(self.to_withdraw())}"
                + (f", owed {money(self.owed())}" if self.owed() else ""))

    def firm_loss(self):
        return self.owed() if self.shares == 0 else 0


def run(title, account, week):
    print(title)
    for when, kind, arg in week:
        result = account.step(when[:3], kind, arg)
        print(f"  {when}  {label(kind, arg):<24} {result:<28} {account.balances()}")


def second_counter():
    print("design 2: a second counter, kept in step by hand")
    cash = withdrawable = settled = 0
    steps = [
        ("deposit $500.00 (pending)",  500_00,   0,            0,      ""),
        ("the deposit clears",         0,        500_00,       500_00, ""),
        ("dividend $3.10",             3_10,     0,            3_10,   "the dividend job only knows about cash"),
        ("deposit $200.00 (pending)",  200_00,   0,            0,      ""),
        ("that deposit is returned",   -200_00,  -200_00,      0,      "subtracted from a number that never had it"),
    ]
    for text, d_cash, d_withdrawable, d_settled, note in steps:
        cash += d_cash
        withdrawable += d_withdrawable
        settled += d_settled
        line = f"  {text:<27} cash {money(cash)}, withdrawable {money(withdrawable)}"
        print(f"{line:<70}{note}".rstrip())
    print(f"  the entries say: {money(settled)} settled, all of it can be withdrawn")


if __name__ == "__main__":
    run("design 1: one cash number (as built), maya", OneNumber(), MAYA_WEEK)
    print()
    stolen = OneNumber()
    run("design 1: one cash number, an account opened with stolen bank details", stolen, STOLEN_WEEK)
    print(f"  nothing left to sell; the firm is out {money(stolen.firm_loss())}")
    print()
    second_counter()
    print()
    run("design 3: one ledger, balances projected from it, maya", Ledger(), MAYA_WEEK)
    print("  her 24 LDLM stay in the account; she can sell them to cover, or deposit $984.00")
    print()
    stolen = Ledger()
    run("design 3: one ledger, the stolen-details account", stolen, STOLEN_WEEK)
    print(f"  the firm is out {money(stolen.firm_loss())}")
