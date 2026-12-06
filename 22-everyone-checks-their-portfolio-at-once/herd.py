END = 900
CAPACITY = 40_000
ORDERS = 1_500
ALERT_OPENS = 12_000


def opens_at(t):
    if t < 60:
        return 3_000
    if t < 65:
        return 6_000 + ALERT_OPENS
    if t < 480:
        return 6_000
    return 3_000


def run(jitter=False, bulkhead=False, coalesce=False, outage=None, orders_use_it=True, read_only=False):
    calls_per_open = 1 if coalesce else 6
    max_tries = 4 if jitter else 20
    retries = [[0] * (max_tries + 1) for _ in range(END + 64)]
    down_until, cold_until, hot_seconds = -1, -1, 0
    falls, peak = 0, 0
    opens_failed = opens_read_only = orders_failed = 0
    for t in range(END):
        forced_down = outage is not None and outage[0] <= t < outage[1]
        up = t >= down_until and not forced_down
        cap = CAPACITY * 3 // 4 if t < cold_until else CAPACITY
        groups = [(1, opens_at(t))] + [(k, retries[t][k]) for k in range(2, max_tries + 1)]
        opens = sum(n for _, n in groups)
        load = opens * calls_per_open
        if orders_use_it and not bulkhead:
            load += ORDERS
        peak = max(peak, load)
        if not up:
            ok_num, ok_den = 0, 1
        elif load <= cap:
            ok_num, ok_den = 1, 1
        else:
            ok_num, ok_den = cap * cap, load * load
        if orders_use_it:
            if bulkhead:
                if forced_down:
                    orders_failed += ORDERS
            else:
                orders_failed += ORDERS - ORDERS * ok_num // ok_den
        for k, n in groups:
            failed = n - n * ok_num // ok_den
            if failed == 0:
                continue
            if read_only:
                opens_read_only += failed
                continue
            if k >= max_tries:
                opens_failed += failed
            elif jitter:
                window = 2 ** k
                for i in range(window):
                    retries[t + 1 + i][k + 1] += failed // window + (1 if i < failed % window else 0)
            else:
                retries[t + 1][k + 1] += failed
        if up and load > cap * 3 // 2:
            hot_seconds += 1
            if hot_seconds >= 5:
                falls += 1
                down_until, cold_until, hot_seconds = t + 61, t + 91, 0
        else:
            hot_seconds = 0
    return peak, falls, opens_failed, opens_read_only, orders_failed


if __name__ == "__main__":
    print("Thursday 9:30 to 9:45; account service handles 40,000 calls a second; price alerts at 9:31:00")
    print(f"  {'':<32}{'peak load':>11}{'fell over':>11}{'opens failed':>14}{'orders failed':>15}")
    rows = [
        ("in-step retries (as it ran)", {}),
        ("+ bulkhead for orders", {"bulkhead": True}),
        ("+ coalescing, 1 call per open", {"bulkhead": True, "coalesce": True}),
    ]
    for label, opts in rows:
        peak, falls, failed, _, orders = run(**opts)
        print(f"  {label:<32}{peak:>11,}{falls:>11}{failed:>14,}{orders:>15,}")
    print()
    print("and when it goes down anyway (a bad deploy, 9:33:00 to 9:34:00), with both fixes above:")
    print(f"  {'':<32}{'fell over':>11}{'opens failed':>14}{'read-only':>12}{'orders failed':>15}")
    base = {"bulkhead": True, "coalesce": True, "outage": (180, 240)}
    rows = [
        ("in-step retries", base),
        ("+ jittered backoff, 4 tries", {**base, "jitter": True}),
        ("+ orders don't call it", {**base, "jitter": True, "orders_use_it": False}),
        ("+ read-only portfolio", {**base, "jitter": True, "orders_use_it": False, "read_only": True}),
    ]
    for label, opts in rows:
        _, falls, failed, read_only, orders = run(**opts)
        print(f"  {label:<32}{falls:>11}{failed:>14,}{read_only:>12,}{orders:>15,}")
