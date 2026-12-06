TOLERANCE = 75_000_00
OPENING = 2_400_000_00
STALE_AFTER_DAYS = 1

LEDGER = [
    (1, "DEP-501", 31_200_00), (1, "DEP-502", 80_000_00), (1, "DEP-506", 4_300_00), (1, "WD-301", -18_700_00), (1, "WD-302", -12_500_00),
    (2, "DEP-503", 22_000_00), (2, "DEP-504", 45_000_00), (2, "WD-303", -9_000_00),
    (3, "DEP-505", 27_500_00), (3, "WD-304", -30_000_00), (3, "WD-305", -6_400_00),
]

BANK = [
    (1, "DEP-502", 80_000_00), (1, "WD-302", -12_500_00), (1, "INV-7731", -40_000_00),
    (2, "DEP-501", 31_200_00), (2, "WD-301", -18_700_00), (2, "DEP-504", 45_000_00),
    (3, "DEP-503", 22_000_00), (3, "WD-303", -9_000_00), (3, "WD-304", -30_000_00),
]

FULLY_PAID = {"TB-1001": 160, "TB-4410": 100, "TB-5120": 300}
MARGIN_PLEDGED = {"TB-2002": 200}
AT_DEPOSITORY = 760
LENT_OUT = 400


def money(cents):
    return ("-" if cents < 0 else "") + f"${abs(cents) / 100:,.2f}"


def balance(lines, day):
    return OPENING + sum(amount for d, _, amount in lines if d <= day)


def by_totals(day):
    owed, held = balance(LEDGER, day), balance(BANK, day)
    verdict = "pass" if abs(held - owed) <= TOLERANCE else "FAIL"
    print(f"  day {day}  owed to customers {money(owed)}   in the client bank account {money(held)}   "
          f"difference {money(held - owed):>11}   {verdict}")


def unmatched(day, bank, explained):
    ledger_refs = {ref: (d, amount) for d, ref, amount in LEDGER if d <= day}
    bank_refs = {ref: (d, amount) for d, ref, amount in bank if d <= day and ref not in explained}
    ours_only = [(ref, *ledger_refs[ref]) for ref in ledger_refs if ref not in bank_refs]
    bank_only = [(ref, *bank_refs[ref]) for ref in bank_refs if ref not in ledger_refs]
    return ours_only, bank_only


def by_items():
    bank, explained = list(BANK), set()
    for day in (1, 2, 3):
        owed, held = balance(LEDGER, day), balance(bank, day)
        ours_only, bank_only = unmatched(day, bank, explained)
        in_transit = sum(amount for _, _, amount in ours_only)
        unexplained = sum(amount for _, _, amount in bank_only)
        print(f"  day {day}  difference {money(held - owed)} = on its way {money(-in_transit)} + unexplained {money(unexplained)}")
        for ref, first_seen, amount in ours_only:
            age = day - first_seen
            flag = "   <- older than a day: alert" if age > STALE_AFTER_DAYS else ""
            print(f"         {ref:<9} {money(amount):>11}  in our ledger, not at the bank, {age} day(s) old{flag}")
        for ref, first_seen, amount in bank_only:
            print(f"         {ref:<9} {money(amount):>11}  at the bank, not in our ledger   <- no customer behind it: alert now")
            top_up = f"TOPUP-{ref}"
            bank.append((day + 1, top_up, -amount))
            explained.update({ref, top_up})
            print(f"         the firm pays {money(-amount)} into the client account from its own money; it arrives tomorrow")


def shares():
    owned_outright = sum(FULLY_PAID.values())
    on_hand = AT_DEPOSITORY - LENT_OUT
    may_lend = sum(MARGIN_PLEDGED.values())
    print("Shares of LDLM")
    print(f"  customers own outright: {owned_outright}   pledged by margin customers, may be lent: {may_lend}")
    print(f"  at the depository in our name: {AT_DEPOSITORY}   of which lent out: {LENT_OUT}   on hand: {on_hand}")
    short = owned_outright - on_hand
    print(f"  shares owned outright that we can't put our hands on: {max(0, short)}"
          + (f"   <- recall {short} from the borrower today" if short > 0 else ""))


if __name__ == "__main__":
    print(f"Client money over three days. The check passes if the totals agree within {money(TOLERANCE)}.\n")
    print("1. compare two totals, with a tolerance for money in transit")
    for day in (1, 2, 3):
        by_totals(day)
    print("\n2. match every line by its reference, and explain what is left")
    by_items()
    print()
    shares()
