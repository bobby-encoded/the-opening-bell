# The Opening Bell

Runnable code for the blog series **The Opening Bell**: systems where "later" is wrong. A fictional online brokerage,
Tally & Bell, where an order must be accepted or rejected now, exactly once, with money the customer really has. Each
chapter folder holds the idea, a short story, and code in **Python and C#** that prints the same output in both.

> Tally & Bell is a fictional brokerage. The incidents are stories, told that way because a story is easier to
> remember than a list of patterns. The patterns, the code and the real-world rules mentioned are real.

## Chapters

| Chapter | The idea | Lab |
|---|---|---|
| [01 · The quotes come in before anyone's awake](01-quotes-before-dawn/) | An exchange doesn't send the whole list of prices every time something changes. It sends the full picture once and then a stream of small changes, and you keep your own copy by applying each one. |  |
| [02 · The order that can't wait](02-the-order-that-cant-wait/) | Before a customer is told their order is accepted, only the work that could change that answer should happen. Everything else can happen afterwards. |  |
| [03 · Is this order even allowed?](03-is-this-order-even-allowed/) | Before an order leaves for the market it has to pass a list of checks: is it well formed, is the stock trading, is the price anywhere near the market, does the customer own what they are selling. Those checks only protect anyone if every order goes through all of them. |  |
| [04 · Money that's already spoken for](04-money-already-spoken-for/) | Checking that a customer has enough money and then setting it aside are two steps, and another order can slip in between them. Both orders see the same balance, both pass, and together they spend more than there is. | [lab](04-money-already-spoken-for/lab/) |
| [05 · The double tap](05-the-double-tap/) | When an app sends an order and hears nothing back, it can't tell whether the order was placed. So it tries again, and the server must be able to recognise the second attempt as the same order. | [lab](05-the-double-tap/lab/) |
| [06 · Half filled](06-half-filled/) | An order isn't either open or done. It can fill in pieces, and the exchange reports each piece separately. |  |
| [07 · Cancel and fill cross in the mail](07-cancel-and-fill-cross/) | A cancel is a request. The order lives on the exchange, and only the exchange knows whether it was still open when the cancel arrived. |  |
| [08 · Where should this order go?](08-where-should-this-order-go/) | The same shares can usually be bought in several places, each showing its own price, its own quantity and its own fee. The lowest price on the screen is not the cheapest result: a place only sells what it shows, and the fee is part of the cost. |  |
| [09 · Write it down before you say yes](09-write-it-down-before-you-say-yes/) | Once a customer has been told "accepted", the order must survive anything, including the server restarting a moment later. So the order is: decide, write it down, and only then say yes. |  |
| [10 · The deposit that hasn't arrived](10-the-deposit-that-hasnt-arrived/) | When a customer deposits by bank transfer, the brokerage has asked the bank for the money. It doesn't have it yet, and the bank can send the request back unpaid days later. |  |
| [11 · The deposit that came back in week six](11-the-deposit-that-came-back-in-week-six/) | A deposit that has settled is not always final. When a brokerage pulls money from a customer's bank account, the bank can take it back long after it arrived, if the account holder says they never agreed to it. |  |
| [12 · Every cent, twice](12-every-cent-twice/) | A record of money has to be a fact written down when it happened. If a balance is worked out afresh from old trades each time someone asks, then changing the code changes the past. |  |
| [13 · A cent goes missing in the exchange rate](13-a-cent-goes-missing-in-the-exchange-rate/) | Money in two currencies goes wrong in three separate ways. Amounts kept as floating-point numbers are never quite the number you meant. |  |
| [14 · When a position turns against you](14-when-a-position-turns-against-you/) | A customer who borrows to buy shares must keep a minimum share of the position as their own money. Whether they do changes every time the price changes. |  |
| [15 · Half a share](15-half-a-share/) | Exchanges trade whole shares. A fraction of a share exists only in the broker's own books. |  |
| [16 · The stock split at midnight](16-the-stock-split-at-midnight/) | When a company splits its shares two for one, every holder's position has to double overnight, exactly once. A job that multiplies can't simply be run again after a crash, because multiplying twice gives a different answer. |  |
| [17 · Dividend day](17-dividend-day/) | A dividend is paid to whoever owned the shares on one particular evening, the record date, and the money arrives days or weeks later. Owning means settled, and a trade settles a business day after it is made. |  |
| [18 · Tax-free, until it isn't](18-tax-free-until-it-isnt/) | Some rules belong to a kind of account. A tax-free savings account has a yearly limit on what can be paid in, whichever way the money arrives. |  |
| [19 · What did I pay for this?](19-what-did-i-pay-for-this/) | Statements, history and tax figures are answers worked out from the record of what happened. Each is kept in a table shaped for reading, built by going through the journal's events in order. |  |
| [20 · The opening bell](20-the-opening-bell/) | The busiest second of the day is on the calendar: the market opens at 9:30. Capacity that reacts to load arrives after the load has gone, and in a system with one writer for each account a new server can't take over in the middle of a burst anyway. |  |
| [21 · A phone on a train](21-a-phone-on-a-train/) | When a reader is slower than the stream it is reading, something has to give. You can hold the difference, slow the sender down, or drop some of it. |  |
| [22 · Everyone checks their portfolio at once](22-everyone-checks-their-portfolio-at-once/) | When something lines many clients up, a bell, a push alert, a service coming back, they all act in the same second. If each of them then retries on a fixed timer, they stay lined up, and the crowd returns together every time the service recovers. |  |
| [23 · The server that died mid-order](23-the-server-that-died-mid-order/) | When a server dies with orders on their way to an exchange, three things have to be true for the takeover to be safe. The server that takes over must already have every order customers were told was accepted. |  |
| [24 · Trading halted](24-trading-halted/) | Exchanges stop trading on purpose: one stock for five minutes when its price moves too fast, or the whole market when it falls too far. These are normal events with published rules. |  |
| [25 · The fill that was taken back](25-the-fill-that-was-taken-back/) | A fill is not the end of a trade. An exchange can cancel a trade after the fact, when it rules that the price was a clear error, and the cancel can arrive hours later. |  |
| [26 · The deploy that sent a million orders](26-the-deploy-that-sent-a-million-orders/) | One day a bad release will get through. Design for that day. |  |
| [27 · Is it working?](27-is-it-working/) | Most monitoring can see only things that happen: an error, a slow reply, a dropped connection. The worst failures in trading are things that don't happen: an order sent that is never answered. |  |
| [28 · What day is it?](28-what-day-is-it/) | In a brokerage "today" is a decision, and the clock doesn't make it. A trade belongs to a trade date, which can differ from the date on the wall. |  |
| [29 · The books must balance](29-the-books-must-balance/) | A brokerage and its clearing firm both keep records of the same customers' shares, built from different streams of events. Every night the two are compared. |  |
| [30 · Whose money is it?](30-whose-money-is-it/) | A brokerage holds money and shares that belong to its customers. It has to be able to show, every day, that what it owes them is really there: the cash in a bank account kept apart from its own, and the shares where it can reach them. |  |
| [31 · The meme-stock week](31-the-meme-stock-week/) | Every customer can be within their own limits while the firm as a whole takes on too much. So some limits have to be for the whole firm: how much unsettled buying it will carry in one stock. |  |
| [32 · The transfer that wasn't the customer](32-the-transfer-that-wasnt-the-customer/) | Money can leave an account by more than one door: a withdrawal to a bank, and a transfer of the whole account to another firm. Every door needs the same checks. |  |
| [33 · Held for review](33-held-for-review/) | Some payments can't be sent and can't be refused. A payment whose name looks like one on a sanctions list has to wait while a person looks at it, and while it waits the money must not go out, must not go back, and must not be spent on something else. |  |
| [34 · Every timestamp, to the millisecond](34-every-timestamp-to-the-millisecond/) | To prove what happened, and when, you need two different things. The order of events comes from a sequence number, because clocks on different machines disagree by more than the gap between events. |  |
| [35 · Two data centres, one truth](35-two-data-centres-one-truth/) | A plan for losing a data centre needs two numbers: how much recent data you can afford to lose, and how long until you are working again. For orders a customer has been told were accepted, the first number must be none. |  |
| [36 · What an exchange does differently](36-what-an-exchange-does-differently/) | An exchange sells one thing: a fair order. Whoever offers the better price trades first, and at the same price, whoever arrived first. |  |

## Setting up your laptop

Everything runs on your own machine. **No cloud account, no API keys and no AI models are needed** for this repo.

**1. Python 3.15 or newer, and uv**

- macOS and Linux: install uv with `curl -LsSf https://astral.sh/uv/install.sh | sh`, then `uv python install 3.15`.
- Windows (PowerShell): `powershell -ExecutionPolicy ByPass -c "irm https://astral.sh/uv/install.ps1 | iex"`, then
  `uv python install 3.15`.
- Details: https://docs.astral.sh/uv/getting-started/installation/

The chapter scripts use only the standard library, so `python3 <file>.py` is enough. The labs use `uv run`, which
installs each script's few packages (listed at the top of the file) into a cache, not into your system Python.

**2. The .NET 11 SDK**

Download it from https://dotnet.microsoft.com/download (pick .NET 11, the SDK). The C# files are file-based apps:
`dotnet run File.cs` builds and runs one file, no project needed. The first run of each file takes a few seconds
longer while it builds.

**3. Docker, for the labs only**

Chapters 4 and 5 have labs with a real Postgres and a small API in each language. Install Docker Desktop
(https://www.docker.com/products/docker-desktop/) on macOS or Windows, or Docker Engine on Linux, and start it. The
labs use local passwords that only work on your machine. You can skip Docker if you only want the chapter scripts.

**4. Check it works**

```bash
cd 04-money-already-spoken-for
python3 reservation.py
dotnet run Reservation.cs
```

Both should print the same result.

## Running it

- **A chapter:** `cd` into its folder, then `python3 <file>.py` and `dotnet run <File>.cs`. Both print the same output.
- **The labs:** from this folder, `docker compose up -d` starts Postgres on port 55432 with the starting accounts.
  Then follow the chapter's `lab/README.md` (chapters 4 and 5). Run one lab API at a time.
  `docker compose down -v` removes everything.
- **Ports in use?** Stop whatever uses 55432, 8001, 8002 or 8105, or change the left-hand port numbers.

Everything runs locally. Nothing needs a cloud account.
