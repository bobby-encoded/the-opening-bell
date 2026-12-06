ACCOUNT_VALUE = 38_400_00

REGISTERED = {"D-1"}

AFTERNOON = [
    ("13:58", "carrier", "-", "sim_swap", "leo's number moved to a new SIM"),
    ("14:03", "thief", "D-9", "reset_by_sms", "password reset with an SMS code"),
    ("14:04", "thief", "D-9", "login_phished", "login with a phished password and app code"),
    ("14:05", "thief", "D-9", "change_email", "change the email address"),
    ("14:07", "thief", "D-9", "withdraw_new_bank", "withdraw $9,000 to a new bank account"),
    ("14:12", "leo", "D-1", "trade", "leo sells 50 LDLM"),
    ("14:40", "other firm", "-", "transfer_out", "transfer the whole account to another firm"),
]

WEIGHTS = {
    "sim swap in the last 3 days": 40,
    "new device": 30,
    "step-up denied today": 30,
    "contact details changed in 14 days": 30,
    "whole account": 10,
}


def score(signals):
    return sum(WEIGHTS[s] for s in signals)


def decision(points):
    if points >= 60:
        return "hold, confirm out of band"
    if points >= 30:
        return "step up"
    return "allow"


def money(cents):
    return f"${cents / 100:,.2f}"


def before():
    print("before: SMS codes, no checks on transfers out")
    state = {"email_changed": False, "logged_in": False}
    lost = 0
    for time, who, device, action, what in AFTERNOON:
        if action == "sim_swap":
            result = "nothing listens for it"
        elif action == "reset_by_sms":
            state["logged_in"] = True
            result = "allowed: the code went to the new SIM"
        elif action == "login_phished":
            result = "not needed, already in"
        elif action == "change_email":
            state["email_changed"] = True
            result = "allowed, notice sent to the new address"
        elif action == "withdraw_new_bank":
            result = "held: new bank accounts wait 5 days"
        elif action == "trade":
            result = "allowed"
        else:
            result = "validated automatically"
            lost = ACCOUNT_VALUE
        print(f"  {time}  {who:<10} {device:<4} {what:<45} {result}")
    print(f"  result: {money(lost)} of leo's cash and shares left for another firm\n")


def after():
    print("after: app MFA, step-up, cooling-off, fraud score, out-of-band confirmation")
    sessions = []
    signals_today = set()
    money_locked = False
    for time, who, device, action, what in AFTERNOON:
        if action == "sim_swap":
            signals_today.add("sim swap in the last 3 days")
            result = "signal recorded: sim swap"
        elif action == "reset_by_sms":
            result = "rejected: reset needs the app on a registered device"
        elif action == "login_phished":
            sessions.append(device)
            result = "allowed, new device: no money movement for 24 h"
        elif action == "change_email":
            approved = False
            if not approved:
                signals_today.add("step-up denied today")
                sessions.clear()
                money_locked = True
                result = "step-up on D-1: leo taps Not me; sessions revoked"
        elif action == "withdraw_new_bank":
            result = "rejected: session revoked" if device not in sessions else "held"
        elif action == "trade":
            result = "allowed (leo signs in again on D-1)"
        else:
            signals = sorted(signals_today) + ["whole account"]
            points = score(signals)
            result = f"score {points}: {decision(points)}"
            if money_locked:
                result += " (money movement locked)"
        print(f"  {time}  {who:<10} {device:<4} {what:<45} {result}")
    print(f"  result: {money(0)} left; the transfer waits for leo\n")
    return sorted(signals_today) + ["whole account"]


def transfer_saga(name, signals, customer_answer):
    print(f"transfer saga: {name}")
    done = []
    points = score(signals)
    print(f"  1. received       request from another firm, {'whole account' if 'whole account' in signals else 'part'}")
    print(f"  2. scored         {points} ({', '.join(signals) if signals else 'no signals'})")
    done.append("freeze")
    print("  3. freeze         assets frozen in the account")
    if decision(points) == "hold, confirm out of band":
        print("  4. confirm        push to the registered phone and the old email; not by SMS")
        if customer_answer == "not me":
            print("     answer         \"not me\"")
            print("  5. reject         take exception: the request is refused")
            for step in reversed(done):
                if step == "freeze":
                    print("     undo freeze    assets released, account unchanged")
            print("  final: rejected, nothing left the account\n")
            return
    else:
        print("  4. confirm        not needed, notice sent to the customer")
    print("  5. deliver        assets delivered to the other firm")
    print("  final: completed\n")


if __name__ == "__main__":
    print(f"leo's margin account TB-2002, an October afternoon ({money(ACCOUNT_VALUE)} in cash and shares)\n")
    before()
    signals = after()
    transfer_saga("the thief's request for TB-2002", signals, "not me")
    transfer_saga("an ordinary customer moving to another firm", ["whole account"], None)
