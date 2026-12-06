OPEN, CLOSE = 9 * 60 + 30, 16 * 60
ACCOUNTS, PARTITIONS = 40_000, 64
OTHER_COLLATERAL = 4_000_000_00
LDLM_RATE_PCT = 35
CAN_POST = 25_000_000_00
FIRM_LIMIT = 54_000_000_00
CHUNK = 500_000_00
HOTFIX_LIVE = OPEN + 22

_state = 2525


def rand(n):
    global _state
    _state = (_state * 6364136223846793005 + 1442695040888963407) & 0xFFFFFFFFFFFFFFFF
    return (_state >> 33) % n


def money(cents):
    return ("-" if cents < 0 else "") + f"${(abs(cents) + 50) // 100:,}"


def price(minute):
    if minute <= OPEN + 40:
        return 96_00 + (118_00 - 96_00) * (minute - OPEN) // 40
    return 118_00 - (118_00 - 74_00) * (minute - OPEN - 40) // (CLOSE - OPEN - 40)


def orders():
    held = [10 * (1 + rand(10)) if rand(10) < 6 else 0 for _ in range(ACCOUNTS)]
    held[1001], held[2002] = 40, 300
    day = []
    for minute in range(OPEN, CLOSE):
        busy = minute < OPEN + 60
        for _ in range((900 if busy else 300) + rand(101)):
            account = rand(ACCOUNTS)
            if account in (1001, 2002):
                account += 2
            qty = 1 + rand(30)
            if rand(100) < (80 if busy else 65):
                day.append((minute, account, "buy", qty, price(minute)))
            elif held[account] > 0:
                qty = min(qty, held[account])
                held[account] -= qty
                day.append((minute, account, "sell", qty, price(minute)))
        if minute == OPEN + 11:
            day.append((minute, 1001, "sell", 20, price(minute)))
        if minute == OPEN + 23:
            day.append((minute, 2002, "sell", 300, price(minute)))
    return day


def run(day, decide):
    r = {"buys": 0, "buy_value": 0, "buys_rejected": 0, "sells": 0, "sells_blocked": 0, "net": 0, "msg": "", "notes": [], "first": None}
    for minute, account, side, qty, px in day:
        ok, msg = decide(minute, account, side, qty * px)
        if ok and side == "buy":
            r["buys"] += 1
            r["buy_value"] += qty * px
            r["net"] += qty * px
        elif ok:
            r["sells"] += 1
            r["net"] -= qty * px
        else:
            r["buys_rejected" if side == "buy" else "sells_blocked"] += 1
            r["msg"] = r["msg"] or msg
            r["first"] = minute if r["first"] is None else r["first"]
        if account in (1001, 2002) and side == "sell":
            who = "maya" if account == 1001 else "leo"
            r["notes"].append(f"{who} sells {qty} at {minute // 60}:{minute % 60:02d}: {'filled' if ok else 'blocked'}")
    return r


def report(name, r):
    need = OTHER_COLLATERAL + max(r["net"], 0) * LDLM_RATE_PCT // 100
    print(name)
    print(f"  buys accepted {r['buys']:>7,} ({money(r['buy_value'])})   buys rejected {r['buys_rejected']:>7,}")
    print(f"  sells filled  {r['sells']:>7,}   sells blocked {r['sells_blocked']:>7,}")
    print(f"  net LDLM buys {money(r['net'])}   collateral tonight {money(need)}"
          f"   {'OVER by ' + money(need - CAN_POST) if need > CAN_POST else 'within ' + money(CAN_POST)}")
    if r["msg"]:
        print(f"  first rejection at {r['first'] // 60}:{r['first'] % 60:02d}; customers saw: \"{r['msg']}\"")
    for note in r["notes"]:
        print(f"  {note}")
    print()


if __name__ == "__main__":
    day = orders()
    buys = sum(1 for o in day if o[2] == "buy")
    print(f"Tuesday, LDLM: {len(day):,} orders ({buys:,} buys, {len(day) - buys:,} sells), "
          f"limit on net buys {money(FIRM_LIMIT)}\n")

    report("1. No limit", run(day, lambda m, a, side, v: (True, "")))

    def hotfix(minute, account, side, value):
        if minute >= HOTFIX_LIVE:
            return False, "Something went wrong. Please try again later."
        return True, ""
    report("2. The hotfix (hard-coded block on LDLM, live at 9:52)", run(day, hotfix))

    policy = {"LDLM": "closing_only"}
    def closing_only(minute, account, side, value):
        if side == "buy" and policy["LDLM"] == "closing_only":
            return False, "LDLM is closing-only today: you can sell or cancel, not buy. Why: tallyandbell.example/ldlm"
        return True, ""
    report("3. Closing-only switch, flipped at 9:00", run(day, closing_only))

    pool = [FIRM_LIMIT]
    local = [0] * PARTITIONS
    asks = [0]
    def firm_limit(minute, account, side, value):
        p = account % PARTITIONS
        if side == "sell":
            local[p] += value
            return True, ""
        while local[p] < value and pool[0] > 0:
            take = min(CHUNK, pool[0])
            pool[0] -= take
            local[p] += take
            asks[0] += 1
        if local[p] < value:
            return False, "LDLM buying is limited today: you can sell or cancel. Why: tallyandbell.example/ldlm"
        local[p] -= value
        return True, ""
    r = run(day, firm_limit)
    report("4. Firm limit, split across 64 partitions, closing-only when used up", r)
    print(f"  budget requests to the firm pool: {asks[0]} (one per {money(CHUNK)} chunk), "
          f"not one per buy ({r['buys']:,})")
    print(f"  budget left idle in partitions at the close: {money(sum(local))}")
