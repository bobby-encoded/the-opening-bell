// A stand-in for the exchange. It is the outside world: this build doesn't own it and can't see inside it.
//
// It reads orders from one queue for each partition and publishes reports. Orders that arrive before the
// opening bell rest until it rings. It also misbehaves on purpose, the way a real venue does: it sends one
// report twice, and one report about an order nobody here placed.
//
//   Venue.cs    resting orders, the bell, and the queue reader
//   Script.cs   what happens to each order
//   Broker.cs   the names it uses on the message broker
//
// Run it alone:  dotnet run --project Bell.Exchange
var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.Services.AddSingleton<Broker>();
builder.Services.AddSingleton<Venue>();
builder.Services.AddHostedService(services => services.GetRequiredService<Venue>());

var app = builder.Build();
app.MapDefaultEndpoints();
app.MapPost("/admin/reset", async (Venue venue) => { await venue.Reset(); return Results.Json(new { reset = true }); });
app.MapPost("/bell", async (Venue venue) => Results.Json(new { open = true, filled_from_resting = await venue.RingTheBell() }));
app.MapGet("/record", (Venue venue) => Results.Json(new { trades = venue.Record, resting = venue.Resting.Count }));
app.Run();
