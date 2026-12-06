import hashlib

TOLERANCE_MS = 50
ALERT_MS = TOLERANCE_MS // 2

OFFSET = {"api-gw": 2, "partition-17": 1, "order-mgr": -3, "exch-gw": 186, "exchange": 0}

EVENTS = [
    (1, "api-gw", "received from leo's app", 102, None),
    (2, "partition-17", "risk checked, shares reserved", 105, 1),
    (3, "partition-17", "written to the journal", 107, 2),
    (4, "order-mgr", "picked up from the journal", 110, 3),
    (5, "exch-gw", "sent to the exchange", 112, 4),
    (6, "exchange", "received", 113, 5),
    (7, "exchange", "acknowledged", 114, 6),
    (8, "exch-gw", "ack received", 116, 7),
    (9, "exchange", "filled 120 at $72.50", 2450, 6),
    (10, "exch-gw", "fill received", 2452, 9),
    (11, "api-gw", "cancel request from leo", 2500, 1),
    (12, "exch-gw", "cancel sent", 2506, 11),
    (13, "exchange", "cancelled the other 180", 2508, 12),
    (14, "exch-gw", "cancel confirmed", 2510, 13),
]


def clock(ms):
    total = (10 * 3600 + 14 * 60 + 7) * 1000 + ms
    h, rest = divmod(total, 3_600_000)
    m, rest = divmod(rest, 60_000)
    s, ms = divmod(rest, 1000)
    return f"{h:02d}:{m:02d}:{s:02d}.{ms:03d}"


def stamped(event):
    seq, server, what, true_ms, cause = event
    return true_ms + OFFSET[server]


def by_timestamp():
    print("leo's order TB-58841, sorted by each server's timestamp")
    rows = sorted(EVENTS, key=lambda e: (stamped(e), e[0]))
    seen = set()
    wrong = 0
    for e in rows:
        seq, server, what, _, cause = e
        flag = ""
        if cause is not None and cause not in seen:
            flag = f"  <- before its cause (#{cause})"
            wrong += 1
        seen.add(seq)
        print(f"  {clock(stamped(e))}  #{seq:<2} {server:<12} {what:<30}{flag}".rstrip())
    print(f"  {wrong} of {len(EVENTS)} events appear before the event that caused them\n")


def by_sequence():
    print("the same order by sequence (cause before effect), with each clock's offset")
    for e in EVENTS:
        seq, server, what, _, _ = e
        off = OFFSET[server]
        flag = "  OVER tolerance" if abs(off) > TOLERANCE_MS else ""
        print(f"  #{seq:<2} {clock(stamped(e))}  {server:<12} {what:<30} {off:+4d} ms{flag}")
    print()


def clock_check():
    print(f"clock check before the open (tolerance {TOLERANCE_MS} ms, alert at {ALERT_MS} ms)")
    for server in ["api-gw", "partition-17", "order-mgr", "exch-gw"]:
        off = OFFSET[server]
        status = "OVER" if abs(off) > TOLERANCE_MS else ("alert" if abs(off) > ALERT_MS else "ok")
        print(f"  {server:<12} {off:+5d} ms  {status}")
    print("exch-gw since its time server was switched off (+6 ms a day)")
    alerted = breached = False
    for day in range(1, 32):
        drift = 6 * day
        if drift > ALERT_MS and not alerted:
            alerted = True
            print(f"  day {day:>2}: {drift:+4d} ms  an alert at {ALERT_MS} ms would have fired here")
        elif drift > TOLERANCE_MS and not breached:
            breached = True
            print(f"  day {day:>2}: {drift:+4d} ms  over the tolerance")
        elif day == 31:
            print(f"  day {day:>2}: {drift:+4d} ms  the day of leo's order")
    print()


def record_text(r):
    return f"{r['seq']}|{r['server']}|{r['what']}|{clock(r['stamp'])}"


def chain(records):
    prev = "0" * 64
    hashes = []
    for r in records:
        prev = hashlib.sha256((prev + "|" + record_text(r)).encode()).hexdigest()
        hashes.append(prev)
    return hashes


def verify(records, hashes):
    prev = "0" * 64
    for r, stored in zip(records, hashes):
        prev = hashlib.sha256((prev + "|" + record_text(r)).encode()).hexdigest()
        if prev != stored:
            return f"broken at record #{r['seq']}"
    return f"ok, {len(records)} records, last hash {hashes[-1][:12]}"


def audit_trail():
    records = [{"seq": s, "server": sv, "what": w, "stamp": t + OFFSET[sv]} for s, sv, w, t, _ in EVENTS]
    hashes = chain(records)
    print("audit trail: each record's hash covers the record and the previous hash")
    print(f"  verify: {verify(records, hashes)}")

    edited = [dict(r) for r in records]
    edited[8]["what"] = "filled 150 at $72.50"
    print("  a support tool edits record #9 in place (filled 120 -> filled 150)")
    print(f"  verify: {verify(edited, hashes)}")

    records.append({"seq": 15, "server": "ops", "what": "note on #9: app showed 150, venue says 120",
                    "stamp": 2_873_000})
    hashes = chain(records)
    print("  instead: append record #15, a note that refers to #9 and changes nothing")
    print(f"  verify: {verify(records, hashes)}")


if __name__ == "__main__":
    by_timestamp()
    by_sequence()
    clock_check()
    audit_trail()
