RATE_SCALE = 1_000_000
ORDERS = 60
STATEMENT_RATE = 1_391_200


class Lcg:

    def __init__(self, seed):
        self.state = seed

    def next(self, n):
        self.state = (self.state * 1664525 + 1013904223) % 2**32
        return (self.state >> 8) % n


def money(cents, currency):
    sign = "-" if cents < 0 else ""
    return f"{sign}{abs(cents) / 100:,.2f} {currency}"


def half_up(numerator, denominator):
    return (2 * numerator + denominator) // (2 * denominator)


def make_orders():
    rng = Lcg(2002)
    orders = []
    for i in range(ORDERS):
        day = 1 + i * 3 // 2
        rate = 1_362_000 + rng.next(24_001)
        qty = 5 + rng.next(46)
        price = 27_10 + rng.next(3_01)
        parts = 1 + rng.next(3)
        fills = [qty // parts] * (parts - 1) + [qty - (qty // parts) * (parts - 1)]
        orders.append({"day": day, "rate": rate, "fills": [(q, price) for q in fills]})
    return orders


def usd_cents(order):
    return sum(q * p for q, p in order["fills"])


def float_charges(orders):
    charges = []
    for order in orders:
        rate = order["rate"] / RATE_SCALE
        for qty, price in order["fills"]:
            charges.append(int(qty * (price / 100) * rate * 100 + 0.5) / 100)
    return charges


def pay_from_exact_deposit(charges):
    balance, refused = 0.0, 0
    for charge in charges:
        balance += charge
    for charge in reversed(charges):
        if balance < charge:
            refused += 1
        balance -= charge
    return refused, balance == 0


def integers_per_order(orders):
    return sum(half_up(usd_cents(o) * o["rate"], RATE_SCALE) for o in orders)


def integers_per_fill(orders):
    return sum(half_up(q * p * o["rate"], RATE_SCALE) for o in orders for q, p in o["fills"])


def statement_with_todays_rate(orders, upto_day):
    usd = sum(usd_cents(o) for o in orders if o["day"] <= upto_day)
    return half_up(usd * STATEMENT_RATE, RATE_SCALE)


def post_conversion(ledger, order, number):
    usd = usd_cents(order)
    cad = half_up(usd * order["rate"], RATE_SCALE)
    ledger.append({
        "id": f"FX-{number:03d}", "day": order["day"], "rate": order["rate"], "rate_source": "desk 16:00 fix",
        "rounding": "half up, once per order",
        "entries": [
            ("customer:TB-2002", "CAD", -cad),
            ("firm:fx", "CAD", cad),
            ("firm:fx", "USD", -usd),
            ("customer:TB-2002", "USD", usd),
        ],
    })
    return cad


def totals(ledger, currency, account=None):
    return sum(amount for tx in ledger for acct, cur, amount in tx["entries"]
               if cur == currency and (account is None or acct == account))


def unbalanced(ledger):
    return sum(1 for tx in ledger for currency in ("CAD", "USD")
               if sum(a for _, cur, a in tx["entries"] if cur == currency) != 0)


if __name__ == "__main__":
    orders = make_orders()
    fills = sum(len(o["fills"]) for o in orders)
    usd_total = sum(usd_cents(o) for o in orders)
    print(f"leo's account TB-2002: {ORDERS} buys of XNAM.U in US dollars, {fills} fills, paid for from Canadian dollars")
    print(f"  shares cost {money(usd_total, 'USD')}\n")

    truth = integers_per_order(orders)
    print("1. amounts as floating-point dollars")
    charges = float_charges(orders)
    refused, exactly_zero = pay_from_exact_deposit(charges)
    print(f"  leo deposits exactly what the {fills} fills cost, then pays for each one")
    print(f"  payments refused for not enough money: {refused}")
    print(f"  balance at the end is exactly zero: {'yes' if exactly_zero else 'no'}\n")

    print("2. whole cents, rounded on every fill, with the rate looked up when the statement prints")
    per_fill = integers_per_fill(orders)
    print(f"  charged, rounding each of {fills} fills   {money(per_fill, 'CAD'):>16}")
    print(f"  charged, rounding each of {ORDERS} orders   {money(truth, 'CAD'):>17}   differs by {money(per_fill - truth, 'CAD')}")
    january = [o for o in orders if o["day"] <= 31]
    as_charged = integers_per_order(january)
    reprinted = statement_with_todays_rate(orders, 31)
    print(f"  January, as charged   {money(as_charged, 'CAD'):>18}")
    print(f"  January, reprinted    {money(reprinted, 'CAD'):>18}   moved {money(reprinted - as_charged, 'CAD')} with today's rate\n")

    print("3. a currency on every entry, four entries per conversion, the rate stored with it")
    ledger = []
    for number, order in enumerate(orders, 1):
        post_conversion(ledger, order, number)
    first = ledger[0]
    print(f"  {first['id']}  day {first['day']}  rate {first['rate'] / RATE_SCALE:.6f} ({first['rate_source']})  rounding: {first['rounding']}")
    for account, currency, amount in first["entries"]:
        print(f"      {account:<18} {money(amount, currency):>16}")
    print(f"  charged to leo        {money(-totals(ledger, 'CAD', 'customer:TB-2002'), 'CAD'):>18}")
    print(f"  all CAD entries add to {money(totals(ledger, 'CAD'), 'CAD')}; all USD entries add to {money(totals(ledger, 'USD'), 'USD')}")
    print(f"  conversions that don't balance in a currency: {unbalanced(ledger)} of {len(ledger)}")
    stored = -sum(a for tx in ledger if tx["day"] <= 31 for acct, cur, a in tx["entries"]
                  if cur == "CAD" and acct == "customer:TB-2002")
    print(f"  January, reprinted    {money(stored, 'CAD'):>18}   the same as charged, from the stored rates")
    print(f"  the firm's side: holds {money(totals(ledger, 'CAD', 'firm:fx'), 'CAD')}, owes {money(-totals(ledger, 'USD', 'firm:fx'), 'USD')}")
