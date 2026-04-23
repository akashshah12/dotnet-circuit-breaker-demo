# Circuit Breaker in .NET — Polly Resilience Patterns

> **Companion repository for the Medium article:**
> *Circuit Breaker in .NET — Complete Guide with Retry, Timeout & Real Production Examples*

A production-quality ASP.NET Core 10 demo showing how to protect your service from cascading failures using four Polly resilience patterns wired together via `IHttpClientFactory`.

---

## What This Covers

| Pattern | Polly API | Purpose |
|---|---|---|
| **Timeout** | `Policy.TimeoutAsync` | Cap each attempt at 5s |
| **Circuit Breaker** | `CircuitBreakerAsync` | Trip after 5 failures, stay open 30s |
| **Retry** | `WaitAndRetryAsync` | Exponential backoff + jitter, 3 attempts |
| **Fallback** | `FallbackAsync` | Return degraded JSON when all else fails |

All four are layered in the correct wrapping order so they compose properly in production.

---

## Project Structure

```
dotnet-circuit-breaker-demo/
├── src/
│   └── CircuitBreakerDemo/
│       ├── Controllers/
│       │   └── OrdersController.cs      # POST /api/orders/checkout
│       ├── Models/
│       │   ├── CheckoutRequest.cs
│       │   └── PaymentResult.cs
│       ├── Policies/
│       │   └── ResiliencePolicies.cs    # All four Polly policies, separated
│       ├── Services/
│       │   ├── IPaymentService.cs
│       │   └── PaymentService.cs        # Typed HttpClient — factory-managed
│       ├── Program.cs                   # DI wiring + policy wrapping order
│       ├── appsettings.json
│       └── appsettings.Development.json
├── .gitignore
└── README.md
```

---

## Getting Started

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
- Any IDE: Visual Studio 2022 or VS Code

### Step 1 — Clone the repository

```bash
git clone https://github.com/akashshah12/dotnet-circuit-breaker-demo.git
cd dotnet-circuit-breaker-demo
```

### Step 2 — Restore packages

```bash
cd src/CircuitBreakerDemo
dotnet restore
```

### Step 3 — Run the project

```bash
dotnet run
```

The API starts on `https://localhost:5001`. Swagger UI is available at:

```
https://localhost:5001/swagger
```

### Step 4 — Test the endpoint

```bash
curl -X POST https://localhost:5001/api/orders/checkout \
  -H "Content-Type: application/json" \
  -d '{"amount": 99.99, "currency": "USD", "orderId": "ORD-001"}'
```

---

## How the Policies Are Wired

The key is the **wrapping order** in `Program.cs`. Policies wrap from outermost to innermost — the outermost executes first:

```csharp
builder.Services
    .AddHttpClient<IPaymentService, PaymentService>(client =>
    {
        client.BaseAddress = new Uri("https://payment-api.com");
    })
    .AddPolicyHandler(ResiliencePolicies.Fallback(logger))       // Layer 4 — outermost
    .AddPolicyHandler(ResiliencePolicies.Retry(logger))          // Layer 3
    .AddPolicyHandler(ResiliencePolicies.CircuitBreaker(logger)) // Layer 2
    .AddPolicyHandler(ResiliencePolicies.Timeout(logger));       // Layer 1 — innermost
```

Reading inside-out (closest to the real HTTP call first):

```
HTTP call
  └── Timeout (5s hard cap per attempt)
        └── CircuitBreaker (trips after 5 failures, opens 30s)
              └── Retry (3x with exponential backoff + jitter)
                    └── Fallback (catches everything, returns degraded JSON)
```

---

## What Happens in Production

```
Normal flow:
  Request → Fallback → Retry → CB [CLOSED] → Timeout → HTTP call → 200 OK

Transient failure (single slow response):
  Request → Timeout fires → Retry waits 2s → Retry attempt 2 → 200 OK

Sustained failure (5 consecutive timeouts):
  Attempts 1–5 → Timeout → Retry exhausted → CB records failure
  Attempt 6    → CB is OPEN → BrokenCircuitException (< 1ms)
               → Fallback catches → returns degraded JSON

After 30 seconds:
  CB moves to HALF-OPEN → probe request allowed through
  Probe succeeds → CB CLOSED → normal flow resumes
  Probe fails    → CB OPEN again for another 30s
```

---

## IHttpClientFactory vs HttpClient in Constructor

A common question: why does `PaymentService` take `HttpClient` in its constructor instead of `IHttpClientFactory`?

This is the **typed client pattern**. When you use `AddHttpClient<IPaymentService, PaymentService>()`, the DI container knows that every time `PaymentService` is requested, it should ask `IHttpClientFactory` to create an `HttpClient` — with the base address, headers, and Polly policies already applied — and inject it directly.

You get all the benefits of `IHttpClientFactory` (DNS rotation, handler lifetime management, no socket exhaustion) without needing to call `CreateClient()` yourself. The factory is working behind the scenes.

```csharp
// This pattern is WRONG — shared static HttpClient, stale DNS, socket exhaustion
private static readonly HttpClient _client = new HttpClient();

// This is what AddHttpClient<T> gives you — factory-managed, safe, Polly-enabled
public PaymentService(HttpClient httpClient) { ... }
```

---

## Key Concepts

### Why order matters

If you put Timeout outside CircuitBreaker, the circuit breaker never sees a `TimeoutRejectedException` — it only sees a successful return from the timeout wrapper. The circuit never trips. Order is not optional.

### Why jitter matters

Without jitter, 50 clients retrying at the exact same 2s/4s/8s intervals create a thundering herd — synchronized load spikes that can make a struggling dependency worse. `Random.Shared.Next(0, 300)` spreads the retries out.

### Why not retry BrokenCircuitException

When the circuit is open, retrying is pointless — the circuit breaker will immediately throw again. Polly's `HandleTransientHttpError()` does not include `BrokenCircuitException` by default, which is the correct behaviour.

---

## Configuration

Payment API base URL is configurable via `appsettings.json`:

```json
{
  "PaymentApi": {
    "BaseUrl": "https://payment-api.com"
  }
}
```

Override per environment in `appsettings.Development.json`, or via environment variable:

```bash
export PaymentApi__BaseUrl=https://localhost:7001
```

---

## Related Article

Read the full explanation on Medium:
**[Circuit Breaker in .NET — Complete Guide with Retry, Timeout & Real Production Examples](https://medium.com/@akash-shah/circuit-breaker-in-net-retry-timeout-fallback-with-polly-production-guide-33aa0d601a79)**

Topics covered in the article:
- Cascading failure — why slow dependencies are more dangerous than down ones
- Circuit breaker states: Closed, Open, Half-Open
- Step-by-step implementation walkthrough (matches this repo exactly)
- Real-world execution flow trace
- Common mistakes developers make
- Tech lead architecture perspective

---

## Tech Stack

- ASP.NET Core 10.x
- Polly 7 + `Microsoft.Extensions.Http.Polly`
- Serilog (structured console logging)
- Swagger / Swashbuckle

---

## License

MIT — use freely in your own projects.

---

*If this helped you, leave a clap on the Medium article and a ⭐ on the repo.*
