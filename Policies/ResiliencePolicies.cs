using System.Net;
using System.Text;
using Polly;
using Polly.CircuitBreaker;
using Polly.Extensions.Http;
using Polly.Timeout;

namespace CircuitBreakerDemo.Policies;

/// <summary>
/// Centralised Polly resilience policies.
/// Wrap order in Program.cs: Fallback → Retry → CircuitBreaker → Timeout
/// Each layer is innermost-first: Timeout is closest to the real HTTP call.
/// </summary>
public static class ResiliencePolicies
{
    // ─────────────────────────────────────────────────────────────────────────
    // TIMEOUT
    // Each individual attempt is hard-capped at 5 seconds.
    // Uses TimeoutRejectedException (not TaskCanceledException) so Retry
    // and Circuit Breaker can handle it explicitly.
    // ─────────────────────────────────────────────────────────────────────────
    public static IAsyncPolicy<HttpResponseMessage> Timeout(ILogger logger) =>
        Policy.TimeoutAsync<HttpResponseMessage>(
            seconds: 5,
            onTimeoutAsync: async (context, timespan, _) =>
            {
                logger.LogWarning(
                    "[TIMEOUT] Request exceeded {Seconds}s limit",
                    timespan.TotalSeconds);
                await Task.CompletedTask;
            });

    // ─────────────────────────────────────────────────────────────────────────
    // CIRCUIT BREAKER
    // Trips after 5 consecutive failures. Stays OPEN for 30 seconds.
    // Moves to HALF-OPEN automatically — allows one probe request through.
    // If probe succeeds → CLOSED. If it fails → OPEN again for another 30s.
    // ─────────────────────────────────────────────────────────────────────────
    public static IAsyncPolicy<HttpResponseMessage> CircuitBreaker(ILogger logger) =>
        HttpPolicyExtensions
            .HandleTransientHttpError()             // 5xx + network errors
            .Or<TimeoutRejectedException>()         // our timeout counts as failure
            .CircuitBreakerAsync(
                handledEventsAllowedBeforeBreaking: 5,
                durationOfBreak: TimeSpan.FromSeconds(30),
                onBreak: (outcome, breakDelay) =>
                    logger.LogError(
                        "[CIRCUIT OPEN] Tripped for {Seconds}s. Cause: {Reason}",
                        breakDelay.TotalSeconds,
                        outcome.Exception?.Message ?? outcome.Result.StatusCode.ToString()),
                onReset: () =>
                    logger.LogInformation(
                        "[CIRCUIT CLOSED] Dependency recovered — normal flow resumed"),
                onHalfOpen: () =>
                    logger.LogInformation(
                        "[CIRCUIT HALF-OPEN] Sending probe request to test recovery"));

    // ─────────────────────────────────────────────────────────────────────────
    // RETRY
    // Retries up to 3 times using exponential backoff + random jitter.
    // Jitter prevents thundering-herd when multiple clients retry in sync.
    // Does NOT retry BrokenCircuitException — open circuit means stop calling.
    // ─────────────────────────────────────────────────────────────────────────
    public static IAsyncPolicy<HttpResponseMessage> Retry(ILogger logger) =>
        HttpPolicyExtensions
            .HandleTransientHttpError()
            .Or<TimeoutRejectedException>()
            .WaitAndRetryAsync(
                retryCount: 3,
                sleepDurationProvider: attempt =>
                    TimeSpan.FromSeconds(Math.Pow(2, attempt))              // 2s → 4s → 8s
                    + TimeSpan.FromMilliseconds(Random.Shared.Next(0, 300)),// + jitter
                onRetry: (outcome, delay, attempt, _) =>
                    logger.LogWarning(
                        "[RETRY] Attempt {Attempt}/3 — waiting {Delay}ms. Reason: {Reason}",
                        attempt,
                        delay.TotalMilliseconds,
                        outcome.Exception?.Message ?? outcome.Result.StatusCode.ToString()));

    // ─────────────────────────────────────────────────────────────────────────
    // FALLBACK
    // Last resort. Catches everything including BrokenCircuitException.
    // Returns a structured degraded JSON response so the API always returns
    // 200 with a clear status field — no raw 500s reaching the client.
    // ─────────────────────────────────────────────────────────────────────────
    public static IAsyncPolicy<HttpResponseMessage> Fallback(ILogger logger) =>
        HttpPolicyExtensions
            .HandleTransientHttpError()
            .Or<TimeoutRejectedException>()
            .Or<BrokenCircuitException>()
            .FallbackAsync(
                fallbackValue: new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """{"status":"degraded","message":"Payment service is temporarily unavailable. Please try again shortly.","transactionId":null}""",
                        Encoding.UTF8,
                        "application/json")
                },
                onFallbackAsync: async (outcome, _) =>
                {
                    logger.LogWarning(
                        "[FALLBACK] Serving degraded response. Cause: {Reason}",
                        outcome.Exception?.Message ?? outcome.Result?.StatusCode.ToString());
                    await Task.CompletedTask;
                });
}
