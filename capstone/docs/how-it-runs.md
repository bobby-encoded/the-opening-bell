# How the capstone runs

Build 2 is three services, a database and a message broker. This guide explains what starts them, what each
service needed in its code to be started that way, how to look inside the broker while the day runs, and what
changes when the same pieces leave your machine.

Sections 1 to 7 describe things that were run and checked in this repo. Section 8, about running it somewhere
else, is a map and was not run.

## 1. What has to start

To run build 2 by hand you would start Postgres and create two databases, start RabbitMQ, start three services in
three terminals, and tell each one the address and password of what it talks to. You would also have to do it in
an order where nothing starts before the thing it needs.

Two tools replace that list with one command. The Python services use Docker Compose. The C# services use Aspire.
Both end with the same five things running, on the same ports:

| What | Port on your machine | Who talks to it |
|---|---|---|
| Postgres | 55450 | the order service and the ledger service, each with its own database |
| RabbitMQ | 55474 (messages), 55475 (its web screen) | all three services |
| Order service | 55461 | `scenarios/day.py` |
| Ledger service | 55462 | `day.py` |
| Stand-in exchange | 55463 | `day.py` |

`scenarios/day.py` is an ordinary HTTP client. It doesn't know or care which language is answering.

## 2. One image for each service

Each Python service has a `Dockerfile`, a recipe for an **image**: a frozen copy of a small machine with a
language runtime, the service's dependencies and its code. A **container** is one running copy of an image.

This is [`python/order-service/Dockerfile`](../2-services/python/order-service/Dockerfile):

```dockerfile
FROM python:3.15-slim
COPY --from=ghcr.io/astral-sh/uv:0.13.13 /uv /usr/local/bin/uv
WORKDIR /service

COPY pyproject.toml .
RUN uv pip install --system --no-cache -r pyproject.toml
COPY app app

USER 1000
EXPOSE 8000
CMD ["uvicorn", "app.main:app", "--host", "0.0.0.0", "--port", "8000"]
```

Three things in it are worth keeping in any Dockerfile.

- Dependencies are installed before the code is copied. Docker reuses each step until its input changes, so most
  rebuilds skip the slow step.
- `USER 1000`: the service doesn't run as root inside its container.
- Nothing in it says where the database or the broker is. The image holds code only. Addresses arrive when the
  container starts, which is what lets the same image run anywhere.

## 3. Docker Compose

[`python/docker-compose.yml`](../2-services/python/docker-compose.yml) lists the five things and how they relate.
The parts that matter:

```yaml
  orders:
    build: ./order-service
    depends_on:
      db: { condition: service_healthy }
      broker: { condition: service_healthy }
    environment:
      DATABASE_URL: postgresql://tally:local-lab-only@db:5432/orders_db
      BROKER_URL: amqp://tally:local-lab-only@broker:5672
    ports: ["127.0.0.1:55461:8000"]
```

- **`depends_on` with `service_healthy`** is the start order. The order service isn't started until Postgres and
  RabbitMQ each pass their own health check. "The container exists" is not enough: a database takes a few seconds
  before it accepts connections.
- **`environment`** is how the service learns its addresses. Inside the Compose network a service is reached by
  its name, so the database is `db:5432` and the broker is `broker:5672`. Nothing inside says `localhost`.
- **`ports`** opens a door from your machine into the container: `55461` outside is `8000` inside. The
  `127.0.0.1` in front keeps that door closed to other machines on your network.

No service is given the address of another service. They are given the broker and nothing else.

```bash
cd 2-services/python
docker compose up -d --build --wait      # build the images, start everything, return when all are healthy
docker compose ps                        # what is running
docker compose logs -f orders            # follow one service's log
docker compose down -v                   # stop everything and delete the data
```

`--wait` is what makes this usable in a script: the command returns only when every health check passes.

## 4. Aspire

For the C# services, [`Bell.AppHost/AppHost.cs`](../2-services/csharp/Bell.AppHost/AppHost.cs) says the same
things in C#:

```csharp
var postgres = builder.AddPostgres("postgres").WithImageTag("19");
var ordersDb = postgres.AddDatabase("ordersdb");
var ledgerDb = postgres.AddDatabase("ledgerdb");
var broker = builder.AddRabbitMQ("broker").WithManagementPlugin();

builder.AddDotnetProject("orders", "../Bell.Orders/Bell.Orders.csproj")
    .WithReference(ordersDb).WithReference(broker)
    .WaitFor(ordersDb).WaitFor(broker)
    .WithHttpHealthCheck("/health");
```

- **`WithReference`** hands the project a connection string under that name. The order service reads
  `ConnectionStrings:ordersdb` and `ConnectionStrings:broker` and never learns a host or a password from its own
  files.
- **`WaitFor`** is the start order, the same job as `depends_on`.
- **`WithHttpHealthCheck`** tells Aspire how to know the service is ready.

```bash
cd 2-services/csharp
aspire run                               # starts Postgres and RabbitMQ in containers, the three projects, and a dashboard
aspire stop
```

Aspire starts its own Postgres and RabbitMQ containers and runs the three projects as ordinary processes on the
ports in each project's `Properties/launchSettings.json`. It prints the address of a dashboard with every
service's logs and traces in one place.

The two sets of services use the same ports, so run one set at a time.

## 5. What a service needed in its code

Not much, and the list is the same in both languages.

**It reads its addresses from outside.** Python reads `DATABASE_URL` and `BROKER_URL` from the environment
([`app/db.py`](../2-services/python/order-service/app/db.py)). C# reads connection strings from configuration
([`Db.cs`](../2-services/csharp/Bell.Orders/Db.cs)). Each has a default that points at the capstone's Postgres, so
a service can also be run alone.

**It answers `/health`.** The answer is about this process only. It doesn't query the database, so a slow
database can't make the service look dead and get it restarted.

**It runs without a broker.** With no broker address, the relay and the reports reader simply don't start. That
is what lets each service's tests run with nothing but a database.

**It creates its tables on the first start only.** A restart must find everything it had saved. Wiping happens
in one place, the `/admin/reset` route that `day.py` calls, and nowhere else.

**It reconnects.** Every loop that talks to the broker is wrapped in "if this fails, wait a second and start
again". When the broker comes back, the service carries on by itself. `scenarios/outage.py` shows it.

In C#, three of these come from one shared project,
[`Bell.ServiceDefaults`](../2-services/csharp/Bell.ServiceDefaults/Extensions.cs): the health route, tracing, and
the JSON naming that keeps the C# services' responses identical to the Python ones. It holds plumbing only. A
business rule in shared code would tie the services' releases together.

## 6. Looking inside the broker

RabbitMQ has a web screen. With the Python services it is at http://localhost:55475 (user `tally`, password
`local-lab-only`). With Aspire it is linked from the dashboard. Open the Queues tab while the day runs.

The same information from the command line, after one run of `day.py`:

```bash
docker compose exec broker rabbitmqctl -q list_queues name messages consumers
```

```
exchange.orders.p0      0    1
exchange.orders.p1      0    1
ledger.reports          0    1
ledger.reports.dead     1    0
orders.reports          0    1
orders.reports.dead     1    0
```

How to read it:

- The four working queues are empty and each has one reader. Everything sent was handled.
- Each dead-letter queue holds one message and has no reader. That is the report about an order nobody placed.
  It waits there for a person.
- A working queue with messages and no reader means a service is down. Messages with a reader and a number that
  keeps growing means the reader is too slow. Those two pictures are most of what you need from this screen.

The names are the contract between the services. Each service declares the queues it reads when it starts, and
declaring is safe to repeat, so it doesn't matter which service starts first.

## 7. One service by itself

Each service can be tested and run with nothing else but the database:

```bash
cd capstone && docker compose up -d --wait db

cd 2-services/python/order-service && uv run pytest
cd 2-services/csharp && dotnet test --project Bell.Tests
```

The tests call the same functions the queue readers call, with the message as a plain string, and a stand-in for
the broker that fails once. Nothing in them needs RabbitMQ.

One thing went wrong while this was being built, and it is worth knowing about. A test left an unsent message in
the outbox table. The next time the real service started, it found the message and published it, as it should.
The stand-in exchange then had an order the day knew nothing about. Two changes fixed it: the tests clean up
after themselves, and a reset empties the order service first, so nothing new can be sent while the others are
being reset.

## 8. When it leaves your machine

This section is a map. None of it was run.

The services don't change. What changes is who runs the five things and where the addresses come from.

| On your machine | Somewhere real | What to check |
|---|---|---|
| One Postgres container, two databases | A managed Postgres for each service | Backups, and a tested restore |
| One RabbitMQ container | A managed RabbitMQ, or the cloud's own broker | See below |
| Passwords in the Compose file | A secrets store, read at start | Nothing sensitive in an image or a repository |
| `docker compose up` or `aspire run` | A container platform that restarts what fails | Health checks, and a limit on restarts |
| One copy of each service | Several copies | See below |

**A different broker is a different contract.** The cloud brokers offer the same ideas under other names: a topic
with subscriptions in place of a fanout exchange with queues, sessions or message groups in place of a route for
each partition, a built-in dead-letter queue. The outbox, the inbox and "acknowledge after applying" carry over
unchanged. The code that declares queues and the delivery guarantees do not, and they should be read in the
provider's documentation before anything is moved.

**Several copies of the order service need one more decision.** Two relays reading the same outbox would each
publish every message. Readers already cope with repeats, so nothing breaks, and the usual fix is still to let
only one relay claim a row at a time. Two copies of a reports reader on one queue would also handle an account's
reports out of sequence. A route for each partition, with one reader each, is what prevents that, the same idea
this build uses on the way out.

**The stand-in exchange is not deployed.** In a real system that box is someone else's, reached over a
connection with its own rules, as in chapters 7, 8 and 23.
