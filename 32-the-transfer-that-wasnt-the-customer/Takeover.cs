using System.Globalization;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

Console.WriteLine($"leo's margin account TB-2002, an October afternoon ({Fraud.Money(Fraud.AccountValue)} in cash and shares)\n");
Fraud.Before();
var signals = Fraud.After();
Fraud.TransferSaga("the thief's request for TB-2002", signals, "not me");
Fraud.TransferSaga("an ordinary customer moving to another firm", ["whole account"], null);

static class Fraud
{
    public const long AccountValue = 38_400_00;

    static readonly (string Time, string Who, string Device, string Action, string What)[] Afternoon =
    [
        ("13:58", "carrier", "-", "sim_swap", "leo's number moved to a new SIM"),
        ("14:03", "thief", "D-9", "reset_by_sms", "password reset with an SMS code"),
        ("14:04", "thief", "D-9", "login_phished", "login with a phished password and app code"),
        ("14:05", "thief", "D-9", "change_email", "change the email address"),
        ("14:07", "thief", "D-9", "withdraw_new_bank", "withdraw $9,000 to a new bank account"),
        ("14:12", "leo", "D-1", "trade", "leo sells 50 LDLM"),
        ("14:40", "other firm", "-", "transfer_out", "transfer the whole account to another firm"),
    ];

    static readonly Dictionary<string, int> Weights = new()
    {
        ["sim swap in the last 3 days"] = 40,
        ["new device"] = 30,
        ["step-up denied today"] = 30,
        ["contact details changed in 14 days"] = 30,
        ["whole account"] = 10,
    };

    static int Score(List<string> signals) => signals.Sum(s => Weights[s]);

    static string Decision(int points) =>
        points >= 60 ? "hold, confirm out of band" : points >= 30 ? "step up" : "allow";

    public static string Money(long cents) => $"${cents / 100.0:N2}";

    static void Line(string time, string who, string device, string what, string result) =>
        Console.WriteLine($"  {time}  {who,-10} {device,-4} {what,-45} {result}");

    public static void Before()
    {
        Console.WriteLine("before: SMS codes, no checks on transfers out");
        long lost = 0;
        foreach (var (time, who, device, action, what) in Afternoon)
        {
            string result;
            switch (action)
            {
                case "sim_swap": result = "nothing listens for it"; break;
                case "reset_by_sms": result = "allowed: the code went to the new SIM"; break;
                case "login_phished": result = "not needed, already in"; break;
                case "change_email": result = "allowed, notice sent to the new address"; break;
                case "withdraw_new_bank": result = "held: new bank accounts wait 5 days"; break;
                case "trade": result = "allowed"; break;
                default:
                    result = "validated automatically";
                    lost = AccountValue;
                    break;
            }
            Line(time, who, device, what, result);
        }
        Console.WriteLine($"  result: {Money(lost)} of leo's cash and shares left for another firm\n");
    }

    public static List<string> After()
    {
        Console.WriteLine("after: app MFA, step-up, cooling-off, fraud score, out-of-band confirmation");
        var sessions = new List<string>();
        var signalsToday = new SortedSet<string>(StringComparer.Ordinal);
        bool moneyLocked = false;
        foreach (var (time, who, device, action, what) in Afternoon)
        {
            string result = "";
            switch (action)
            {
                case "sim_swap":
                    signalsToday.Add("sim swap in the last 3 days");
                    result = "signal recorded: sim swap";
                    break;
                case "reset_by_sms":
                    result = "rejected: reset needs the app on a registered device";
                    break;
                case "login_phished":
                    sessions.Add(device);
                    result = "allowed, new device: no money movement for 24 h";
                    break;
                case "change_email":
                    bool approved = false;
                    if (!approved)
                    {
                        signalsToday.Add("step-up denied today");
                        sessions.Clear();
                        moneyLocked = true;
                        result = "step-up on D-1: leo taps Not me; sessions revoked";
                    }
                    break;
                case "withdraw_new_bank":
                    result = sessions.Contains(device) ? "held" : "rejected: session revoked";
                    break;
                case "trade":
                    result = "allowed (leo signs in again on D-1)";
                    break;
                default:
                    var s = signalsToday.ToList();
                    s.Add("whole account");
                    int points = Score(s);
                    result = $"score {points}: {Decision(points)}";
                    if (moneyLocked) result += " (money movement locked)";
                    break;
            }
            Line(time, who, device, what, result);
        }
        Console.WriteLine($"  result: {Money(0)} left; the transfer waits for leo\n");
        var signals = signalsToday.ToList();
        signals.Add("whole account");
        return signals;
    }

    public static void TransferSaga(string name, List<string> signals, string? customerAnswer)
    {
        Console.WriteLine($"transfer saga: {name}");
        var done = new List<string>();
        int points = Score(signals);
        Console.WriteLine($"  1. received       request from another firm, {(signals.Contains("whole account") ? "whole account" : "part")}");
        Console.WriteLine($"  2. scored         {points} ({(signals.Count > 0 ? string.Join(", ", signals) : "no signals")})");
        done.Add("freeze");
        Console.WriteLine("  3. freeze         assets frozen in the account");
        if (Decision(points) == "hold, confirm out of band")
        {
            Console.WriteLine("  4. confirm        push to the registered phone and the old email; not by SMS");
            if (customerAnswer == "not me")
            {
                Console.WriteLine("     answer         \"not me\"");
                Console.WriteLine("  5. reject         take exception: the request is refused");
                for (int i = done.Count - 1; i >= 0; i--)
                    if (done[i] == "freeze") Console.WriteLine("     undo freeze    assets released, account unchanged");
                Console.WriteLine("  final: rejected, nothing left the account\n");
                return;
            }
        }
        else
        {
            Console.WriteLine("  4. confirm        not needed, notice sent to the customer");
        }
        Console.WriteLine("  5. deliver        assets delivered to the other firm");
        Console.WriteLine("  final: completed\n");
    }
}
