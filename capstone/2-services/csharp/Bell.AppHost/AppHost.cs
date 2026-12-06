// The Aspire AppHost: one place that says what the system is made of and how the parts connect.
// `aspire run` reads this, starts Postgres and RabbitMQ in containers, starts the three services, hands
// each one the connection strings it was given here, and opens a dashboard with logs and traces.
var builder = DistributedApplication.CreateBuilder(args);

// One Postgres server with two databases. Each service is given only its own.
// Other scenario: in a real deployment these are separate servers, so that one being slow, down or
// resized is invisible to the other.
var postgres = builder.AddPostgres("postgres").WithImageTag("19");
var ordersDb = postgres.AddDatabase("ordersdb");
var ledgerDb = postgres.AddDatabase("ledgerdb");

// RabbitMQ, the message broker, with its web screen switched on.
var broker = builder.AddRabbitMQ("broker").WithManagementPlugin();

// No service is given a reference to another service. They only share the broker, and what travels
// on it is the contract between them.
builder.AddDotnetProject("orders", "../Bell.Orders/Bell.Orders.csproj")
    .WithReference(ordersDb).WithReference(broker)
    .WaitFor(ordersDb).WaitFor(broker)
    .WithHttpHealthCheck("/health");

builder.AddDotnetProject("ledger", "../Bell.Ledger/Bell.Ledger.csproj")
    .WithReference(ledgerDb).WithReference(broker)
    .WaitFor(ledgerDb).WaitFor(broker)
    .WithHttpHealthCheck("/health");

// The stand-in for the exchange has no database. It is the outside world.
builder.AddDotnetProject("exchange", "../Bell.Exchange/Bell.Exchange.csproj")
    .WithReference(broker)
    .WaitFor(broker)
    .WithHttpHealthCheck("/health");

builder.Build().Run();
