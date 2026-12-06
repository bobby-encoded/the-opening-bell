START, END = 10 * 3600, 11 * 3600 + 30 * 60
STALL_FROM, STALL_TO = 10 * 3600 + 42 * 60, 10 * 3600 + 48 * 60
VENUES = (1, 2, 3)
NAMES = {1: "LIST", 2: "EXB", 3: "ATSC"}
ACK_DEADLINE_MS = 1_000
SLO_BAD_PER_10K = 10
PAGE_BURN_X10 = 144
SYNTHETIC_EVERY, SYNTHETIC_AT, SYNTHETIC_WAIT = 30, 15, 2
STALE_SECONDS = 10
LATE_ACK_SECONDS = 2

_state = 2002


def rand(n):
    global _state
    _state = (_state * 6364136223846793005 + 1442695040888963407) & 0xFFFFFFFFFFFFFFFF
    return (_state >> 33) % n


def clock(second):
    return f"{second // 3600:02d}:{second // 60 % 60:02d}:{second % 60:02d}"


def ack_latency(venue, sent_ms):
    if venue == 3 and STALL_FROM * 1000 <= sent_ms < STALL_TO * 1000:
        return None
    if rand(20_000) == 0:
        return 2_000 + rand(2_001)
    return 3 + rand(38)


def order_log():
    log = []
    for second in range(START, END):
        for _ in range(40 + rand(51)):
            sent = second * 1000 + rand(1000)
            accept_ms = 8 + rand(50)
            if rand(100) < 2:
                log.append((sent, 0, accept_ms, None, True))
                continue
            roll = rand(100)
            venue = 1 if roll < 50 else 2 if roll < 90 else 3
            log.append((sent, venue, accept_ms, ack_latency(venue, sent), False))
    return log


def pending_until(sent, ack):
    return sent + ack if ack is not None else STALL_TO * 1000


def seconds_where(intervals):
    hit = [False] * (END - START + 1)
    for start_ms, end_ms in intervals:
        first = max(START, -(-start_ms // 1000))
        for t in range(first, min(END, (end_ms - 1) // 1000) + 1):
            hit[t - START] = True
    return hit


def evaluate(name, firing):
    pages = false_pages = 0
    caught = clears = None
    was = False
    for t in range(START, END + 1):
        now = firing[t - START]
        if now and not was:
            pages += 1
            if not STALL_FROM <= t <= STALL_TO + 60:
                false_pages += 1
        if now and caught is None and t >= STALL_FROM:
            caught = t
        if not now and was and clears is None and t >= STALL_TO:
            clears = t
        was = now
    found = f"{clock(caught)} (+{caught - STALL_FROM}s)" if caught is not None else "never"
    print(f"  {name:<40}{pages:>6}{false_pages:>7}   {found:<20}{clock(clears) if clears else '-'}")


if __name__ == "__main__":
    log = order_log()
    sent_orders = [o for o in log if not o[4]]
    print(f"10:00-11:30: {len(log):,} orders, {len(sent_orders):,} accepted and routed\n")

    accept = sorted(o[2] for o in log)
    p99 = accept[len(accept) * 99 // 100]
    rejects = len(log) - len(sent_orders)
    heartbeats = 3 * (END - START) // 30
    print("1. What the dashboard watched")
    fast = sum(1 for ms in accept if ms <= 100) * 100 / len(accept)
    print(f"  accepted or rejected within 100 ms   {fast:.2f}%   p99 {p99} ms")
    print(f"  reject rate                          {rejects * 100 / len(log):.2f}%   (normal: about 2%)")
    print("  order service errors (5xx)           0")
    print(f"  FIX sessions                         3 of 3 logged on, {heartbeats} of {heartbeats} heartbeats on time\n")

    print("2. What customers needed (SLI = orders the venue acknowledged within 1 s; SLO 99.9%)")
    for v in VENUES:
        orders = [o for o in sent_orders if o[1] == v]
        good = sum(1 for o in orders if o[3] is not None and o[3] <= ACK_DEADLINE_MS)
        print(f"  {NAMES[v]:<4}  {len(orders):>7,} orders  {len(orders) - good:>5,} late or missing  {good * 100 / len(orders):7.2f}%")
    print("  ATSC, minute by minute:")
    for minute in range(STALL_FROM // 60 - 2, STALL_TO // 60 + 2):
        orders = [o for o in sent_orders if o[1] == 3 and o[0] // 60_000 == minute]
        bad = sum(1 for o in orders if o[3] is None or o[3] > ACK_DEADLINE_MS)
        flag = "   <- below SLO" if bad * 10_000 > SLO_BAD_PER_10K * len(orders) else ""
        print(f"    {minute // 60:02d}:{minute % 60:02d}  {len(orders):>4} orders  {bad:>4} not acknowledged{flag}")

    stuck = [o for o in sent_orders if o[3] is None]
    waited = [STALL_TO * 1000 - o[0] for o in stuck]
    print(f"  stuck at the restart: {len(stuck):,} orders, oldest {max(waited) // 1000}s,"
          f" average {sum(waited) // len(waited) // 1000}s old\n")

    print("3. Alert rules on the same log")
    print(f"  {'rule':<40}{'pages':>6}{'false':>7}   {'caught the stall':<20}clears")
    never = [False] * (END - START + 1)
    evaluate("order service error rate > 1%", never)
    evaluate("a FIX session logged off", never)

    late = [(o[0] + LATE_ACK_SECONDS * 1000, pending_until(o[0], o[3])) for o in sent_orders]
    evaluate(f"any order unacknowledged after {LATE_ACK_SECONDS}s", seconds_where(late))

    total = {v: [0] * (END - START + 2) for v in VENUES}
    bad = {v: [0] * (END - START + 2) for v in VENUES}
    for sent, v, _, ack, _ in sent_orders:
        due = (sent + ACK_DEADLINE_MS + 999) // 1000
        if due <= END:
            total[v][due - START] += 1
            if ack is None or ack > ACK_DEADLINE_MS:
                bad[v][due - START] += 1
    burning = []
    for t in range(START, END + 1):
        hot = False
        for v in VENUES:
            over = []
            for window in (300, 30):
                lo = max(START, t - window + 1)
                n = sum(total[v][lo - START:t - START + 1])
                b = sum(bad[v][lo - START:t - START + 1])
                over.append(n > 0 and b * 10_000 * 10 > PAGE_BURN_X10 * SLO_BAD_PER_10K * n)
            hot = hot or all(over)
        burning.append(hot)
    evaluate("ack burn rate, 5 min AND 30 s > 14.4", burning)

    synthetic = [False] * (END - START + 1)
    failing = False
    for t in range(START, END + 1):
        sent = t - SYNTHETIC_WAIT
        if sent >= START and sent % SYNTHETIC_EVERY == SYNTHETIC_AT:
            acks = [ack_latency(v, sent * 1000) for v in VENUES]
            failing = any(a is None or a > SYNTHETIC_WAIT * 1000 for a in acks)
        synthetic[t - START] = failing
    evaluate(f"synthetic order, no ack in {SYNTHETIC_WAIT}s", synthetic)

    stale = [(o[0] + STALE_SECONDS * 1000, pending_until(o[0], o[3])) for o in sent_orders]
    evaluate(f"oldest pending order > {STALE_SECONDS}s", seconds_where(stale))
