YEAR = 2025

LEDGER = [
    ("TB-1002", YEAR, "contribution", 500_00),
    ("TB-1002", YEAR, "withdrawal", 400_00),
    ("RRSP-EX", YEAR, "contribution", 9_500_00),
    ("IRA-EX", YEAR - 1, "contribution", 4_000_00),
]

ACCOUNTS = {
    "TB-1001": {"type": "cash"},
    "TB-1002": {"type": "tfsa", "room": {YEAR: 1_000_00}},
    "TB-2002": {"type": "margin"},
    "RRSP-EX": {"type": "rrsp", "room": {YEAR: 10_000_00}},
    "IRA-EX": {"type": "ira", "limit": {YEAR - 1: 7_000_00, YEAR: 7_000_00}},
}


def money(cents):
    sign = "-" if cents < 0 else ""
    cents = abs(cents)
    return f"{sign}${cents // 100:,}.{cents % 100:02d}"


def total(account, year, kind, ledger):
    return sum(a for acct, y, k, a in ledger if acct == account and y == year and k == kind)


def deposit_screen(account, amount, ledger):
    acct = ACCOUNTS[account]
    if acct["type"] == "tfsa":
        left = acct["room"][YEAR] - total(account, YEAR, "contribution", ledger)
        if amount > left:
            return f"rejected: over room by {money(amount - left)}"
    return "accepted"


def move_money(account, amount, ledger):
    acct = ACCOUNTS[account]
    if acct["type"] == "tfsa":
        net = total(account, YEAR, "contribution", ledger) - total(account, YEAR, "withdrawal", ledger)
        left = acct["room"][YEAR] - net
        if amount > left:
            return f"rejected: over room by {money(amount - left)}"
        return f"accepted (its check: {money(acct['room'][YEAR])} - net {money(net)} = {money(left)} room)"
    return "accepted"


def support_tool(account, amount, ledger):
    return "accepted (no check)"


def transfer_in(account, amount, ledger):
    return deposit_screen(account, amount, ledger)


class NoLimit:
    def check(self, account, amount, kind, ledger, tax_year=YEAR):
        return True, "accepted (no yearly limit)"


class Tfsa:
    def check(self, account, amount, kind, ledger, tax_year=YEAR):
        if kind == "tfsa_transfer":
            return True, "accepted (direct transfer, uses no room)"
        left = ACCOUNTS[account]["room"][YEAR] - total(account, YEAR, "contribution", ledger)
        if amount > left:
            return False, f"rejected: over room by {money(amount - left)} (room left {money(left)})"
        return True, f"accepted (room left {money(left - amount)})"


class Rrsp:
    CUSHION = 2_000_00
    def check(self, account, amount, kind, ledger, tax_year=YEAR):
        left = ACCOUNTS[account]["room"][YEAR] - total(account, YEAR, "contribution", ledger)
        if amount <= left:
            return True, f"accepted (room left {money(left - amount)})"
        if amount - left <= self.CUSHION:
            return True, f"accepted with a warning: {money(amount - left)} over room, inside the cushion"
        return False, f"rejected: over room by {money(amount - left)}"


class Ira:
    def check(self, account, amount, kind, ledger, tax_year=YEAR):
        left = ACCOUNTS[account]["limit"][tax_year] - total(account, tax_year, "contribution", ledger)
        label = "last year" if tax_year == YEAR - 1 else "this year"
        if amount > left:
            return False, f"rejected: over {label}'s limit by {money(amount - left)}"
        return True, f"accepted for {label} (limit left {money(left - amount)})"


POLICIES = {"cash": NoLimit(), "margin": NoLimit(), "tfsa": Tfsa(), "rrsp": Rrsp(), "ira": Ira()}


def money_in(account, amount, kind, ledger, tax_year=YEAR):
    policy = POLICIES[ACCOUNTS[account]["type"]]
    ok, message = policy.check(account, amount, kind, ledger, tax_year)
    if ok:
        ledger.append((account, tax_year, kind, amount))
    return message


def room_report(ledger):
    over = []
    for account, acct in ACCOUNTS.items():
        if acct["type"] == "tfsa":
            left = acct["room"][YEAR] - total(account, YEAR, "contribution", ledger)
            if left < 0:
                over.append(f"{account} by {money(-left)}")
    return over


if __name__ == "__main__":
    contributed = total("TB-1002", YEAR, "contribution", LEDGER)
    print("maya's tax-free savings account TB-1002: room at Tally & Bell this year $1,000.00")
    print(f"  contributions {money(contributed)}, withdrawal {money(total('TB-1002', YEAR, 'withdrawal', LEDGER))}")
    print(f"  room left: {money(1_000_00 - contributed)} (a withdrawal adds room back next January, not now)")
    print()

    amount = 900_00
    paths = [("deposit screen", deposit_screen, "contribution"), ("move money", move_money, "contribution"),
             ("support tool", support_tool, "contribution"), ("transfer from a TFSA", transfer_in, "tfsa_transfer")]
    print(f"{money(amount)} into TB-1002, scattered checks (each path tried alone, same account)")
    for name, path, _ in paths:
        note = "   <- wrong: a direct transfer uses no room" if path is transfer_in else ""
        print(f"  {name:<22} {path('TB-1002', amount, list(LEDGER))}{note}")
    print()

    print(f"{money(amount)} into TB-1002, one policy per account type (every path calls money_in)")
    for name, _, kind in paths:
        print(f"  {name:<22} {money_in('TB-1002', amount, kind, list(LEDGER))}")
    print()

    print(f"the same {money(amount)}, other account types, same call")
    for label, account, year in [("cash      TB-1001", "TB-1001", YEAR), ("margin    TB-2002", "TB-2002", YEAR),
                                 ("RRSP      example", "RRSP-EX", YEAR), ("IRA (US)  example", "IRA-EX", YEAR - 1)]:
        print(f"  {label:<22} {money_in(account, amount, 'contribution', list(LEDGER), year)}")
    print()

    scattered = list(LEDGER) + [("TB-1002", YEAR, "contribution", amount)]
    fixed = list(LEDGER)
    money_in("TB-1002", amount, "contribution", fixed)
    print("nightly room report (rebuilt from the ledger)")
    print(f"  scattered checks: {len(room_report(scattered))} account over room: {', '.join(room_report(scattered))}"
          f" (taxed 1% a month while it stays)")
    print(f"  one policy:       {len(room_report(fixed))} accounts over room")
