JOURNAL = [
    {"seq": 1, "type": "fill", "side": "buy", "qty": 40, "price": 41_20},
    {"seq": 2, "type": "fill", "side": "buy", "qty": 40, "price": 41_20},
    {"seq": 3, "type": "fill", "side": "buy", "qty": 25, "price": 41_05},
    {"seq": 4, "type": "fill", "side": "buy", "qty": 15, "price": 41_20},
    {"seq": 5, "type": "fill", "side": "buy", "qty": 24, "price": 41_00},
    {"seq": 6, "type": "fill", "side": "buy", "qty": 20, "price": 47_00},
    {"seq": 7, "type": "split", "ratio": 2, "action": "CA-0311"},
    {"seq": 8, "type": "fill", "side": "sell", "qty": 48, "price": 22_50},
]
CLOSE_MARCH_31 = 22_10


class UnknownEvent(Exception):
    pass


def money(cents):
    sign = "-" if cents < 0 else ""
    cents = abs(cents)
    return f"{sign}${cents // 100:,}.{cents % 100:02d}"


def per_share(total_cents, qty):
    ten_thousandths = (2 * total_cents * 100 + qty) // (2 * qty)
    return f"${ten_thousandths // 10000}.{ten_thousandths % 10000:04d}"


def describe(e):
    if e["type"] == "fill":
        return f"fill    {e['side']:<4} {e['qty']} @ {money(e['price'])}"
    if e["type"] == "split":
        return f"split   {e['ratio']}-for-1 ({e['action']})"
    return e["type"]


def cost_table_v1(journal):
    qty, total, realized, skipped = 0, 0, 0, []
    for e in journal:
        if e["type"] == "fill" and e["side"] == "buy":
            qty, total = qty + e["qty"], total + e["qty"] * e["price"]
        elif e["type"] == "fill" and e["side"] == "sell":
            removed = total * e["qty"] // qty
            realized += e["qty"] * e["price"] - removed
            qty, total = qty - e["qty"], total - removed
        else:
            skipped.append(e)
    return qty, total, realized, skipped


def project(journal, method, upto=None, strict=True):
    lots, realized = [], 0
    for e in journal:
        if upto is not None and e["seq"] > upto:
            break
        if e["type"] == "fill" and e["side"] == "buy":
            if method == "average" and lots:
                lots[0] = [lots[0][0] + e["qty"], lots[0][1] + e["qty"] * e["price"]]
            else:
                lots.append([e["qty"], e["qty"] * e["price"]])
        elif e["type"] == "fill" and e["side"] == "sell":
            left = e["qty"]
            while left:
                q, c = lots[0]
                take = min(q, left)
                removed = c * take // q
                realized += take * e["price"] - removed
                lots[0] = [q - take, c - removed]
                if lots[0][0] == 0:
                    lots.pop(0)
                left -= take
        elif e["type"] == "split":
            lots = [[q * e["ratio"], c] for q, c in lots]
        elif strict:
            raise UnknownEvent(f"stopped at #{e['seq']}: unknown event type '{e['type']}'")
    return lots, realized


def totals(lots):
    return sum(q for q, _ in lots), sum(c for _, c in lots)


if __name__ == "__main__":
    print("maya's LDLM journal (TB-1001), as the account partition wrote it")
    for e in JOURNAL:
        print(f"  #{e['seq']}  {describe(e)}")
    print()

    qty_v1, total_v1, realized_v1, skipped = cost_table_v1(JOURNAL)
    shares_now = 280
    book_v1 = total_v1 * shares_now // qty_v1
    value = shares_now * CLOSE_MARCH_31
    print("statement v1: a cost table that skips events it doesn't know; shares from the positions service")
    print("  skipped: " + ", ".join(f"#{e['seq']} {e['type']}" for e in skipped))
    print(f"  LDLM  {shares_now} shares  average cost {per_share(total_v1, qty_v1)}  book cost {money(book_v1)}")
    print(f"  realized this year {money(realized_v1)}   market value at {money(CLOSE_MARCH_31)}: {money(value)}"
          f"   unrealized {money(value - book_v1)}")
    print()

    print("statement v2: one projection, rebuilt from the journal (#1 to #8)")
    for label, method in [("average cost (Canada)", "average"), ("FIFO lots (US)       ", "fifo")]:
        lots, realized = project(JOURNAL, method)
        qty, total = totals(lots)
        print(f"  {label}  {qty} shares  {per_share(total, qty)} a share  book cost {money(total)}"
              f"  realized {money(realized)}  unrealized {money(qty * CLOSE_MARCH_31 - total)}")
        if method == "fifo":
            print("    lots left: " + ", ".join(f"{q} @ {per_share(c, q)}" for q, c in lots))
    print()

    print("as of a date (replay up to that event, average cost)")
    for label, upto in [("end of February (#1-#6)", 6), ("end of March    (#1-#8)", 8)]:
        lots, _ = project(JOURNAL, "average", upto=upto)
        qty, total = totals(lots)
        print(f"  {label}:  {qty} shares, book cost {money(total)}, {per_share(total, qty)} a share")
    print()

    future = JOURNAL + [{"seq": 9, "type": "spinoff"}]
    try:
        project(future, "average")
    except UnknownEvent as err:
        print("a projection that meets an event type it doesn't know stops and says so")
        print(f"  {err} (teach the projection, then rebuild from #1)")
