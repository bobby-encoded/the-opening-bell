from collections import deque

SERVICE_MS = 2
CUSTOMERS_PER_SECOND = [1_400, 1_000, 700] + [500] * 7 + [150] * 20
SCRIPT_PER_SECOND = [400] * 20
LEO_CANCEL_AT = 1_000
RATE_PER_SECOND, BURST = 10, 20
BUDGET_MS = 50
AUTOSCALER_READY = "9:35:40"


def spread(per_second, account):
    out = []
    for second, n in enumerate(per_second):
        for i in range(n):
            out.append((second * 1_000 + (i * 1_000) // n, account))
    return out


def arrivals(split_before_open):
    customers = list(CUSTOMERS_PER_SECOND)
    if split_before_open:
        customers = [n // 2 for n in customers]
    events = []
    cid = 0
    for t, _ in spread(customers, "customer"):
        cid += 1
        events.append((t, 0, f"C{cid}", "new"))
    for t, acct in spread(SCRIPT_PER_SECOND, "TB-3070"):
        events.append((t, 1, acct, "new"))
    events.append((LEO_CANCEL_AT, 2, "TB-2002", "cancel"))
    events.sort()
    return events


def clock(ms):
    seconds, rest = divmod(ms, 1_000)
    return f"9:30:{seconds:02d}.{rest // 100}"


def run(split=False, rate_limit=False, admission=False, cancels_first=False):
    events = arrivals(split)
    main, cancel_lane = deque(), deque()
    buckets = {}
    busy_until = 0
    waits, leo_wait = [], None
    limited = busy_rejects = 0
    last_done = 0
    i, t = 0, 0
    while i < len(events) or main or cancel_lane or busy_until > t:
        while i < len(events) and events[i][0] == t:
            _, _, account, kind = events[i]
            i += 1
            if rate_limit:
                tokens, last = buckets.get(account, (BURST * 1_000, t))
                tokens = min(BURST * 1_000, tokens + (t - last) * RATE_PER_SECOND)
                if tokens < 1_000:
                    buckets[account] = (tokens, t)
                    limited += 1
                    continue
                buckets[account] = (tokens - 1_000, t)
            if kind == "cancel" and cancels_first:
                cancel_lane.append((t, account, kind))
                continue
            if admission and kind == "new":
                in_service = max(0, busy_until - t)
                expected_wait = in_service + len(main) * SERVICE_MS
                if expected_wait > BUDGET_MS:
                    busy_rejects += 1
                    continue
            main.append((t, account, kind))
        if busy_until <= t and (cancel_lane or main):
            arrived, account, kind = (cancel_lane or main).popleft()
            wait = t - arrived
            if kind == "cancel":
                leo_wait = wait
            else:
                waits.append(wait)
            busy_until = t + SERVICE_MS
            last_done = busy_until
        t += 1
    waits.sort()
    p99 = waits[(99 * len(waits) + 99) // 100 - 1]
    return len(waits), busy_rejects, limited, p99, waits[-1], leo_wait, last_done


def show(label, result):
    accepted, busy, limited, p99, worst, leo, _ = result
    print(f"  {label:<28}{accepted:>9,}{busy:>7,}{limited:>9,}{p99:>8,} ms{worst:>8,} ms{leo:>8,} ms")


if __name__ == "__main__":
    print("partition 17, 9:30:00 to 9:30:30, one writer at 500 orders a second")
    print(f"  {'':<28}{'accepted':>9}{'busy':>7}{'limited':>9}{'p99 wait':>11}{'worst':>11}{'leo cancel':>11}")
    first = run()
    show("one queue (as it ran)", first)
    show("+ split partitions at 9:00", run(split=True))
    show("+ per-account rate limit", run(split=True, rate_limit=True))
    show("+ admission control", run(split=True, rate_limit=True, admission=True))
    show("+ cancels first", run(split=True, rate_limit=True, admission=True, cancels_first=True))
    print()
    print(f"CPU autoscaler: new servers ready at {AUTOSCALER_READY}; partition 17 had drained by {clock(first[6])}")
