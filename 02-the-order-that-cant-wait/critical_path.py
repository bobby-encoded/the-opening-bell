import heapq

WORKERS = 256
RATES = [7_500, 5_000, 3_000, 2_000, 1_500, 1_200, 1_000, 900, 800, 750]
BUDGET_US = 100_000

VALIDATE, RISK_RESERVE, JOURNAL, SEND = 1_000, 1_000, 6_000, 3_000
REPORT_DB, EMAIL, ANALYTICS = 20_000, 60_000, 10_000
ENQUEUE = 2_000
SLOW_PATH_WORKERS = 64


def arrivals():
    times = []
    for second, rate in enumerate(RATES):
        for j in range(rate):
            times.append(second * 1_000_000 + j * 1_000_000 // rate)
    return times


def ms(us):
    return f"{(us + 500) // 1000:,} ms"


def secs(us):
    tenths = (us + 50_000) // 100_000
    return f"{tenths // 10}.{tenths % 10} s"


def pct(values, p):
    ordered = sorted(values)
    return ordered[(p * len(ordered) + 99) // 100 - 1]


def run_workers(times, service_us, workers):
    free = [0] * workers
    starts = []
    for t in times:
        earliest = heapq.heappop(free)
        start = max(t, earliest)
        heapq.heappush(free, start + service_us)
        starts.append(start)
    return starts


def everything_inline(times):
    service = VALIDATE + RISK_RESERVE + JOURNAL + REPORT_DB + SEND + EMAIL + ANALYTICS
    starts = run_workers(times, service, WORKERS)
    answer = [s + service - t for s, t in zip(starts, times)]
    to_exchange = [s + VALIDATE + RISK_RESERVE + JOURNAL + REPORT_DB + SEND - t for s, t in zip(starts, times)]
    return answer, to_exchange


def queue_everything(times):
    answer = [ENQUEUE] * len(times)
    service = VALIDATE + RISK_RESERVE + JOURNAL + REPORT_DB + SEND + EMAIL + ANALYTICS
    starts = run_workers([t + ENQUEUE for t in times], service, WORKERS)
    to_exchange = [s + VALIDATE + RISK_RESERVE + JOURNAL + REPORT_DB + SEND - t for s, t in zip(starts, times)]
    return answer, to_exchange


def critical_path_only(times, journal=JOURNAL, deadline=None):
    service = VALIDATE + RISK_RESERVE + journal + SEND
    free = [0] * WORKERS
    answer, to_exchange, accepted_at, rejected = [], [], [], 0
    for t in times:
        earliest = free[0]
        start = max(t, earliest)
        if deadline is not None and start + service - t > deadline:
            rejected += 1
            continue
        heapq.heapreplace(free, start + service)
        answer.append(start + service - t)
        to_exchange.append(start + service - t)
        accepted_at.append(start + service)
    slow = run_workers(accepted_at, REPORT_DB + EMAIL + ANALYTICS, SLOW_PATH_WORKERS)
    email_after_tap = [s + REPORT_DB + EMAIL - (a - service) for s, a in zip(slow, accepted_at)]
    return answer, to_exchange, email_after_tap, rejected


def line(label, values):
    late = sum(1 for v in values if v > BUDGET_US)
    return f"  {label:<26}p50 {ms(pct(values, 50)):>9}   p99 {ms(pct(values, 99)):>9}   over 100 ms: {late:,}"


if __name__ == "__main__":
    times = arrivals()
    print(f"The open: {len(times):,} orders in the first 10 seconds ({RATES[0]:,} in the first), {WORKERS} workers")
    print()

    answer, to_exchange = everything_inline(times)
    print(f"1. everything on the order path ({ms(VALIDATE + RISK_RESERVE + JOURNAL + REPORT_DB + SEND + EMAIL + ANALYTICS)} of work per order)")
    print(line("tap to \"accepted\"", answer))
    print(line("tap to the exchange", to_exchange))
    print(f"  slowest order reached the exchange after {secs(max(to_exchange))}")
    print()

    answer, to_exchange = queue_everything(times)
    print("2. put the orders on a queue, answer \"received\"")
    print(line("tap to \"received\"", answer))
    print(line("tap to the exchange", to_exchange))
    print(f"  slowest order reached the exchange after {secs(max(to_exchange))}")
    print()

    answer, to_exchange, email, _ = critical_path_only(times)
    print(f"3. critical path only ({ms(VALIDATE + RISK_RESERVE + JOURNAL + SEND)}), the rest from the journal afterwards")
    print(line("tap to \"accepted\"", answer))
    print(line("tap to the exchange", to_exchange))
    print(f"  confirmation emails: p50 {secs(pct(email, 50))} after the tap, p99 {secs(pct(email, 99))}, and nobody minds")
    print()

    slow_journal = 40_000
    print("4. the same fix on a bad second: the journal's replica slows to 40 ms")
    answer, _, _, _ = critical_path_only(times, journal=slow_journal)
    print(line("no deadline", answer))
    answer, _, _, rejected = critical_path_only(times, journal=slow_journal, deadline=BUDGET_US)
    print(line("100 ms deadline, accepted", answer))
    print(f"  rejected fast (\"market busy, try again\"): {rejected:,} of {len(times):,}, each answered in {ms(VALIDATE)}")
