CUT = 40_000
FIRST, EVERY = -20_002, 15
LOCAL_MS = 2
ROUND_TRIP_B_MS = 1
BACKUP_STARTS = 0
LAG_NORMAL, LAG_BUSY = 40, 1_800


def orders():
    t, n = FIRST, 0
    while t < CUT:
        n += 1
        yield n, t
        t += EVERY


def lag(t):
    return LAG_BUSY if t >= BACKUP_STARTS else LAG_NORMAL


def ms(value):
    return f"{value:,.1f} ms"


def replicate(mode):
    acked = in_b = missing = missing_filled = in_flight = 0
    for n, t in orders():
        if mode == "async":
            ack_at = t + LOCAL_MS
            reaches_b = ack_at + lag(t)
        else:
            reaches_b = t + LOCAL_MS + ROUND_TRIP_B_MS
            ack_at = reaches_b
        if ack_at > CUT:
            in_flight += 1
            continue
        acked += 1
        if reaches_b <= CUT:
            in_b += 1
        else:
            missing += 1
            if n % 3 == 0:
                missing_filled += 1
    return acked, in_b, missing, missing_filled, in_flight


def report(title, mode):
    acked, in_b, missing, filled, in_flight = replicate(mode)
    print(title)
    print(f"  acknowledged to customers before the cut:  {acked:>5,}")
    print(f"  in DC B's journal when it took over:       {in_b:>5,}")
    print(f"  acknowledged but missing in DC B:          {missing:>5,}   filled at an exchange: {filled}")
    print(f"  in flight at the cut, never acknowledged:  {in_flight:>5,}")


def placement():
    print("where accounts live: 64 partitions, DC A fails")
    layouts = {
        "all active in DC A": ["A"] * 64,
        "half active in each": ["A", "B"] * 32,
    }
    for name, homes in layouts.items():
        moving = homes.count("A")
        print(f"  {name:<22} {moving} of 64 partitions fail over; {moving * 100 // 64}% of accounts wait")


class Gateway:

    def __init__(self, epoch):
        self.epoch = epoch

    def send(self, sender, epoch, order):
        if epoch < self.epoch:
            return f"{sender} epoch {epoch}: {order} refused (current epoch {self.epoch})"
        return f"{sender} epoch {epoch}: {order} sent"


def fencing():
    print("15:10, DC A gets power back and its order manager restarts")
    gateway = Gateway(epoch=8)
    print("  " + gateway.send("DC B", 8, "new order for TB-1001"))
    print("  " + gateway.send("DC A", 7, "resend of an order it still thinks is open"))
    print("  DC A rejoins as the passive copy and catches up from DC B")


if __name__ == "__main__":
    print("DC A loses power at 11:00:40.000; one order every 15 ms; every 3rd one fills at once\n")
    report("async copy to DC B (40 ms behind, 1.8 s behind during the backup job)", "async")
    print()
    report("sync copy to DC B (acknowledge after DC B has it)", "sync")
    print(f"  added to every acknowledgement:            {ms(ROUND_TRIP_B_MS)} of a 100 ms budget\n")
    placement()
    print()
    fencing()
