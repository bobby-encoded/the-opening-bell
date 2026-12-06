PAUSE_START, PAUSE_END = 0, 300
SHOWN_CENTS, REOPEN_CENTS = 26_95, 28_58
CACHE_REFRESH = 60
LAST_REFRESH = -35


def lcg(seed):
    while True:
        seed = (1103515245 * seed + 12345) % 2**31
        yield seed


def orders():
    rnd = lcg(21)
    out = []
    for k in range(110):
        t = 3 * k
        account = "TB-2002" if t == 30 else f"TB-{7000 + k}"
        shares = 200 if account == "TB-2002" else 10 + next(rnd) % 191
        out.append((t, account, shares))
    return out


def money(cents):
    return f"${cents / 100:,.2f}"


def clock(base_h, base_m, t):
    total = base_h * 3600 + base_m * 60 + t
    return f"{total // 3600}:{total % 3600 // 60:02d}:{total % 60:02d}"


def cached_status_and_queue():
    def seen_at(t):
        return LAST_REFRESH + ((t - LAST_REFRESH) // CACHE_REFRESH) * CACHE_REFRESH

    bounced, queued = 0, []
    for t, account, shares in orders():
        if PAUSE_START <= seen_at(t) < PAUSE_END:
            queued.append((t, account, shares))
        elif PAUSE_START <= t < PAUSE_END:
            bounced += 1

    release_at = seen_at(PAUSE_END) + CACHE_REFRESH
    in_pause = [(a, s) for t, a, s in queued if t < PAUSE_END]
    extra = sum(shares * (REOPEN_CENTS - SHOWN_CENTS) for _, shares in in_pause)
    leo = next(shares for account, shares in in_pause if account == "TB-2002")
    return bounced, len(queued), len(queued) - len(in_pause), release_at, extra, leo


def status_event_and_reject():
    events = [(PAUSE_START, "KTWK", "halted"), (PAUSE_END, "KTWK", "trading")]
    status = {"KTWK": "trading"}
    rejected = sent = 0
    pending = list(events)
    for t, account, shares in orders():
        while pending and pending[0][0] <= t:
            _, symbol, new = pending.pop(0)
            status[symbol] = new
        if status["KTWK"] == "halted":
            rejected += 1
        else:
            sent += 1
    return rejected, sent


def market_wide(drop_pct, hhmm):
    before_325 = hhmm < 1525
    if drop_pct >= 20:
        return "level 3: closed for the rest of the day"
    if drop_pct >= 13:
        return "level 2: halt 15 minutes" if before_325 else "level 2: after 15:25, no halt"
    if drop_pct >= 7:
        return "level 1: halt 15 minutes" if before_325 else "level 1: after 15:25, no halt"
    return "no halt"


def partition_lags(pushed):
    lags = [0 if pushed else (CACHE_REFRESH - (i * 37) % CACHE_REFRESH) % CACHE_REFRESH for i in range(64)]
    return max(lags), sum(lags) * 6


if __name__ == "__main__":
    total = len([o for o in orders() if PAUSE_START <= o[0] < PAUSE_END])
    print(f"part 1: KTWK paused 10:41:00 to 10:46:00, {total} market buys arrive during the pause")
    bounced, queued, late, release_at, extra, leo = cached_status_and_queue()
    print("  status cached for 60 s, queue until the reopen:")
    print(f"    sent into the pause, bounced by the exchange: {bounced}")
    print(f"    queued until the cache saw the reopen:        {queued} ({late} of them after it had reopened)")
    print(f"    all sent at once at:                          {clock(10, 41, release_at)}")
    print(f"    paid {money(REOPEN_CENTS)} a share, had seen {money(SHOWN_CENTS)}:         {money(extra)} more in total")
    print(f"    leo's 200 shares:                             {money(leo * REOPEN_CENTS)} "
          f"(he saw {money(leo * SHOWN_CENTS)})")
    rejected, sent = status_event_and_reject()
    print("  status as an event, reject while halted:")
    print(f"    rejected at once with \"KTWK halted\":          {rejected}")
    print("    sent into the pause or queued:                0")
    print(f"    sent after the reopen, at the new price:      {sent}")
    print()

    print("part 2: market-wide circuit breakers (S&P 500 drop from yesterday's close)")
    for drop, hhmm in [(6.9, 1000), (7.2, 938), (7.6, 1531), (13.4, 1102), (13.1, 1540), (20.1, 1400)]:
        print(f"  {drop:4.1f}% at {hhmm // 100:2d}:{hhmm % 100:02d}  ->  {market_wide(drop, hhmm)}")
    print()

    print("part 3: a market-wide halt reaching 64 account partitions")
    worst, accepted = partition_lags(pushed=False)
    print(f"  each partition refreshes a cached copy: slowest stops after {worst:2d} s, {accepted:,} orders accepted while halted")
    worst, accepted = partition_lags(pushed=True)
    print(f"  halt applied as an event:               slowest stops after {worst:2d} s, {accepted:,} orders accepted while halted")
