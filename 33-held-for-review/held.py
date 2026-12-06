LIST_VERSION = "2027-09-14.1"
WATCH_LIST = ["viktor testov"]
MAX_DISTANCE = 2
REPORT_WITHIN_BUSINESS_DAYS = 10

PAYMENTS = [
    {"id": "P-901", "account": "TB-1001", "to": "maya (own account)", "cents": 600_00, "listed": False},
    {"id": "P-902", "account": "TB-6120", "to": "Viktor Testov", "cents": 18_000_00, "listed": True},
    {"id": "P-903", "account": "TB-4410", "to": "Victor Teston", "cents": 2_500_00, "listed": False},
    {"id": "P-904", "account": "TB-2002", "to": "Viktor Tostov", "cents": 950_00, "listed": False},
    {"id": "P-905", "account": "TB-4477", "to": "Dana Cho", "cents": 1_200_00, "listed": False},
]


def money(cents):
    return f"${cents / 100:,.2f}"


def distance(a, b):
    previous = list(range(len(b) + 1))
    for i, ca in enumerate(a, 1):
        current = [i]
        for j, cb in enumerate(b, 1):
            current.append(min(previous[j] + 1, current[j - 1] + 1, previous[j - 1] + (ca != cb)))
        previous = current
    return previous[-1]


def hit(name):
    return any(distance(name.lower(), listed) <= MAX_DISTANCE for listed in WATCH_LIST)


def summary(outcomes):
    counts = {}
    for outcome in outcomes.values():
        counts[outcome] = counts.get(outcome, 0) + 1
    return ", ".join(f"{state} {counts[state]}" for state in sorted(counts))


def screen_and_reject():
    print("1. a match is rejected and the money goes back to the customer")
    outcomes = {}
    for p in PAYMENTS:
        outcomes[p["id"]] = "returned" if hit(p["to"]) else "sent"
    wrongly_refused = sum(1 for p in PAYMENTS if outcomes[p["id"]] == "returned" and not p["listed"])
    handed_back = sum(p["cents"] for p in PAYMENTS if outcomes[p["id"]] == "returned" and p["listed"])
    print(f"  {summary(outcomes)}")
    print(f"  honest payments refused: {wrongly_refused}; money that should have been frozen, handed back: {money(handed_back)}\n")


def one_person_decides():
    print("2. a match is held, and whoever picks it up can release it")
    outcomes = {p["id"]: "sent" for p in PAYMENTS}
    released = sum(1 for p in PAYMENTS if hit(p["to"]))
    sent_to_listed = sum(p["cents"] for p in PAYMENTS if p["listed"])
    print(f"  {summary(outcomes)}")
    print(f"  held and released by one person: {released}; sent to a listed name: {money(sent_to_listed)}\n")


class Case:

    def __init__(self, payment):
        self.payment = payment
        self.state = "held"
        self.list_version = LIST_VERSION
        self.proposed_by = None
        self.proposal = None
        self.history = []

    def propose(self, who, proposal):
        self.proposed_by, self.proposal = who, proposal
        self.history.append((who, f"proposes {proposal}"))

    def decide(self, who, agree):
        if who == self.proposed_by:
            self.history.append((who, "tries to approve their own proposal: refused"))
            return False
        if agree:
            self.state = "sent" if self.proposal == "release" else "frozen"
            self.history.append((who, f"approves {self.proposal}"))
        else:
            self.state = "frozen" if self.proposal == "release" else "held"
            self.history.append((who, f"rejects {self.proposal}: {'blocks the payment' if self.state == 'frozen' else 'back to the queue'}"))
        return True


def held_for_review():
    print("3. a match is held with the money set aside, and two people decide")
    outcomes, cases = {}, []
    for p in PAYMENTS:
        if hit(p["to"]):
            cases.append(Case(p))
        else:
            outcomes[p["id"]] = "sent"
    set_aside = sum(c.payment["cents"] for c in cases)
    print(f"  held: {len(cases)} payments, {money(set_aside)} set aside: not sent, not returned, not spendable")
    refused = 0
    for case in cases:
        case.propose("sam", "release")
        refused += not case.decide("sam", True)
        case.decide("ines", not case.payment["listed"])
        outcomes[case.payment["id"]] = case.state
    for case in cases:
        steps = "; ".join(f"{who} {what}" for who, what in case.history)
        print(f"  {case.payment['id']}  {case.payment['to']:<14} {money(case.payment['cents']):>10}  list {case.list_version}  {steps}")
    frozen = sum(c.payment["cents"] for c in cases if c.state == "frozen")
    sent_to_listed = sum(c.payment["cents"] for c in cases if c.state == "sent" and c.payment["listed"])
    print(f"  {summary(outcomes)}")
    print(f"  own proposals refused: {refused}; sent to a listed name: {money(sent_to_listed)}; "
          f"frozen: {money(frozen)}, report due within {REPORT_WITHIN_BUSINESS_DAYS} business days")


if __name__ == "__main__":
    flagged = [p for p in PAYMENTS if hit(p["to"])]
    print(f"{len(PAYMENTS)} payments out. The screening list (version {LIST_VERSION}) has one name: {WATCH_LIST[0]}.")
    print(f"Names within {MAX_DISTANCE} letters of it are flagged: " + ", ".join(p["to"] for p in flagged) + ". Only the first is the listed person.\n")
    screen_and_reject()
    one_person_decides()
    held_for_review()
