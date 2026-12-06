from collections import deque

STEP = 50
END = 600_000
CHECK = 100_000
SYMBOLS = ["LDLM", "KTWK", "S3", "S4", "S5", "S6", "S7", "S8", "S9", "XNAM"]
PERIOD = [10, 50, 100, 100, 100, 100, 100, 100, 100, 15_000]
OFFSET = [0, 0, 0, 0, 0, 0, 0, 0, 0, 5_000]
BYTES_PER_UPDATE = 200
SLOW_CLIENTS = 3_000
BASE_MB = 2_048
MIN_GAP = 250
CLOSE_AFTER = 30_000


def link_capacity(t):
    if t < 10_000:
        return 25
    if t < 70_000:
        return 0
    return 2


def updates_in(t):
    out = []
    for s, (period, offset) in enumerate(zip(PERIOD, OFFSET)):
        first = max(0, (t - offset + period - 1) // period)
        k = first
        while offset + k * period < t + STEP:
            out.append((offset + k * period, s, k + 1))
            k += 1
    out.sort()
    return out


def clock(ms):
    minutes, rest = divmod(ms // 1_000, 60)
    return f"9:{30 + minutes:02d}:{rest:02d}"


def run(mode, memory_mb=12_288):
    queue = deque()
    latest, dirty_since, last_sent = {}, {}, [-MIN_GAP] * 10
    screen = [None] * 10
    newest = [0] * 10
    peak_bytes, oom_at = 0, None
    unwritable_since, connected = None, True
    closed_at = reconnected_at = None
    seen = None
    for t in range(0, END, STEP):
        for when, s, seq in updates_in(t):
            newest[s] = seq
            if not connected:
                continue
            if mode in ("unbounded", "bounded"):
                queue.append((when, s, seq))
                if mode == "bounded" and len(queue) > 1_000:
                    queue.popleft()
            else:
                latest[s] = (when, seq)
                dirty_since.setdefault(s, when)
        cap = link_capacity(t)
        if mode == "close":
            if cap == 0 and connected:
                unwritable_since = t if unwritable_since is None else unwritable_since
                if t - unwritable_since >= CLOSE_AFTER:
                    connected, closed_at = False, t
                    latest.clear()
                    dirty_since.clear()
            elif cap > 0:
                unwritable_since = None
                if not connected:
                    connected, reconnected_at = True, t
                    for s in range(10):
                        latest[s] = (t, newest[s])
                        dirty_since[s] = t
        if mode in ("unbounded", "bounded"):
            for _ in range(min(cap, len(queue))):
                when, s, seq = queue.popleft()
                screen[s] = (when, seq)
            buffered = len(queue)
        else:
            ready = sorted((dirty_since[s], s) for s in dirty_since if t - last_sent[s] >= MIN_GAP)
            for _, s in ready[:cap]:
                screen[s] = latest[s]
                last_sent[s] = t
                del dirty_since[s]
            buffered = len(latest) if connected else 0
        peak_bytes = max(peak_bytes, buffered * BYTES_PER_UPDATE)
        used_mb = BASE_MB + SLOW_CLIENTS * buffered * BYTES_PER_UPDATE // (1024 * 1024)
        if used_mb > memory_mb:
            oom_at = t
            break
        if t + STEP == CHECK:
            ldlm_age = CHECK - screen[0][0]
            xnam_behind = newest[9] - screen[9][1]
            seen = (ldlm_age, xnam_behind)
    peak_mb = BASE_MB + SLOW_CLIENTS * peak_bytes // (1024 * 1024)
    return seen, peak_bytes, peak_mb, oom_at, closed_at, reconnected_at


def tenths(numerator, denominator):
    n = (numerator * 10 * 2 + denominator) // (2 * denominator)
    return f"{n // 10:,}.{n % 10}"


def show(label, result, memory_mb=12_288):
    (age, behind), peak_bytes, peak_mb, oom_at, _, _ = result
    oom = clock(oom_at) if oom_at is not None else "never"
    peak = tenths(min(peak_mb, memory_mb), 1024) + " GB"
    if peak_bytes >= 1024 * 1024:
        buffer = tenths(peak_bytes, 1024 * 1024) + " MB"
    else:
        buffer = tenths(peak_bytes, 1024) + " KB"
    print(f"  {label:<30}{buffer:>12}{tenths(age, 1000):>9} s{behind:>8}{peak:>10}{oom:>9}")


if __name__ == "__main__":
    print("maya's phone, 10 symbols, tunnel 9:30:10 to 9:31:10, weak signal after; her screen at 9:31:40")
    print(f"  {'':<30}{'buffer':>12}{'LDLM age':>11}{'XNAM':>8}{'server':>10}{'out of':>9}")
    print(f"  {'':<30}{'per client':>12}{'on screen':>11}{'behind':>8}{'memory':>10}{'memory':>9}")
    show("unbounded queue (as it ran)", run("unbounded"))
    show("unbounded, 48 GB server", run("unbounded", 49_152), 49_152)
    show("bounded 1,000, drop oldest", run("bounded"))
    show("conflate, latest wins", run("conflate"))
    last = run("close")
    show("+ close at 30 s, snapshot", last)
    print()
    print(f"with close: connection closed at {clock(last[4])}, resubscribed at {clock(last[5])} with a snapshot of 10 prices")
