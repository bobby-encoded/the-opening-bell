#!/usr/bin/env bash
# The capstone's pipeline, as a script you can run on your own machine.
#
# A hosted pipeline is this same list of steps, run on someone else's computer every time you push.
# The order is the lesson: fast checks first, slow ones last, and stop at the first failure.
#   1. build 1               one file against the database, in both languages
#   2. each service's tests  one service, its own database, nothing else running
#   3. start everything      the real database, the real broker, the real network
#   4. run the day           the same script a person runs, compared with the expected output
#
# Run it:  ./ci.sh        (needs Docker, uv, the .NET 11 SDK, and the Aspire CLI)
set -euo pipefail
cd "$(dirname "$0")"
export PATH="$PATH:$HOME/.dotnet/tools"
WORK=$(mktemp -d)

step() { printf '\n== %s\n' "$1"; }

same_as_expected() {
  # A failed diff prints the lines that changed, which is usually all you need to find the cause.
  diff "$1" "$2" && echo "   output matches $1"
}

wait_for_services() {
  # Wait for the services to say they're ready. Sleeping for a fixed time is the usual cause of a
  # pipeline that fails one run in ten.
  for attempt in $(seq 1 60); do
    ready=0
    for port in 55461 55462 55463; do
      curl -fs -o /dev/null "http://localhost:$port/health" && ready=$((ready + 1)) || true
    done
    [ "$ready" = 3 ] && return 0
    sleep 2
  done
  echo "services did not become ready"; exit 1
}

cleanup() {
  # Always tear down, even when a step failed. A pipeline that leaves containers running makes the
  # next run fail for reasons that have nothing to do with the code.
  (cd 2-services/csharp && aspire stop --non-interactive --nologo >/dev/null 2>&1 || true)
  (cd 2-services/python && docker compose down -v >/dev/null 2>&1 || true)
}
trap cleanup EXIT

step "Start the database"
docker compose up -d --wait db

step "Build 1: simple (Python, then C#)"
(cd 1-simple && uv run -q brokerage.py > "$WORK/1.py" && dotnet run Brokerage.cs > "$WORK/1.cs")
same_as_expected expected/build-1.txt "$WORK/1.py"
same_as_expected expected/build-1.txt "$WORK/1.cs"

step "Build 2, Python: each service's tests, alone"
(cd 2-services/python/order-service && uv run -q pytest -q)
(cd 2-services/python/ledger-service && uv run -q pytest -q)

step "Build 2, C#: the same tests"
(cd 2-services/csharp && dotnet test --project Bell.Tests --nologo -v quiet)

step "Build 2, Python: build the images, start everything, run the day"
(cd 2-services/python && docker compose up -d --build --wait)
(cd 2-services/scenarios && python3 day.py > "$WORK/2.py")
same_as_expected expected/build-2.txt "$WORK/2.py"

step "Build 2, Python: the broker goes down and comes back"
(cd 2-services/scenarios && python3 outage.py > "$WORK/outage")
same_as_expected expected/outage.txt "$WORK/outage"

step "Build 2, Python: the ledger service stops and comes back"
(cd 2-services/scenarios && python3 restart.py > "$WORK/restart")
same_as_expected expected/restart.txt "$WORK/restart"
(cd 2-services/python && docker compose down -v >/dev/null 2>&1)

step "Build 2, C#: start everything with Aspire, run the day"
(cd 2-services/csharp && aspire run --detach --non-interactive --nologo >/dev/null)
wait_for_services
(cd 2-services/scenarios && python3 day.py > "$WORK/2.cs")
same_as_expected expected/build-2.txt "$WORK/2.cs"

step "All checks passed"
