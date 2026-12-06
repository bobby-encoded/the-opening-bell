import queue
import threading

CASH = 2_000_00


def money(cents):
    return ("-" if cents < 0 else "") + f"${abs(cents) / 100:,.2f}"


def check_then_hold(costs):
    account = {"cash": CASH, "reserved": 0}
    barrier = threading.Barrier(len(costs))
    write_lock = threading.Lock()
    accepted = []

    def place(cost):
        available = account["cash"] - account["reserved"]
        barrier.wait()
        if available >= cost:
            with write_lock:
                account["reserved"] += cost
                accepted.append(cost)

    threads = [threading.Thread(target=place, args=(c,)) for c in costs]
    for t in threads:
        t.start()
    for t in threads:
        t.join()
    return len(accepted), account["cash"] - account["reserved"]


class AccountWriter:

    def __init__(self, cash):
        self.cash, self.reserved = cash, 0
        self.inbox = queue.Queue()
        threading.Thread(target=self._run, daemon=True).start()

    def submit(self, cost):
        reply = queue.Queue(maxsize=1)
        self.inbox.put((cost, reply))
        return reply.get()

    def _run(self):
        while True:
            cost, reply = self.inbox.get()
            if self.cash - self.reserved >= cost:
                self.reserved += cost
                reply.put("accepted")
            else:
                reply.put("rejected: insufficient buying power")


def one_writer(costs):
    writer = AccountWriter(CASH)
    results = [writer.submit(c) for c in costs]
    return results.count("accepted"), writer.cash - writer.reserved, results


if __name__ == "__main__":
    maya = [1_648_00, 1_000_00]

    n, left = check_then_hold(maya)
    print("maya's two orders, $2,000 in a cash account")
    print(f"  check, then hold:  {n} of 2 accepted, available after: {money(left)}")
    n, left, results = one_writer(maya)
    print(f"  one writer:        {n} of 2 accepted, available after: {money(left)}")
    print(f"                     the plan's order: {results[1]}")
    print()

    burst = [500_00] * 10
    n, left = check_then_hold(burst)
    print("ten $500 orders at the same moment")
    print(f"  check, then hold:  {n} of 10 accepted, available after: {money(left)}")
    n, left, _ = one_writer(burst)
    print(f"  one writer:        {n} of 10 accepted, available after: {money(left)}")
