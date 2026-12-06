EVENT = "DIV-LDLM-0001"
PER_SHARE = 30
RECORD_DAY = 3
PAY_DAY = 13
SETTLES_AFTER = 1
WITHHOLDING_PERCENT = {"resident": 0, "non-resident": 25}
DAY_NAMES = {1: "Wed", 2: "Thu", 3: "Fri", 4: "Mon", 8: "Fri", 13: "Fri"}

ACCOUNTS = {
    "TB-1001": {"who": "maya", "opening": 280, "tax": "resident"},
    "TB-2002": {"who": "leo", "opening": 2000, "tax": "resident"},
    "TB-4410": {"who": "bought on the record date", "opening": 0, "tax": "resident"},
    "TB-4477": {"who": "sold a week later", "opening": 60, "tax": "resident"},
    "TB-5120": {"who": "lives abroad", "opening": 300, "tax": "non-resident"},
}

TRADES = [
    (2, "TB-1001", 40),
    (3, "TB-4410", 100),
    (3, "TB-2002", -150),
    (8, "TB-4477", -60),
]


def money(cents):
    return ("-" if cents < 0 else "") + f"${abs(cents) / 100:,.2f}"


def traded_position(account, day):
    return ACCOUNTS[account]["opening"] + sum(q for d, a, q in TRADES if a == account and d <= day)


def settled_position(account, day):
    return ACCOUNTS[account]["opening"] + sum(q for d, a, q in TRADES if a == account and d + SETTLES_AFTER <= day)


def owed(account):
    return settled_position(account, RECORD_DAY) * PER_SHARE


def received_from_issuer():
    return sum(owed(account) for account in ACCOUNTS)


def report(title, shares_for):
    print(title)
    paid_total = wrong = 0
    for account in ACCOUNTS:
        shares = shares_for(account)
        paid = shares * PER_SHARE
        paid_total += paid
        verdict = "" if paid == owed(account) else f"   should be {money(owed(account))}"
        wrong += paid != owed(account)
        print(f"  {account}  {shares:>4} shares  {money(paid):>8}{verdict}")
    received = received_from_issuer()
    print(f"  paid {money(paid_total)}, received from the issuer {money(received)}, "
          f"difference {money(paid_total - received)}; accounts paid wrongly: {wrong}")
    due = sum(owed(a) * WITHHOLDING_PERCENT[d["tax"]] // 100 for a, d in ACCOUNTS.items())
    print(f"  tax withheld $0.00, tax due {money(due)}\n")


def take_snapshot():
    return [{"event": EVENT, "account": account, "shares": settled_position(account, RECORD_DAY),
             "tax": details["tax"]}
            for account, details in ACCOUNTS.items() if settled_position(account, RECORD_DAY) > 0]


def pay(snapshot, already_paid, ledger):
    paid_now = 0
    for row in snapshot:
        key = (row["event"], row["account"])
        if key in already_paid:
            continue
        gross = row["shares"] * PER_SHARE
        withheld = gross * WITHHOLDING_PERCENT[row["tax"]] // 100
        ledger.append((row["account"], gross, withheld, gross - withheld))
        already_paid.add(key)
        paid_now += 1
    return paid_now


def entitlement_by_snapshot():
    print("3. who had settled shares at the close of the record date, saved that night, paid from the saved rows")
    snapshot = take_snapshot()
    ledger, already_paid = [], set()
    first_run = pay(snapshot, already_paid, ledger)
    for account, gross, withheld, net in ledger:
        tax_note = f"   tax withheld {money(withheld)}, paid {money(net)}" if withheld else ""
        print(f"  {account}  {gross // PER_SHARE:>4} shares  {money(gross):>8}{tax_note}")
    gross_total = sum(gross for _, gross, _, _ in ledger)
    withheld_total = sum(withheld for _, _, withheld, _ in ledger)
    net_total = sum(net for _, _, _, net in ledger)
    print(f"  owed {money(gross_total)}, received from the issuer {money(received_from_issuer())}, "
          f"difference {money(gross_total - received_from_issuer())}")
    print(f"  to customers {money(net_total)} + to the tax authority {money(withheld_total)} = {money(net_total + withheld_total)}")
    second_run = pay(snapshot, already_paid, ledger)
    print(f"  the job runs again by mistake: {first_run} payments the first time, {second_run} the second")


if __name__ == "__main__":
    print(f"LDLM pays {money(PER_SHARE)} a share. Record date: {DAY_NAMES[RECORD_DAY]} (day {RECORD_DAY}). "
          f"Paid: day {PAY_DAY}. Trades settle one business day later.")
    for day, account, qty in TRADES:
        verb = "buys" if qty > 0 else "sells"
        print(f"  day {day:>2} ({DAY_NAMES[day]})  {account}  {verb} {abs(qty)}")
    print()
    report("1. pay whoever holds the shares on the day the dividend is paid",
           lambda account: traded_position(account, PAY_DAY))
    report("2. pay whoever had bought by the record date, settled or not",
           lambda account: traded_position(account, RECORD_DAY))
    entitlement_by_snapshot()
