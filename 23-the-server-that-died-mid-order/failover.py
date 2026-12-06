IN_FLIGHT = [
    ("p17-88406", "TB-2002", "buy", 300, "KTWK"),
    ("p17-88407", "TB-3141", "buy", 50, "XNAM"),
    ("p17-88408", "TB-2718", "sell", 20, "LDLM"),
    ("p17-88409", "TB-1717", "buy", 100, "LDLM"),
    ("p17-88410", "TB-4401", "buy", 10, "XNAM"),
    ("p17-88411", "TB-5150", "sell", 80, "KTWK"),
    ("p17-88412", "TB-6262", "buy", 25, "LDLM"),
]
REACHED_EXCHANGE = 4

OUTCOME = {"TB-2002": ("filled", 1.0), "TB-3141": ("filled", 1.0),
           "TB-2718": ("partly filled", 0.5), "TB-1717": ("open", 0.0),
           "TB-4401": ("filled", 1.0), "TB-5150": ("open", 0.0), "TB-6262": ("filled", 1.0)}


class ExchangeGateway:

    def __init__(self, check_epoch):
        self.check_epoch = check_epoch
        self.highest_epoch = {}
        self.orders = {}
        self.refused = 0

    def register_leader(self, partition, epoch):
        self.highest_epoch[partition] = max(epoch, self.highest_epoch.get(partition, 0))

    def send(self, partition, epoch, order):
        cl_id, account, _, qty, symbol = order
        if self.check_epoch and epoch < self.highest_epoch.get(partition, 0):
            self.refused += 1
            return "refused: stale epoch"
        if cl_id in self.orders:
            return "refused: duplicate ID"
        status, share = OUTCOME[account]
        self.orders[cl_id] = (account, qty, symbol, status, int(qty * share))
        return "accepted"

    def status(self, cl_id):
        return self.orders.get(cl_id)

    def shares(self, account, symbol):
        return sum(o[4] for o in self.orders.values() if o[0] == account and o[2] == symbol)


def journal_after_crash(accepted, replica_lag, sync):
    replica_has = accepted if sync else accepted - replica_lag
    return replica_has, accepted - replica_has


def resend_everything():
    gw = ExchangeGateway(check_epoch=False)
    for order in IN_FLIGHT[:REACHED_EXCHANGE]:
        gw.send(17, 41, order)

    for i, (cl_id, account, side, qty, symbol) in enumerate(IN_FLIGHT):
        gw.send(17, 42, (f"p17-r{i + 1:05d}", account, side, qty, symbol))

    late = [gw.send(17, 41, order) for order in IN_FLIGHT[REACHED_EXCHANGE:]]
    return gw, late.count("accepted")


def fence_then_ask():
    gw = ExchangeGateway(check_epoch=True)
    for order in IN_FLIGHT[:REACHED_EXCHANGE]:
        gw.send(17, 41, order)

    gw.register_leader(17, 42)

    known, missing = [], []
    for order in IN_FLIGHT:
        (known if gw.status(order[0]) else missing).append(order)

    resent = [gw.send(17, 42, order) for order in missing]

    late = [gw.send(17, 41, order) for order in IN_FLIGHT[REACHED_EXCHANGE:]]
    return gw, known, resent.count("accepted"), late.count("accepted")


def describe(gw, ids):
    counts = {}
    for cl_id in ids:
        status = gw.status(cl_id)[3]
        counts[status] = counts.get(status, 0) + 1
    return ", ".join(f"{n} {s}" for s, n in counts.items())


if __name__ == "__main__":
    print("part 1: 120 orders accepted on partition 17, then the leader dies")
    has, lost = journal_after_crash(120, 3, sync=False)
    print(f"  async replica, 3 behind:      replica has {has}, accepted orders lost: {lost}")
    has, lost = journal_after_crash(120, 3, sync=True)
    print(f"  ack after the replica writes: replica has {has}, accepted orders lost: {lost}")
    print()

    n = len(IN_FLIGHT)
    print(f"part 2: {n} orders on their way to the exchange when the leader died")
    gw, late = resend_everything()
    print("  resend everything, no fencing:")
    print(f"    orders at the exchange:     {len(gw.orders)} for {n} the customers sent ({len(gw.orders) - n} duplicates)")
    print(f"    old leader's late sends:    {late} accepted")
    print(f"    leo's KTWK:                 {gw.shares('TB-2002', 'KTWK')} shares (he asked for 300)")

    gw, known, resent, late = fence_then_ask()
    print("  fence, then ask the exchange:")
    print(f"    asked about {n}:              {len(known)} known ({describe(gw, [o[0] for o in known])}), "
          f"{n - len(known)} never arrived")
    print(f"    resent under the same ID:   {resent}")
    print(f"    old leader's late sends:    {late} accepted, {gw.refused} refused (epoch 41 < 42)")
    print(f"    orders at the exchange:     {len(gw.orders)} for {n} the customers sent ({len(gw.orders) - n} duplicates)")
    print(f"    leo's KTWK:                 {gw.shares('TB-2002', 'KTWK')} shares")
