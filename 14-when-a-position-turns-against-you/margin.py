ACCOUNTS = 3_000
MINIMUM, FLOOR, TARGET = 30, 20, 35
SWEEPS = (30, 60, 90)
PACE = 25
LAST_MINUTE = 90


class Lcg:

    def __init__(self, seed):
        self.state = seed

    def next(self, n):
        self.state = (self.state * 1664525 + 1013904223) % 2**32
        return (self.state >> 8) % n


def money(cents):
    return f"${cents / 100:,.2f}"


def clock(minute):
    return f"{10 + minute // 60}:{minute % 60:02d}"


def ldlm_price(minute):
    if minute <= 5:
        return 50_00
    return 50_00 - 15 * (min(minute, 65) - 5)


def make_accounts():
    rng = Lcg(1212)
    accounts = []
    for i in range(ACCOUNTS):
        if i == 0:
            qty, loan = 1_000, 32_000_00
        elif rng.next(10) < 4:
            qty = 100 + rng.next(901)
            start_pct = 31 + rng.next(30)
            loan = qty * 50_00 * (100 - start_pct) // 100
        else:
            qty, loan = 0, 0
        accounts.append({"id": i, "qty": qty, "loan": loan})
    return accounts


def equity(a, price):
    return a["qty"] * price - a["loan"]


def below(a, price, pct):
    value = a["qty"] * price
    return value > 0 and equity(a, price) * 100 < pct * value


def needed(a, price):
    return max(0, -(-(MINIMUM * a["qty"] * price) // 100) - equity(a, price))


def first_crossings(accounts):
    crossed = {}
    for m in range(LAST_MINUTE + 1):
        for a in accounts:
            if a["id"] not in crossed and below(a, ldlm_price(m), MINIMUM):
                crossed[a["id"]] = m
    return crossed


def sweep_every_30(accounts):
    crossed = first_crossings(accounts)
    called, sold, sold_shares, busiest, reads = {}, set(), 0, 0, 0
    for s in SWEEPS:
        price, this_minute = ldlm_price(s), 0
        for a in accounts:
            reads += 1
            if a["id"] not in called and below(a, price, MINIMUM):
                called[a["id"]] = s
            if a["id"] not in sold and below(a, price, FLOOR):
                sold.add(a["id"])
                sold_shares += a["qty"]
                this_minute += 1
        busiest = max(busiest, this_minute)
    delays = [called[i] - crossed[i] for i in called]
    return {"below": len(crossed), "delays": delays, "sold_accounts": len(sold),
            "sold_shares": sold_shares, "busiest": busiest, "work": reads, "called": called}


def incremental(accounts):
    crossed = first_crossings(accounts)
    accounts = [dict(a) for a in accounts]
    holders = [a for a in accounts if a["qty"] > 0]
    called, sold_ids, sold_shares, busiest, updates = {}, set(), 0, 0, 0
    waiting = []
    previous = ldlm_price(0)
    for m in range(LAST_MINUTE + 1):
        price = ldlm_price(m)
        if price != previous:
            for a in holders:
                updates += 1
                if a["id"] not in called and below(a, price, MINIMUM):
                    called[a["id"]] = m
                if below(a, price, FLOOR) and a["id"] not in waiting:
                    waiting.append(a["id"])
            previous = price
        waiting.sort(key=lambda i: (equity(accounts[i], price) * 10_000 // (accounts[i]["qty"] * price), i))
        this_minute = 0
        while waiting and this_minute < PACE:
            a = accounts[waiting.pop(0)]
            value, eq = a["qty"] * price, equity(a, price)
            shares = -(-(TARGET * value - 100 * eq) // (TARGET * price))
            shares = min(shares, a["qty"])
            a["qty"] -= shares
            a["loan"] -= shares * price
            sold_ids.add(a["id"])
            sold_shares += shares
            this_minute += 1
        busiest = max(busiest, this_minute)
    delays = [called[i] - crossed[i] for i in called]
    return {"below": len(crossed), "delays": delays, "sold_accounts": len(sold_ids),
            "sold_shares": sold_shares, "busiest": busiest, "work": updates, "holders": len(holders),
            "called": called}


def average(values):
    tenths = (sum(values) * 10 + len(values) // 2) // len(values)
    return f"{tenths // 10}.{tenths % 10}"


if __name__ == "__main__":
    accounts = make_accounts()
    a = sweep_every_30(accounts)
    b = incremental(accounts)
    print(f"LDLM falls from {money(ldlm_price(0))} to {money(ldlm_price(LAST_MINUTE))} between 10:05 and 11:05")
    print(f"{ACCOUNTS:,} margin accounts, {b['holders']:,} hold LDLM; minimum {MINIMUM}% equity, forced sale below {FLOOR}%")
    print()
    print("1. sweep every 30 minutes (10:30, 11:00, 11:30), reading every account")
    print(f"  accounts below the minimum:       {a['below']:,}")
    print(f"  minutes below before the call:    average {average(a['delays'])}, worst {max(a['delays'])}")
    print(f"  forced sales:                     {a['sold_accounts']:,} accounts, {a['sold_shares']:,} shares (everything)")
    print(f"  most forced sales in one minute:  {a['busiest']:,}")
    print(f"  work:                             {len(SWEEPS)} sweeps x {ACCOUNTS:,} = {a['work']:,} account reads")
    print(f"  to call within a minute instead:  {LAST_MINUTE + 1} sweeps x {ACCOUNTS:,} = {(LAST_MINUTE + 1) * ACCOUNTS:,} account reads")
    print()
    print("2. recompute on every price change, only for accounts that hold LDLM")
    print(f"  accounts below the minimum:       {b['below']:,}")
    print(f"  minutes below before the call:    average {average(b['delays'])}, worst {max(b['delays'])}")
    print(f"  forced sales:                     {b['sold_accounts']:,} accounts, {b['sold_shares']:,} shares (only enough for {TARGET}%)")
    print(f"  most forced sales in one minute:  {b['busiest']:,} (pace limit {PACE})")
    print(f"  work:                             {b['work']:,} in-memory updates, spread over the hour")
    print()
    leo = accounts[0]
    crossed = b["called"][0]
    print("leo, TB-2002: 1,000 LDLM, $32,000.00 borrowed")
    print(f"  falls below the minimum at {clock(crossed)}")
    print(f"  sweep:       call at {clock(a['called'][0])}, deposit needed {money(needed(leo, ldlm_price(a['called'][0])))}")
    print(f"  incremental: call at {clock(crossed)}, deposit needed {money(needed(leo, ldlm_price(crossed)))}")
