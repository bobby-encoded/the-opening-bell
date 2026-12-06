SYMBOLS = ("KTWK", "LDLM", "XNAM")
PRICE = {"KTWK": 18_40, "LDLM": 41_20, "XNAM": 96_15}
SPIKE_FROM, SPIKE_TO = 14 * 3600 + 31 * 60 + 5, 14 * 3600 + 31 * 60 + 9
CLEARING_FIRM = "CLEARCO"
TODAY = "TUE"

_state = 2400


def rand(n):
    global _state
    _state = (_state * 6364136223846793005 + 1442695040888963407) & 0xFFFFFFFFFFFFFFFF
    return (_state >> 33) % n


def money(cents):
    return ("-" if cents < 0 else "") + f"${abs(cents) / 100:,.2f}"


def build_day():
    accounts = ["TB-1001", "TB-2002"] + [f"TB-{3000 + i}" for i in range(2000)]
    opening = {}
    for a in accounts:
        for s in SYMBOLS:
            opening[(a, s)] = 10 * (1 + rand(50)) if rand(3) > 0 else 0
    opening[("TB-1001", "LDLM")], opening[("TB-2002", "LDLM")] = 40, 300

    fills = []
    for a in accounts[2:]:
        for _ in range(rand(4)):
            s = SYMBOLS[rand(3)]
            qty = 1 + rand(100)
            if rand(2) == 0 and opening[(a, s)] >= qty:
                qty = -qty
            second = 9 * 3600 + 30 * 60 + rand(6 * 3600 + 30 * 60)
            if s == "LDLM" and SPIKE_FROM <= second < SPIKE_TO:
                second -= 60
            fills.append([a, s, qty, PRICE[s] + rand(41) - 20, second])
    spike = [("TB-2002", 15)] + [(accounts[2 + rand(2000)], 5 * (1 + rand(20))) for _ in range(6)]
    for i, (a, qty) in enumerate(spike):
        fills.append([a, "LDLM", qty, 44_10 - i * 3, SPIKE_FROM + i // 2])
    fills.sort(key=lambda f: (f[4], f[0], f[1]))
    fills = [(f"F-{i + 1:05d}", *f) for i, f in enumerate(fills)]
    busts = [f[0] for f in fills if f[2] == "LDLM" and SPIKE_FROM <= f[5] < SPIKE_TO]
    return accounts, opening, fills, busts


def journal_from(fills):
    return [(a, s, qty, -qty * price, fid) for fid, a, s, qty, price, _ in fills]


def positions_from(opening, entries):
    pos = dict(opening)
    for a, s, qty, _, _ in entries:
        pos[(a, s)] += qty
    return pos


def clearing_file(date, opening, fills, busts):
    rows = dict(opening)
    for fid, a, s, qty, _, _ in fills:
        if fid not in busts:
            rows[(a, s)] += qty
    body = [(a, s, q) for (a, s), q in sorted(rows.items())]
    return {"date": date, "sender": CLEARING_FIRM, "rows": body,
            "trailer_rows": len(body), "trailer_total": sum(q for _, _, q in body)}


def compare(ours, file):
    theirs = {(a, s): q for a, s, q in file["rows"]}
    keys = sorted(set(ours) | set(theirs))
    return [(k, ours.get(k, 0), theirs.get(k, 0)) for k in keys if ours.get(k, 0) != theirs.get(k, 0)]


def file_checks(file, known_accounts, yesterday_rows):
    keys = [(a, s) for a, s, _ in file["rows"]]
    return [
        ("business date is today", file["date"] == TODAY),
        ("sender is the clearing firm", file["sender"] == CLEARING_FIRM),
        ("row count matches the trailer", len(file["rows"]) == file["trailer_rows"]),
        ("quantities add up to the trailer total", sum(q for _, _, q in file["rows"]) == file["trailer_total"]),
        ("no duplicate account and symbol", len(keys) == len(set(keys))),
        ("every account and symbol is known", all(a in known_accounts and s in SYMBOLS for a, s in keys)),
        ("row count within 5% of yesterday's", abs(len(keys) - yesterday_rows) * 20 <= yesterday_rows),
    ]


if __name__ == "__main__":
    accounts, opening, fills, busts = build_day()
    entries = journal_from(fills)
    ours = positions_from(opening, entries)
    tonight = clearing_file(TODAY, opening, fills, set(busts))
    print(f"Tuesday: {len(accounts):,} accounts, {len(fills):,} fills, {len(busts)} busted by the exchange after the close\n")

    breaks = compare(ours, tonight)
    print(f"1. Tuesday night: our positions vs the clearing firm's file ({len(tonight['rows']):,} rows)")
    print(f"  matched {len(tonight['rows']) - len(breaks):,}, breaks {len(breaks)}")
    for (a, s), q_ours, q_theirs in breaks:
        print(f"    {a}  {s}  ours {q_ours:>4}  theirs {q_theirs:>4}  diff {q_ours - q_theirs:+d}")
    print()

    overwritten = dict(ours)
    for key, _, q_theirs in breaks:
        overwritten[key] = q_theirs
    rebuilt = positions_from(opening, entries)
    drift = [k for k in sorted(overwritten) if overwritten[k] != rebuilt[k]]
    paid = sum(-cash for a, s, qty, cash, fid in entries if fid in busts)
    print("2. The wrong fix: UPDATE our positions to match their file")
    print(f"  breaks after the update: {len(compare(overwritten, tonight))}")
    print(f"  positions that no longer match the journal: {len(drift)}")
    print(f"  cash paid for shares the positions no longer show: {money(paid)}")
    print("  entries explaining the change: 0\n")

    stale = clearing_file("MON", opening, [], set())
    stale_breaks = compare(ours, stale)
    print("3. Another night: the clearing firm resends the previous day's file by mistake")
    print(f"  compared anyway: {len(stale_breaks):,} breaks; 'make ours match' would rewrite {len(stale_breaks):,} positions")
    print("  checked first:")
    for name, ok in file_checks(stale, set(accounts), len(tonight["rows"])):
        print(f"    {'pass' if ok else 'FAIL'}  {name}")
    print("  -> file quarantined, clearing firm asked to resend; nothing compared\n")

    print("4. The right way, on Tuesday's file")
    checks = file_checks(tonight, set(accounts), len(tonight["rows"]))
    print(f"  file checks: {sum(ok for _, ok in checks)} of {len(checks)} pass")
    by_fill = {f[0]: f for f in fills}
    corrections = []
    for n, ((a, s), q_ours, q_theirs) in enumerate(compare(ours, tonight), start=1):
        case = f"BRK-{n:03d}"
        explained = [by_fill[fid] for fid in busts if by_fill[fid][1] == a and by_fill[fid][2] == s]
        if sum(f[3] for f in explained) == q_ours - q_theirs:
            for fid, _, _, qty, price, _ in explained:
                corrections.append((a, s, -qty, qty * price, f"{case} reverses {fid} (exchange bust)"))
        else:
            print(f"  {case} {a} {s}: not explained, stays open and escalates")
    for a, s, qty, cash, ref in corrections:
        if a == "TB-2002":
            print(f"  {a}  {s}  {qty:+d} shares  {money(cash)} back  {ref}")
    print(f"  correcting entries posted: {len(corrections)} (each points at its case)")
    fixed = positions_from(opening, entries + corrections)
    print(f"  breaks after corrections: {len(compare(fixed, tonight))}")
    print(f"  cases: {len(corrections)} closed, 0 open; positions edited by hand: 0")
    print(f"  cash returned to customers: {money(sum(c[3] for c in corrections))}")
