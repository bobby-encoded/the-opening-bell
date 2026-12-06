SERVERS = 8
SESSION_RATE = 800
RATE_LIMIT = 50
OPEN = 9 * 3600 + 30 * 60


def lcg(seed):
    while True:
        seed = (1103515245 * seed + 12345) % 2**31
        yield seed


def clock(t):
    s = OPEN + t
    return f"{s // 3600}:{s % 3600 // 60:02d}:{s % 60:02d}"


def run(versions, flag, seconds, rollback_at=None, gateway_limits=False):
    rnd = lcg(22)
    versions = list(versions)
    sweeping = [[] for _ in range(SERVERS)]
    killed = [False] * SERVERS
    breach = [0] * SERVERS
    customer_orders = sent = unwanted = refused = 0
    stopped_at = None

    for t in range(seconds):
        if t == rollback_at:
            versions = ["4.11"] * SERVERS

        for s in range(SERVERS):
            if (t + s) % 4 == 0:
                customer_orders += 1
                qty = 10 + next(rnd) % 191
                target = s
                if killed[target]:
                    target = (s + 1) % SERVERS
                if versions[target] == "4.11" and flag == "SWEEP":
                    sweeping[target].append([qty, 0])
                else:
                    sent += 1

        for s in range(SERVERS):
            if killed[s] or not sweeping[s]:
                continue
            attempts = SESSION_RATE
            allowed = min(attempts, RATE_LIMIT) if gateway_limits else attempts
            if gateway_limits and attempts > RATE_LIMIT:
                breach[s] += 1
            for i in range(allowed):
                order = sweeping[s][i % len(sweeping[s])]
                if gateway_limits and order[1] >= order[0]:
                    refused += 1
                    continue
                order[1] += 1
                sent += 1
            refused += attempts - allowed
            if gateway_limits and breach[s] >= 2:
                killed[s] = True
                stopped_at = stopped_at or t + 1

    for s in range(SERVERS):
        unwanted += sum(max(0, done - want) for want, done in sweeping[s])
    return customer_orders, sent, unwanted, refused, stopped_at, killed.count(True)


def deploy(automated):
    versions = ["4.12"] * SERVERS
    versions[7] = "4.11"
    if not automated:
        return versions, True
    return versions, len(set(versions)) == 1


if __name__ == "__main__":
    versions, _ = deploy(automated=False)
    print("the summer deploy: 8 routers, router 8 missed, the old SWEEP flag reused for the venue split")
    c, sent, unwanted, _, _, _ = run(versions, "SWEEP", 480)
    print(f"  {clock(0)} to {clock(480)}  router 8 sweeps:                   {sent:>9,} orders sent")
    c, sent, unwanted, _, _, _ = run(versions, "SWEEP", 600, rollback_at=480)
    print(f"  {clock(480)}             'roll back' routers 1-7, flag left on: all 8 sweep")
    print(f"  {clock(600)}             someone pulls the exchange sessions")
    print(f"  customer orders: {c:,}   orders sent: {sent:,}   shares no customer asked for: {unwanted:,}")
    print()

    print("the same bad deploy, with limits in the gateway (outside the router)")
    c, sent, unwanted, refused, stopped, n = run(versions, "SWEEP", 600, gateway_limits=True)
    print(f"  router 8 over {RATE_LIMIT}/s for 2 s: kill switch cut it off at {clock(stopped)}; routers cut off: {n}")
    print(f"  customer orders: {c:,}   orders sent: {sent:,}   refused: {refused:,}   shares no customer asked for: {unwanted:,}")
    print()

    print("automated deploy, version check, new flag name, sweep code deleted")
    versions, may_flag = deploy(automated=True)
    print(f"  versions: {' '.join(versions)}")
    print(f"  turn on VENUE_SPLIT? {'yes' if may_flag else 'no: router 8 reports 4.11, deploy stopped'}")
    c, sent, unwanted, _, _, _ = run(versions, "VENUE_SPLIT" if may_flag else None, 600)
    print(f"  customer orders: {c:,}   orders sent: {sent:,}   shares no customer asked for: {unwanted:,}")
