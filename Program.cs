using CircuitBreakerDemo.Policies;
using CircuitBreakerDemo.Services;
using Serilog;

// ─────────────────────────────────────────────────────────────────────────────
// LOGGING — Serilog with structured console output
// ─────────────────────────────────────────────────────────────────────────────
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console(outputTemplate:
        "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
    .CreateLogger();

var builder = WebApplication.CreateBuilder(args);
builder.Host.UseSerilog();

// ─────────────────────────────────────────────────────────────────────────────
// TYPED HTTP CLIENT + POLLY POLICIES
//
// AddHttpClient<IPaymentService, PaymentService>() registers PaymentService as
// a typed client. IHttpClientFactory manages the underlying HttpClient lifecycle
// (handler rotation, DNS refresh). You never call CreateClient() manually.
//
// Policy wrapping order — outermost executes FIRST on the way in:
//   Fallback → Retry → CircuitBreaker → Timeout
//
// Reading it inside-out (innermost = closest to actual HTTP call):
//   1. Timeout        — caps each attempt at 5s
//   2. CircuitBreaker — tracks failures; fast-fails when OPEN
//   3. Retry          — retries transient errors with backoff + jitter
//   4. Fallback       — catches BrokenCircuitException; returns degraded JSON
// ─────────────────────────────────────────────────────────────────────────────

// Build a logger for use inside the static policy methods
var loggerFactory = LoggerFactory.Create(b => b.AddSerilog());
var policyLogger  = loggerFactory.CreateLogger("ResiliencePolicies");

builder.Services
    .AddHttpClient<IPaymentService, PaymentService>(client =>
    {
        client.BaseAddress = new Uri(
            builder.Configuration["PaymentApi:BaseUrl"] ?? "https://payment-api.com");
        client.DefaultRequestHeaders.Add("Accept", "application/json");
    })
    // Outermost first — wraps everything below it
    .AddPolicyHandler(ResiliencePolicies.Fallback(policyLogger))        // Layer 4 — outermost
    .AddPolicyHandler(ResiliencePolicies.Retry(policyLogger))           // Layer 3
    .AddPolicyHandler(ResiliencePolicies.CircuitBreaker(policyLogger))  // Layer 2
    .AddPolicyHandler(ResiliencePolicies.Timeout(policyLogger));        // Layer 1 — Innermost — closest to HTTP call

// ─────────────────────────────────────────────────────────────────────────────
// STANDARD ASP.NET CORE SERVICES
// ─────────────────────────────────────────────────────────────────────────────
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new()
    {
        Title       = "Circuit Breaker Demo",
        Version     = "v1",
        Description = "Demonstrates Polly resilience patterns: Timeout, CircuitBreaker, Retry, Fallback"
    });
    var xmlFile = $"{System.Reflection.Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    if (File.Exists(xmlPath)) c.IncludeXmlComments(xmlPath);
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI(c => c.SwaggerEndpoint("/swagger/v1/swagger.json", "Circuit Breaker Demo v1"));
}

app.UseHttpsRedirection();
app.MapControllers();

Log.Information("Circuit Breaker Demo started. Open /swagger to explore the API.");
app.Run();