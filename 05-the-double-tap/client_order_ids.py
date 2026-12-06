SERVERS = 6
WINDOW = 5.0

TAPS = {
    "maya-1": ("maya", "TB-1001", "buy", 40, "LDLM", 41_20, "maya-ph-0001"),
    "leo-1":  ("leo",  "TB-2002", "sell", 50, "LDLM", 42_00, "leo-ph-0001"),
    "leo-2":  ("leo",  "TB-2002", "sell", 50, "LDLM", 42_00, "leo-ph-0002"),
    "leo-3":  ("leo",  "TB-2002", "buy", 20, "XNAM", 52_40, "leo-ph-0003"),
}

REQUESTS = [
    (0.0, "maya-1", True),
    (1.0, "leo-1", False),
    (2.5, "leo-2", False),
    (3.0, "maya-1", True),
    (4.0, "leo-3", True),
    (7.0, "leo-3", True),
    (9.0, "maya-1", False),
    (13.0, "leo-3", False),
]


def details(tap):
    _, account, side, qty, symbol, limit, _ = TAPS[tap]
    return f"{side} {qty} {symbol} @ {limit / 100:.2f}"


class Partition:

    def __init__(self):
        self.cash = {"TB-1001": 2_000_00, "TB-2002": 15_000_00}
        self.shares = {("TB-1001", "LDLM"): 40, ("TB-2002", "LDLM"): 200}
        self.next_id = 88201
        self.placed = {tap: 0 for tap in TAPS}

    def place(self, tap):
        _, account, side, qty, symbol, limit, _ = TAPS[tap]
        if side == "buy":
            cost = qty * limit
            if self.cash[account] < cost:
                return "rejected: insufficient buying power"
            self.cash[account] -= cost
        else:
            if self.shares[(account, symbol)] < qty:
                return "rejected: not enough shares"
            self.shares[(account, symbol)] -= qty
        self.placed[tap] += 1
        order_id = f"TB-{self.next_id}"
        self.next_id += 1
        return f"accepted {order_id}"


def run(version):
    p = Partition()
    per_server = [dict() for _ in range(SERVERS)]
    in_partition = {}
    recent = []
    app_shows = {}
    trace = []

    for i, (t, tap, reply_lost) in enumerate(REQUESTS):
        server = i % SERVERS
        account, key = TAPS[tap][1], TAPS[tap][6]

        if version == 1:
            answer, how = p.place(tap), "new"

        elif version == 2:
            match = next((a for (t0, acc, d, a) in recent
                          if acc == account and d == details(tap) and t - t0 <= WINDOW), None)
            if match:
                answer, how = match, "looks like a retry"
            else:
                answer, how = p.place(tap), "new"
                recent.append((t, account, details(tap), answer))

        elif version == 3:
            memory = per_server[server]
            if key in memory:
                answer, how = memory[key], "seen"
            else:
                answer, how = p.place(tap), "new"
                memory[key] = answer

        else:
            seen = in_partition.get((account, key))
            if seen and seen[0] != details(tap):
                answer, how = "rejected: client order ID already used for a different order", "reused"
            elif seen:
                answer, how = seen[1], "seen"
            else:
                answer, how = p.place(tap), "new"
                in_partition[(account, key)] = (details(tap), answer)

        if not reply_lost:
            app_shows[tap] = answer
        trace.append((t, tap, key, server, how, answer, reply_lost))

    extra = sum(max(0, n - 1) for n in p.placed.values())
    lost = sum(1 for n in p.placed.values() if n == 0)
    return sum(p.placed.values()), extra, lost, app_shows["maya-1"], trace, in_partition, p


if __name__ == "__main__":
    lost_replies = sum(1 for r in REQUESTS if r[2])
    print(f"8:51 on the train: {len(TAPS)} orders tapped, {len(REQUESTS)} requests sent, {lost_replies} replies lost")
    print()
    print(f"  {'version':<40}{'placed':>7}{'extra':>7}{'lost':>6}   maya's app shows")
    names = {1: "1. no key, the app retries",
             2: "2. same details within 5 s = retry",
             3: "3. client order ID, kept per server",
             4: "4. client order ID, kept in partition"}
    for v in (1, 2, 3, 4):
        placed, extra, lost, maya, _, _, _ = run(v)
        print(f"  {names[v]:<40}{placed:>7}{extra:>7}{lost:>6}   {maya}")
    print()

    *_, trace, memory, _ = run(4)
    print("version 4, request by request")
    for t, tap, key, server, how, answer, reply_lost in trace:
        who = TAPS[tap][0]
        note = "  (reply lost)" if reply_lost else ""
        print(f"  {t:4.1f} s  {who:<5}{details(tap):<22}{key:<14}server {server + 1}  {how:<5} -> {answer}{note}")
    print()

    tap = "maya-1"
    account, key = TAPS[tap][1], TAPS[tap][6]
    other = "buy 400 LDLM @ 41.20"
    seen = memory[(account, key)]
    answer = ("rejected: client order ID already used for a different order"
              if seen[0] != other else seen[1])
    print(f"same key, different order ({key}: {other})")
    print(f"  -> {answer}")
