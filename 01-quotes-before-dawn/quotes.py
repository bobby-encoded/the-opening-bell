SYMBOLS = ["LDLM", "KTWK", "XNAM"]
MESSAGES = 2_000
SECONDS_PER_MESSAGE = 6
LOST = 600
DUPLICATE = 1_200
SNAPSHOT_DELAY = 4
COLLAR_PCT = 5


def money(cents):
    return f"${cents // 100}.{cents % 100:02d}"


def clock(seq):
    t = 6 * 3600 + seq * SECONDS_PER_MESSAGE
    return f"{t // 3600}:{t % 3600 // 60:02d}:{t % 60:02d}"


def opening_books():
    return {
        "LDLM": {"bid": {3800: 500}, "ask": {3810: 400}},
        "KTWK": {"bid": {1885: 300}, "ask": {1890: 300}},
        "XNAM": {"bid": {5230: 900}, "ask": {5232: 800}},
    }


def copy_books(books):
    return {s: {side: dict(levels) for side, levels in b.items()} for s, b in books.items()}


def best(book, side):
    levels = book[side]
    return (max(levels) if side == "bid" else min(levels)) if levels else None


def apply(books, msg):
    _, symbol, side, price, qty = msg
    if qty == 0:
        books[symbol][side].pop(price, None)
    else:
        books[symbol][side][price] = qty


def make_feed():
    scripted = {
        600: ("LDLM", "ask", 3810, 0),
        601: ("LDLM", "ask", 4115, 500),
        602: ("LDLM", "bid", 3800, 0),
        603: ("LDLM", "bid", 4100, 600),
    }
    books = opening_books()
    history = {}
    feed = []
    x = 20250801
    for seq in range(1, MESSAGES + 1):
        if seq in scripted:
            body = scripted[seq]
        else:
            x = (x * 1103515245 + 12345) % 2**31
            symbol = SYMBOLS[x % 3]
            side = "bid" if (x >> 8) % 2 == 0 else "ask"
            qty = 100 + (x >> 16) % 20 * 100
            body = (symbol, side, best(books[symbol], side), qty)
        msg = (seq,) + body
        apply(books, msg)
        history[seq] = copy_books(books)
        feed.append(msg)
        if seq == DUPLICATE:
            feed.append(msg)
    return feed, books, history


def apply_everything(feed):
    books = opening_books()
    for msg in feed:
        if msg[0] == LOST:
            continue
        apply(books, msg)
    return books


def apply_with_recovery(feed, history):
    books = opening_books()
    expected = 1
    stale, buffered, events = False, [], []
    stale_since = snapshot_due = None
    for msg in feed:
        seq = msg[0]
        if seq == LOST:
            continue
        if stale:
            buffered.append(msg)
            if seq == snapshot_due:
                as_of = seq - 1
                books = copy_books(history[as_of])
                replay = [m for m in buffered if m[0] > as_of]
                for m in replay:
                    apply(books, m)
                events.append(f"  {clock(seq)}  snapshot as of message {as_of:,} arrives; "
                              f"{len(replay)} buffered message replayed after it; channel live again")
                events.append(f"  stale for {(seq - stale_since) * SECONDS_PER_MESSAGE} seconds: "
                              f"quotes shown as stale, market orders paused")
                stale, buffered, expected = False, [], seq + 1
            continue
        if seq < expected:
            events.append(f"  {clock(seq)}  message {seq:,} arrived twice; the second copy is ignored")
            continue
        if seq > expected:
            events.append(f"  {clock(seq)}  expected message {expected:,}, got {seq:,}: gap, channel marked stale")
            stale, stale_since, snapshot_due = True, seq, seq + SNAPSHOT_DELAY
            buffered.append(msg)
            continue
        apply(books, msg)
        expected = seq + 1
    return books, events


def show(books, truth):
    for s in SYMBOLS:
        b = books[s]
        bid, ask = best(b, "bid"), best(b, "ask")
        flag = "   <- crossed: the bid is above the ask" if bid > ask else ""
        line = f"  {s}  bid {money(bid)} x {b['bid'][bid]:<5}  ask {money(ask)} x {b['ask'][ask]:<5}{flag}"
        print(line.rstrip())
    matching = sum(1 for s in SYMBOLS if books[s] == truth[s])
    return matching


def collar_check(books, limit):
    ask = best(books["LDLM"], "ask")
    tenths = ((limit - ask) * 1000 * 2 + ask) // (ask * 2)
    verdict = "rejected, too far from the market" if tenths > COLLAR_PCT * 10 else "accepted"
    return f"{verdict} ({tenths // 10}.{tenths % 10}% above the ${ask // 100}.{ask % 100:02d} ask)"


if __name__ == "__main__":
    feed, truth, history = make_feed()
    print(f"A toy feed for {len(SYMBOLS)} symbols: {MESSAGES:,} messages from {clock(0)[:-3]} to {clock(MESSAGES)[:-3]}, "
          f"one every {SECONDS_PER_MESSAGE} seconds")
    print(f"Message {LOST} ({clock(LOST)}) is lost on the way. It removed LDLM's $38.10 ask when the results came out.")
    print()

    print("1. apply every message that arrives")
    books = apply_everything(feed)
    n = show(books, truth)
    print(f"  books that match the exchange at {clock(MESSAGES)}: {n} of {len(SYMBOLS)}, and no alert fired")
    print(f"  maya's buy 40 LDLM at $41.20, {COLLAR_PCT}% price check: {collar_check(books, 4120)}")
    print()

    print("2. check sequence numbers, recover from a snapshot")
    books, events = apply_with_recovery(feed, history)
    for e in events:
        print(e)
    n = show(books, truth)
    print(f"  books that match the exchange at {clock(MESSAGES)}: {n} of {len(SYMBOLS)}")
    print(f"  maya's buy 40 LDLM at $41.20, {COLLAR_PCT}% price check: {collar_check(books, 4120)}")
