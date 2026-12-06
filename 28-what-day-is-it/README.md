# 28 · What day is it?

## The idea

In a brokerage "today" is a decision, and the clock doesn't make it. A trade belongs to a trade date, which can
differ from the date on the wall. It settles on a business day, and which days are business days depends on the
market. The nightly run that closes a day often finishes after midnight. So the day is a value you pass around, and
a job that asks the clock will get the wrong answer on exactly the nights that matter.

## The story

It is the Friday before a long weekend in Canada. Tally & Bell's nightly run starts at 22:00, crashes at 00:20 while
charging margin interest, and is restarted at 01:00. Every step asks the clock for the date, and the clock now says
Saturday. Friday's trades are marked settled days early, two customers are charged interest twice, and the
statements are dated for a day on which no market was open.

## What it builds

| Part | What it shows |
|---|---|
| Three settlement rules | Trade date plus one day, skipping weekends, and a calendar for each market, for a trade on Friday 21 May 2027 |
| Three night-session trades | The date on the clock beside the trade date |
| The nightly run, twice | The same crash and restart, with the clock deciding the date and with the date passed in |

## Run it

```bash
python3 business_day.py
dotnet run BusinessDay.cs
```

Both print the same output.

## What it prints

```
A trade on Fri 21 May. Monday Mon 24 May is a holiday in Toronto and a normal day in New York.
  rule                          LDLM (Toronto)   XNAM.U (New York)
  trade date + 1 day            Sat 22 May       Sat 22 May
  skip weekends                 Mon 24 May       Mon 24 May
  a calendar for each market    Tue 25 May       Mon 24 May

Trades in New York's night session (Eastern time)
  executed            the date on the clock   the trade date
  Sun 23 May 21:30    Sun 23 May              Mon 24 May
  Mon 24 May 02:15    Mon 24 May              Mon 24 May
  Thu 27 May 21:05    Thu 27 May              Fri 28 May

The nightly run starts Friday at 22:00, crashes at 00:20 on Saturday while charging interest, and is restarted at 01:00.

1. every step asks the clock what day it is, and a restart starts from the top
  attempts: 2
  Friday's trades settled tonight: 3 of 3   (none are due before Monday)
  interest postings: 6 for 4 accounts, dated Sat 22 May; accounts charged twice: 2
  statements dated: Sat 22 May

2. the run is given its business date, and each finished piece is written down
  attempts: 2
  Friday's trades settled tonight: 0 of 3   (none are due before Monday)
  interest postings: 4 for 4 accounts, dated Fri 21 May; accounts charged twice: 0
  statements dated: Fri 21 May
```

A Toronto share bought on that Friday settles on Tuesday, and a New York one on Monday: the same trade date, two
settlement dates, because Monday is a holiday in one market and not the other. A trade made at 21:30 on Sunday
belongs to Monday. And the run that asks the clock settles three trades early and posts six interest charges for
four accounts, all dated Saturday, while the run that was told its date posts four, all dated Friday.

## How it works

- **Calendars:** one set of holidays per market. `next_business_day` skips weekends and that market's holidays.
- **Trade date:** a trade made at or after 20:00 Eastern time belongs to the next trading day.
- **The first run** reads the date from the clock inside each step, and a restart begins again from the first
  step. It also uses "trade date plus one day" to decide what is due.
- **The second run** is given its business date once. It records each finished step, and each account inside the
  interest step, under that date. A restart skips whatever is recorded.
- **The crash** happens once, after two interest postings, in both runs.

## Try it

Change `FRIDAY` to `date(2027, 5, 28)`, the Friday before the US holiday. Which market settles on Tuesday now? Then make the crash happen during the first step and check that the second run still
ends with the same result.
