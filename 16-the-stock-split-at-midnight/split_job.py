import copy

ACTION = {"id": "CA-0311", "isin": "CA0000LDLM07", "ratio": 2, "effective": "Monday open"}

INSTRUMENTS = {
    "INS-0417": {"name": "Ladle & Loom", "ticker": "LDLM", "exchange": "main board", "isin": "CA0000LDLM07"},
    "INS-2290": {"name": "Lode Lime Mining", "ticker": "LDLM", "exchange": "venture board", "isin": "CA0000LLMX03"},
}


def start_book():
    return {
        "positions": {
            "TB-1001": {"instrument": "INS-0417", "lots": [[40, 1_648_00], [40, 1_648_00], [25, 1_026_25], [15, 618_00], [24, 984_00], [20, 940_00]]},
            "TB-2002": {"instrument": "INS-0417", "lots": [[1_000, 38_750_00]]},
            "TB-3001": {"instrument": "INS-0417", "lots": [[15, 660_00]]},
            "TB-5150": {"instrument": "INS-2290", "lots": [[500, 420_00]]},
        },
        "orders": {"TB-2002": [{"side": "buy", "qty": 100, "limit": 38_00, "tif": "good-till-cancelled"}]},
        "ledger": [],
        "applied": set(),
    }


class Crash(Exception):
    pass


def money(cents):
    sign = "-" if cents < 0 else ""
    cents = abs(cents)
    return f"{sign}${cents // 100:,}.{cents % 100:02d}"


def per_share(total_cents, qty):
    ten_thousandths = (2 * total_cents * 100 + qty) // (2 * qty)
    return f"${ten_thousandths // 10000}.{ten_thousandths % 10000:04d}"


def shares(lots):
    return sum(q for q, _ in lots)


def cost(lots):
    return sum(c for _, c in lots)


def naive_job(book, crash_after=None):
    done = 0
    for account, pos in book["positions"].items():
        ticker = INSTRUMENTS[pos["instrument"]]["ticker"]
        if ticker != "LDLM":
            continue
        new_lots = []
        for qty, total in pos["lots"]:
            price = total // qty
            price = price // ACTION["ratio"]
            new_lots.append([qty * ACTION["ratio"], price * qty * ACTION["ratio"]])
        pos["lots"] = new_lots
        for order in book["orders"].get(account, []):
            order["qty"] *= ACTION["ratio"]
            order["limit"] //= ACTION["ratio"]
        done += 1
        if crash_after is not None and done == crash_after:
            raise Crash()


def idempotent_job(book, crash_after=None):
    instrument = next(i for i, ref in INSTRUMENTS.items() if ref["isin"] == ACTION["isin"])
    done, skipped, applied = 0, 0, 0
    for account, pos in book["positions"].items():
        if pos["instrument"] != instrument:
            continue
        if (ACTION["id"], account) in book["applied"]:
            skipped += 1
            continue
        before = shares(pos["lots"])
        pos["lots"] = [[q * ACTION["ratio"], c] for q, c in pos["lots"]]
        for order in book["orders"].get(account, []):
            order["qty"] *= ACTION["ratio"]
            order["limit"] //= ACTION["ratio"]
        book["ledger"].append((account, ACTION["effective"], shares(pos["lots"]) - before, f"split {ACTION['id']}"))
        book["applied"].add((ACTION["id"], account))
        done += 1
        applied += 1
        if crash_after is not None and done == crash_after:
            raise Crash()
    return applied, skipped


def run(job, label):
    book = start_book()
    before = copy.deepcopy(book["positions"])
    try:
        job(book, crash_after=2)
    except Crash:
        pass
    result = job(book)
    print(label)
    for account, pos in book["positions"].items():
        old = before[account]["lots"]
        ref = INSTRUMENTS[pos["instrument"]]
        note = f"   <- a different company ({ref['name']})" if pos["instrument"] != "INS-0417" else ""
        print(f"  {account}  {ref['ticker']}  {shares(old):>4} -> {shares(pos['lots']):>4} shares"
              f"   cost {money(cost(old))} -> {money(cost(pos['lots']))}{note}")
    order = book["orders"]["TB-2002"][0]
    print(f"  leo's {order['tif']} buy: 100 @ {money(38_00)} -> {order['qty']} @ {money(order['limit'])}")
    return book, result


if __name__ == "__main__":
    ref = INSTRUMENTS["INS-0417"]
    print(f"corporate action {ACTION['id']}: {ref['name']} splits {ACTION['ratio']}-for-1, effective at Monday's open")
    print(f"  the file names ISIN {ACTION['isin']} -> instrument INS-0417 ({ref['ticker']}, {ref['exchange']})")
    print()
    run(naive_job, "naive job: match on ticker, halve price per share, crash after 2 accounts, rerun from the start")
    print()
    book, (applied, skipped) = run(idempotent_job,
                                   "idempotent job: match on instrument ID, keep total cost, mark each account, same crash and rerun")
    print(f"  the rerun: {skipped} accounts skipped (already applied), {applied} applied")
    print()

    lots = book["positions"]["TB-1001"]["lots"]
    change = sum(n for acct, _, n, _ in book["ledger"] if acct == "TB-1001")
    print("maya's LDLM by date (the split is a dated entry, not an edit)")
    print(f"  Friday close:  {shares(lots) - change:>3} shares, cost {money(cost(lots))}, "
          f"{per_share(cost(lots), shares(lots) - change)} a share")
    print(f"  Monday open:   {shares(lots):>3} shares, cost {money(cost(lots))}, "
          f"{per_share(cost(lots), shares(lots))} a share")
    print("  lots: " + ", ".join(f"{q} @ {per_share(c, q)}" for q, c in lots))
