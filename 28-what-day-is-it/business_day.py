from datetime import date, datetime, timedelta

FRIDAY = date(2027, 5, 21)
HOLIDAYS = {
    "Toronto": {date(2027, 5, 24): "Victoria Day"},
    "New York": {date(2027, 5, 31): "Memorial Day"},
}
TRADES = [
    ("T-1", "TB-1001", "LDLM", "Toronto"),
    ("T-2", "TB-2002", "LDLM", "Toronto"),
    ("T-3", "TB-2002", "XNAM.U", "New York"),
]
MARGIN_ACCOUNTS = ["TB-2002", "TB-3301", "TB-3302", "TB-3303"]
STEPS = ["settle trades that are due", "charge margin interest", "build statements"]
CRASH_AFTER_INTEREST_POSTINGS = 2
NEXT_TRADE_DATE_STARTS_AT_HOUR = 20
NIGHT_TRADES = [datetime(2027, 5, 23, 21, 30), datetime(2027, 5, 24, 2, 15), datetime(2027, 5, 27, 21, 5)]


def show(day):
    return day.strftime("%a %d %b")


def next_calendar_day(day, market):
    return day + timedelta(days=1)


def skip_weekends(day, market):
    day += timedelta(days=1)
    while day.weekday() >= 5:
        day += timedelta(days=1)
    return day


def next_business_day(day, market):
    day += timedelta(days=1)
    while day.weekday() >= 5 or day in HOLIDAYS[market]:
        day += timedelta(days=1)
    return day


def settlement_dates():
    print(f"A trade on {show(FRIDAY)}. Monday {show(date(2027, 5, 24))} is a holiday in Toronto and a normal day in New York.")
    print("  rule                          LDLM (Toronto)   XNAM.U (New York)")
    for name, rule in (("trade date + 1 day", next_calendar_day), ("skip weekends", skip_weekends),
                       ("a calendar for each market", next_business_day)):
        print(f"  {name:<28}  {show(rule(FRIDAY, 'Toronto')):<15}  {show(rule(FRIDAY, 'New York'))}")
    print()


def trade_date(executed_at):
    if executed_at.hour < NEXT_TRADE_DATE_STARTS_AT_HOUR:
        return executed_at.date()
    return next_business_day(executed_at.date(), "New York")


def night_session():
    print("Trades in New York's night session (Eastern time)")
    print("  executed            the date on the clock   the trade date")
    for executed_at in NIGHT_TRADES:
        print(f"  {executed_at.strftime('%a %d %b %H:%M')}    {show(executed_at.date()):<21}   {show(trade_date(executed_at))}")
    print()


class Crash(Exception):
    pass


class Night:

    def __init__(self, settle_rule):
        self.settle_rule = settle_rule
        self.settled = []
        self.interest = []
        self.statements = []
        self.done = set()
        self.crashes_left = 1

    def due(self, as_of):
        return [t for t in TRADES if self.settle_rule(FRIDAY, t[3]) <= as_of and t[0] not in {s[0] for s in self.settled}]

    def charge_interest(self, for_day, key=None):
        for account in MARGIN_ACCOUNTS:
            if key and (key, account) in self.done:
                continue
            if self.crashes_left and len(self.interest) == CRASH_AFTER_INTEREST_POSTINGS:
                self.crashes_left = 0
                raise Crash()
            self.interest.append((account, for_day))
            if key:
                self.done.add((key, account))


def by_the_wall_clock():
    night = Night(next_calendar_day)
    clock = [datetime(2027, 5, 21, 22, 0), datetime(2027, 5, 22, 0, 20), datetime(2027, 5, 22, 1, 0),
             datetime(2027, 5, 22, 1, 5), datetime(2027, 5, 22, 1, 30)]
    attempts = 0
    try:
        attempts += 1
        night.settled += [(t[0], clock[0].date()) for t in night.due(clock[0].date())]
        night.charge_interest(clock[1].date())
    except Crash:
        attempts += 1
        night.settled += [(t[0], clock[2].date()) for t in night.due(clock[2].date())]
        night.charge_interest(clock[3].date())
        night.statements.append(clock[4].date())
    return night, attempts


def by_the_business_date():
    night = Night(next_business_day)
    business_date = FRIDAY
    attempts = 0
    while True:
        attempts += 1
        try:
            for step in STEPS:
                if (business_date, step) in night.done:
                    continue
                if step == STEPS[0]:
                    night.settled += [(t[0], business_date) for t in night.due(business_date)]
                elif step == STEPS[1]:
                    night.charge_interest(business_date, key=(business_date, step))
                else:
                    night.statements.append(business_date)
                night.done.add((business_date, step))
            return night, attempts
        except Crash:
            continue


def describe(title, night, attempts):
    print(title)
    charged_twice = sum(1 for a in MARGIN_ACCOUNTS if sum(1 for acct, _ in night.interest if acct == a) > 1)
    interest_days = sorted({day for _, day in night.interest})
    print(f"  attempts: {attempts}")
    print(f"  Friday's trades settled tonight: {len(night.settled)} of {len(TRADES)}   (none are due before Monday)")
    print(f"  interest postings: {len(night.interest)} for {len(MARGIN_ACCOUNTS)} accounts, "
          f"dated {', '.join(show(d) for d in interest_days)}; accounts charged twice: {charged_twice}")
    print(f"  statements dated: {', '.join(show(d) for d in night.statements)}\n")


if __name__ == "__main__":
    settlement_dates()
    night_session()
    print("The nightly run starts Friday at 22:00, crashes at 00:20 on Saturday while charging interest, and is restarted at 01:00.\n")
    describe("1. every step asks the clock what day it is, and a restart starts from the top", *by_the_wall_clock())
    describe("2. the run is given its business date, and each finished piece is written down", *by_the_business_date())
