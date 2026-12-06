LIVE_QUOTES = {"KTWK": 23_80}
LATER_QUOTES = {"KTWK": 24_10}

COMMANDS = [
    {"t": "11:46:58.120", "type": "order", "order": "O-7101", "acct": "TB-2002", "side": "buy",  "qty": 50,  "symbol": "XNAM", "limit": 52_45},
    {"t": "11:46:58.410", "type": "order", "order": "O-7102", "acct": "TB-1001", "side": "sell", "qty": 5,   "symbol": "XNAM", "limit": 52_45},
    {"t": "11:46:58.902", "type": "fill",  "order": "O-7101", "qty": 50, "price": 52_41},
    {"t": "11:46:59.315", "type": "order", "order": "O-7103", "acct": "TB-2002", "side": "buy",  "qty": 100, "symbol": "KTWK", "limit": None},
    {"t": "11:46:59.870", "type": "order", "order": "O-7104", "acct": "TB-2002", "side": "buy",  "qty": 20,  "symbol": "LDLM", "limit": 41_50},
    {"t": "11:47:00.240", "type": "order", "order": "O-7105", "acct": "TB-1001", "side": "sell", "qty": 5,   "symbol": "XNAM", "limit": 52_50},
]
LATE_FILL = {"t": "11:47:52.004", "type": "fill", "order": "O-7104", "qty": 20, "price": 41_45}
NAMES = {"TB-2002": "leo", "TB-1001": "maya"}


def money(cents):
    return ("-" if cents < 0 else "") + f"${abs(cents) // 100:,}.{abs(cents) % 100:02d}"


def fnv1a(text):
    h = 0x811C9DC5
    for byte in text.encode():
        h = ((h ^ byte) * 0x01000193) & 0xFFFFFFFF
    return f"{h:08x}"


class State:

    def __init__(self):
        self.accounts = {a: {"paid": 0, "held_cash": 0, "held_shares": {}} for a in sorted(NAMES)}
        self.orders = {}

    def fingerprint(self):
        parts = []
        for a, s in sorted(self.accounts.items()):
            shares = ",".join(f"{k}={v}" for k, v in sorted(s["held_shares"].items()) if v)
            parts.append(f"{a}:{s['paid']}:{s['held_cash']}:{shares}")
        for o, s in sorted(self.orders.items()):
            parts.append(f"{o}:{s['status']}:{s['filled']}:{s['hold']}")
        return fnv1a("|".join(parts))

    def copy(self):
        c = State()
        c.accounts = {a: {"paid": s["paid"], "held_cash": s["held_cash"], "held_shares": dict(s["held_shares"])}
                      for a, s in self.accounts.items()}
        c.orders = {o: dict(s) for o, s in self.orders.items()}
        return c


def decide(cmd, quotes):
    event = dict(cmd)
    if cmd["type"] == "order" and cmd["side"] == "buy":
        price = cmd["limit"] if cmd["limit"] is not None else quotes[cmd["symbol"]] * 105 // 100
        event["hold"] = cmd["qty"] * price
    elif cmd["type"] == "order":
        event["hold"] = cmd["qty"]
    return event


def apply(state, event, quotes=None):
    if event["type"] == "order":
        hold = event["hold"]
        if quotes is not None and event["side"] == "buy" and event["limit"] is None:
            hold = event["qty"] * quotes[event["symbol"]] * 105 // 100
        acct = state.accounts[event["acct"]]
        if event["side"] == "buy":
            acct["held_cash"] += hold
        else:
            acct["held_shares"][event["symbol"]] = acct["held_shares"].get(event["symbol"], 0) + hold
        state.orders[event["order"]] = {"acct": event["acct"], "status": "accepted", "filled": 0, "hold": hold}
    else:
        order = state.orders.get(event["order"])
        if order is None:
            return f"fill for {event['order']}: unknown order"
        acct = state.accounts[order["acct"]]
        acct["held_cash"] -= order["hold"]
        acct["paid"] += event["qty"] * event["price"]
        order["filled"] += event["qty"]
        order["status"] = "filled"
        return f"fill for {event['order']}: applied, {NAMES[order['acct']]}'s cash on hold {money(acct['held_cash'])}"


def describe(event):
    if event["type"] == "fill":
        return f"{event['order']} fill {event['qty']} at {money(event['price'])}"
    who = NAMES[event["acct"]]
    price = f"limit {money(event['limit'])}" if event["limit"] is not None else "at market"
    held = f"hold {event['hold']} {event['symbol']}" if event["side"] == "sell" else f"hold {money(event['hold'])}"
    return f"{event['order']} {who:<4} {event['side']:<4} {event['qty']} {event['symbol']} {price}, {held}"


def write_behind(save_every, restart_after):
    live, database, saved = State(), State(), 0
    acked = []
    for i, cmd in enumerate(COMMANDS[:restart_after], start=1):
        event = decide(cmd, LIVE_QUOTES)
        apply(live, event)
        if event["type"] == "order":
            acked.append(event["order"])
        if i % save_every == 0:
            database, saved = live.copy(), i
    after = database
    lost = [o for o in acked if o not in after.orders]
    return acked, saved, lost, live, after


def journal_first(restart_after):
    live, journal, acked = State(), [], []
    for seq, cmd in enumerate(COMMANDS[:restart_after], start=1):
        event = decide(cmd, LIVE_QUOTES)
        event["seq"] = seq
        journal.append(event)
        apply(live, event)
        if event["type"] == "order":
            acked.append(event["order"])
    return live, journal, acked


def replay(journal, quotes=None):
    state = State()
    for event in journal:
        apply(state, event, quotes)
    return state


def slow_path(journal):
    database = {}
    for event in journal[:4]:
        database[event["seq"]] = event
    saved_offset = 4
    database[journal[4]["seq"]] = journal[4]
    skipped = 0
    for event in journal[saved_offset:]:
        if event["seq"] in database:
            skipped += 1
            continue
        database[event["seq"]] = event
    return saved_offset, len(database), skipped


if __name__ == "__main__":
    print("partition 17, six events, then a restart at 11:47:00.300")
    live, journal, _ = journal_first(len(COMMANDS))
    for event in journal:
        print(f"  {event['seq']} {event['t']}  {describe(event)}")
    print()

    acked, saved, lost, live1, after = write_behind(save_every=4, restart_after=6)
    leo, maya = after.accounts["TB-2002"], after.accounts["TB-1001"]
    print("ack first, save to the database every 4 events")
    print(f"  orders acked {len(acked)}, events saved {saved}, lost after the restart: {', '.join(lost)}")
    print(f"  leo's cash on hold {money(leo['held_cash'])} (should be {money(live1.accounts['TB-2002']['held_cash'])}),"
          f" maya's XNAM on hold {maya['held_shares'].get('XNAM', 0)} (should be {live1.accounts['TB-1001']['held_shares']['XNAM']})")
    print(f"  11:47:52 {apply(after, LATE_FILL)}")
    acked, saved, lost, _, _ = write_behind(save_every=2, restart_after=5)
    print("ack first, save every 2 events (the first fix), a restart after event 5")
    print(f"  orders acked {len(acked)}, events saved {saved}, lost after the restart: {', '.join(lost)}")
    print()

    live, journal, acked = journal_first(len(COMMANDS))
    rebuilt = replay(journal)
    print("journal first: append, then ack")
    print(f"  orders acked {len(acked)}, events in the journal {len(journal)}, lost: none")
    same = "same" if rebuilt.fingerprint() == live.fingerprint() else "different"
    print(f"  state before the restart {live.fingerprint()}, after replay {rebuilt.fingerprint()}: {same}")
    print(f"  11:47:52 {apply(rebuilt, LATE_FILL)}")
    print()

    wrong = replay(journal, LATER_QUOTES)
    same = "same" if wrong.fingerprint() == live.fingerprint() else "different"
    print("a replay at 11:52 that asks the market again (KTWK is now $24.10)")
    print(f"  O-7103's hold: {money(wrong.orders['O-7103']['hold'])} instead of {money(live.orders['O-7103']['hold'])}")
    print(f"  state {wrong.fingerprint()} vs {live.fingerprint()}: {same}")
    print()

    offset, rows, skipped = slow_path(journal)
    print("the slow path: the database writer reads the journal from its own offset")
    print(f"  offset {offset} saved, event 5 written, restarted before saving offset 5")
    print(f"  read again from {offset + 1}: {skipped} already written (skipped by seq), rows {rows}, none written twice")
