from dataclasses import dataclass, field

HOLD_DAYS = 5
RETURN_WINDOW_DAYS = {"pull": 90, "wire": 0, "instant": 0}
NEW_ACCOUNT_TRUST = 250_00
HONEST = ("TB-1001", "TB-2002", "TB-3108")

CLEARED_HISTORY = {"TB-1001": 2_000_00, "TB-2002": 0, "TB-3107": 0, "TB-3108": 0}

EVENTS = [
    (0, "deposit", "TB-1001", 1_000_00, "pull"),
    (0, "deposit", "TB-2002", 5_000_00, "wire"),
    (0, "deposit", "TB-3107", 2_400_00, "pull"),
    (0, "deposit", "TB-3108", 800_00, "pull"),
    (1, "withdraw", "TB-2002", 5_000_00, None),
    (7, "withdraw", "TB-1001", 600_00, None),
    (9, "withdraw", "TB-3107", 2_400_00, None),
    (10, "withdraw", "TB-3108", 300_00, None),
    (41, "return", "TB-3107", 2_400_00, "pull"),
    (92, "withdraw", "TB-3108", 500_00, None),
]


def money(cents):
    sign = "-" if cents < 0 else ""
    return f"{sign}${abs(cents) / 100:,.2f}"


@dataclass
class Entry:
    day: int
    account: str
    kind: str
    cents: int
    rail: str = None
    returned: bool = False


@dataclass
class Ledger:
    entries: list = field(default_factory=list)

    def of(self, account):
        return [e for e in self.entries if e.account == account]

    def balance(self, account):
        return sum(e.cents for e in self.of(account))

    def deposits(self, account):
        return [e for e in self.of(account) if e.kind == "deposit"]

    def paid_out(self, account):
        return -sum(e.cents for e in self.of(account) if e.kind == "withdraw")


class HoldThenFinal:
    name = "1. hold five days, then the deposit is final"

    def can_withdraw(self, ledger, account, day):
        held = sum(e.cents for e in ledger.deposits(account) if day < e.day + HOLD_DAYS)
        return max(0, ledger.balance(account) - held)

    def on_return(self, ledger, account, cents, day):
        return "no pending deposit to return: sent to a manual queue, written off"


class HoldTheWholeWindow:
    name = "2. hold every deposit for 90 days"

    def can_withdraw(self, ledger, account, day):
        held = sum(e.cents for e in ledger.deposits(account) if day < e.day + RETURN_WINDOW_DAYS["pull"])
        return max(0, ledger.balance(account) - held)

    def on_return(self, ledger, account, cents, day):
        ledger.entries.append(Entry(day, account, "deposit_returned", -cents))
        return "reversed with a new entry"


class FinalityByRail:
    name = "3. finality by rail, a limit on money that can still come back"

    def still_returnable(self, ledger, account, day):
        return sum(e.cents for e in ledger.deposits(account)
                   if not e.returned and day < e.day + RETURN_WINDOW_DAYS[e.rail])

    def trust(self, account):
        return max(CLEARED_HISTORY[account], NEW_ACCOUNT_TRUST)

    def can_withdraw(self, ledger, account, day):
        balance = ledger.balance(account)
        returnable = self.still_returnable(ledger, account, day)
        final_money = max(0, balance - returnable)
        at_risk_already = max(0, returnable - balance)
        trust_left = max(0, self.trust(account) - at_risk_already)
        return final_money + min(balance - final_money, trust_left)

    def on_return(self, ledger, account, cents, day):
        deposit = next(e for e in ledger.deposits(account) if e.cents == cents and not e.returned)
        deposit.returned = True
        ledger.entries.append(Entry(day, account, "deposit_returned", -cents))
        return "reversed with a new entry, account restricted"


def play(design, until, say):
    ledger, refused_honest = Ledger(), 0
    for day, kind, account, cents, rail in EVENTS:
        if day > until:
            break
        if kind == "deposit":
            ledger.entries.append(Entry(day, account, "deposit", cents, rail))
        elif kind == "return":
            say(f"  day {day:>2}  {account}  bank takes back {money(cents)}: {design.on_return(ledger, account, cents, day)}")
        else:
            allowed = design.can_withdraw(ledger, account, day)
            paid = cents if cents <= allowed else allowed
            if paid:
                ledger.entries.append(Entry(day, account, "withdraw", -paid))
            if paid == cents:
                say(f"  day {day:>2}  {account}  asks for {money(cents):>10}  paid")
            else:
                refused_honest += account in HONEST
                offer = f"takes the {money(allowed)} on offer" if allowed else "nothing available"
                say(f"  day {day:>2}  {account}  asks for {money(cents):>10}  refused, {offer}")
    return ledger, refused_honest


def run(design):
    print(design.name)
    ledger, refused_honest = play(design, 999, print)
    lost = min(ledger.paid_out("TB-3107"), 2_400_00)
    print(f"  the firm is out {money(lost)}; honest withdrawals refused: {refused_honest}\n")


def exposure_report(design, day):
    ledger, _ = play(design, day, lambda line: None)
    print(f"Money that can still come back, day {day} (design 3)")
    total_returnable = total_at_risk = 0
    for account in sorted(CLEARED_HISTORY):
        returnable = design.still_returnable(ledger, account, day)
        at_risk = max(0, returnable - ledger.balance(account))
        total_returnable += returnable
        total_at_risk += at_risk
        print(f"  {account}  can come back {money(returnable):>10}   already paid out against it {money(at_risk):>8}")
    print(f"  total    can come back {money(total_returnable):>10}   the most the firm can lose   {money(total_at_risk):>8}")


if __name__ == "__main__":
    print("Four accounts, one quarter. TB-3107 will dispute its own deposit on day 41.\n")
    for design in (HoldThenFinal(), HoldTheWholeWindow(), FinalityByRail()):
        run(design)
    exposure_report(FinalityByRail(), 10)
