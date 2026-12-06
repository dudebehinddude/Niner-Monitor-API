using NinerMonitor.Api.WebSockets;
using NinerMonitor.Application;
using NinerMonitor.Domain;
using NinerMonitor.Infrastructure.Collectors;
using NinerMonitor.Infrastructure.Persistence;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

// Register every service once for the whole app (dependency injection). Classes ask
// for what they need in their constructors and ASP.NET Core passes it in.
var locations = builder.Configuration.GetSection("Locations").Get<Location[]>()
    ?? throw new InvalidOperationException("No Locations found in appsettings.json.");

// DATABASE_URL looks like postgres://user:password@host:5432/database. Npgsql wants
// "Host=...;Username=..." instead, so split the URL into those pieces.
var databaseUrl = new Uri(builder.Configuration["DATABASE_URL"]
    ?? throw new InvalidOperationException("Set the DATABASE_URL environment variable."));
var userInfo = databaseUrl.UserInfo.Split(':', 2);
var connectionString = new NpgsqlConnectionStringBuilder
{
    Host = databaseUrl.Host,
    Port = databaseUrl.Port > 0 ? databaseUrl.Port : 5432,
    Username = Uri.UnescapeDataString(userInfo[0]),
    Password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : null,
    Database = databaseUrl.AbsolutePath.TrimStart('/'),
}.ConnectionString;

builder.Services.AddSingleton<IReadOnlyList<Location>>(locations);
builder.Services.AddSingleton(NpgsqlDataSource.Create(connectionString));
builder.Services.AddSingleton<ReadingsDatabase>();
builder.Services.AddSingleton<ReadingQueryService>();
builder.Services.AddSingleton<ReadingIngestionService>();
builder.Services.AddSingleton<LiveUpdateBroadcaster>();
builder.Services.AddSingleton<IReadingPublisher>(services => services.GetRequiredService<LiveUpdateBroadcaster>());
builder.Services.AddSingleton<WebSocketEndpoint>();
builder.Services.AddHostedService<ParkingCollector>();
builder.Services.AddHostedService<LibraryCollector>();
builder.Services.AddHostedService<DiningCollector>();
builder.Services.AddCors();
builder.Services.AddControllers();
builder.Services.AddSwaggerGen();

var app = builder.Build();

await app.Services.GetRequiredService<ReadingsDatabase>().CreateTableAsync();

// Ping idle sockets every 30s so nginx doesn't drop them after its 60s default timeout.
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(30) });
app.UseCors(cors => cors.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()); // any website can call the API
app.MapControllers();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(); // interactive API docs at /swagger, only when running locally
}
app.Map("/ws/readings", context => context.RequestServices.GetRequiredService<WebSocketEndpoint>().HandleAsync(context));

app.Run();
