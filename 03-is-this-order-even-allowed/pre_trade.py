QUOTES = {"LDLM": (4100, 4115), "KTWK": (1885, 1890), "XNAM": (5230, 5232)}
STATUS = {"LDLM": "trading", "KTWK": "halted", "XNAM": "trading"}
COLLAR_PCT = 5
MAX_ORDER_CENTS = 250_000_00
MARKET_GUARD_PCT = 5

ACCOUNTS = {
    "maya": {"type": "cash", "cash": 2_000_00, "reserved": 0, "holds": {"XNAM": 10}, "selling": {}},
    "leo": {"type": "margin", "cash": 15_000_00, "reserved": 0, "holds": {"LDLM": 200}, "selling": {}},
    "a customer": {"type": "cash", "cash": 30_000_00, "reserved": 0, "holds": {}, "selling": {}},
}

ORDERS = [
    ("app",     "maya",       "sell", 10,  "LDLM", "limit",  45_00,    "day"),
    ("website", "a customer", "buy",  5,   "LDLM", "limit",  4_120_00, "day"),
    ("app",     "leo",        "buy",  100, "KTWK", "market", None,     "day"),
    ("app",     "maya",       "buy",  40,  "LDLM", "limit",  41_20,    "day"),
    ("website", "a customer", "buy",  10,  "XNAM", "limit",  52_35,    "day"),
    ("support", "leo",        "buy",  20,  "LDLM", "market", None,     "good-till-cancelled"),
]
BAD = {1, 2, 3, 6}


def money(cents):
    return f"${cents // 100:,}.{cents % 100:02d}"


def pct_through(limit, ref):
    tenths = (abs(limit - ref) * 1000 * 2 + ref) // (ref * 2)
    return f"{tenths // 10:,}.{tenths % 10}%"


def describe(o):
    source, who, side, qty, symbol, kind, limit, tif = o
    price = f"limit {money(limit)}" if kind == "limit" else "market"
    return f"{source:<8} {who:<11} {side} {qty} {symbol}, {price}, {tif}"


def cost_of(o):
    _, _, side, qty, symbol, kind, limit, _ = o
    if kind == "limit":
        return qty * limit
    ask = QUOTES[symbol][1]
    return qty * (ask * (100 + MARKET_GUARD_PCT) // 100)


def check_shape(o, acct):
    _, _, side, qty, _, kind, limit, _ = o
    if side not in ("buy", "sell") or qty <= 0:
        return "shape: side must be buy or sell, quantity above zero"
    if kind == "limit" and (limit is None or limit <= 0):
        return "shape: a limit order needs a price above zero"
    return None


def check_order_type(o, acct):
    kind, tif = o[5], o[7]
    if kind == "market" and tif != "day":
        return "order type: market orders are day orders only"
    return None


def check_symbol_status(o, acct):
    symbol = o[4]
    if STATUS.get(symbol) != "trading":
        return f"symbol status: {symbol} is {STATUS.get(symbol, 'unknown')}; not queued, place it again when it reopens"
    return None


def check_price_collar(o, acct):
    _, _, side, _, symbol, kind, limit, _ = o
    if kind != "limit":
        return None
    bid, ask = QUOTES[symbol]
    if side == "buy" and limit * 100 > ask * (100 + COLLAR_PCT):
        return f"price collar: {money(limit)} is {pct_through(limit, ask)} above the {money(ask)} ask"
    if side == "sell" and limit * 100 < bid * (100 - COLLAR_PCT):
        return f"price collar: {money(limit)} is {pct_through(limit, bid)} below the {money(bid)} bid"
    return None


def check_size(o, acct):
    if cost_of(o) > MAX_ORDER_CENTS:
        return f"size: {money(cost_of(o))} is over the {money(MAX_ORDER_CENTS)} limit for one order"
    return None


def check_holdings(o, acct):
    _, _, side, qty, symbol, _, _, _ = o
    if side != "sell":
        return None
    free = acct["holds"].get(symbol, 0) - acct["selling"].get(symbol, 0)
    if qty > free:
        return f"holdings: owns {acct['holds'].get(symbol, 0)} {symbol}, {acct['selling'].get(symbol, 0)} already promised to open sells"
    acct["selling"][symbol] = acct["selling"].get(symbol, 0) + qty
    return None


def check_buying_power(o, acct):
    if o[2] != "buy":
        return None
    cost = cost_of(o)
    if acct["cash"] - acct["reserved"] < cost:
        return f"buying power: needs {money(cost)}, {money(acct['cash'] - acct['reserved'])} available"
    acct["reserved"] += cost
    return None


PIPELINE = [check_shape, check_order_type, check_symbol_status, check_price_collar, check_size,
            check_holdings, check_buying_power]


def fresh_accounts():
    return {k: {**v, "holds": dict(v["holds"]), "selling": dict(v["selling"])} for k, v in ACCOUNTS.items()}


CLIENT_CHECKS = {
    "app": [check_shape, check_order_type, check_price_collar],
    "website": [check_shape],
    "support": [],
}


def scattered(orders):
    accounts = fresh_accounts()
    results = []
    for o in orders:
        acct = accounts[o[1]]
        reason = next((r for r in (c(o, acct) for c in CLIENT_CHECKS[o[0]]) if r), None)
        if reason is None:
            reason = check_buying_power(o, acct)
        if reason:
            results.append("rejected, " + reason)
        elif STATUS[o[4]] == "halted":
            results.append(f"accepted; the exchange gateway holds it until {o[4]} reopens")
        else:
            results.append("accepted")
    return results


def one_pipeline(orders):
    accounts = fresh_accounts()
    results = []
    for o in orders:
        acct = accounts[o[1]]
        reason = next((r for r in (check(o, acct) for check in PIPELINE) if r), None)
        results.append("rejected, " + reason if reason else "accepted")
    return results


if __name__ == "__main__":
    print("Six orders before the open, from the app, the website and the support desk. KTWK halted since 8:50.")
    print()
    before, after = scattered(ORDERS), one_pipeline(ORDERS)
    for i, o in enumerate(ORDERS, 1):
        print(f"{i}. {describe(o)}" + ("   <- should never reach the market" if i in BAD else ""))
        print(f"     scattered checks: {before[i - 1]}")
        print(f"     one pipeline:     {after[i - 1]}")
    print()
    for label, results in (("scattered checks", before), ("one pipeline", after)):
        bad_through = sum(1 for i, r in enumerate(results, 1) if i in BAD and r.startswith("accepted"))
        good_ok = sum(1 for i, r in enumerate(results, 1) if i not in BAD and r.startswith("accepted"))
        print(f"{label + ':':<18} bad orders let through {bad_through} of {len(BAD)}, "
              f"good orders accepted {good_ok} of {len(ORDERS) - len(BAD)}")
    print("pipeline order: " + " -> ".join(c.__name__.removeprefix("check_").replace("_", " ") for c in PIPELINE))
