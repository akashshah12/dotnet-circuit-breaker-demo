using System.Text.Json;
using CircuitBreakerDemo.Models;

namespace CircuitBreakerDemo.Services;

/// <summary>
/// Typed HTTP client for the Payment API.
/// 
/// The HttpClient injected here is created and managed by IHttpClientFactory
/// via AddHttpClient<IPaymentService, PaymentService>() in Program.cs.
/// You never inject IHttpClientFactory directly — the typed client pattern
/// handles factory lifecycle, DNS rotation, and Polly policy attachment for you.
/// </summary>
public class PaymentService : IPaymentService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<PaymentService> _logger;

    // HttpClient is injected by the DI container.
    // Under the hood it was created by IHttpClientFactory with all
    // Polly policies already attached — Fallback, Retry, CircuitBreaker, Timeout.
    public PaymentService(HttpClient httpClient, ILogger<PaymentService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<PaymentResult> ProcessPaymentAsync(CheckoutRequest request)
    {
        _logger.LogInformation(
            "Processing payment — OrderId: {OrderId}, Amount: {Amount} {Currency}",
            request.OrderId, request.Amount, request.Currency);

        // Clean business logic — no try/catch, no retry loops.
        // The Polly pipeline attached in Program.cs handles every failure scenario:
        //   - Timeout   → fires if response takes > 5s
        //   - Retry     → retries transient errors up to 3 times
        //   - CB        → fast-fails if 5 consecutive failures occur
        //   - Fallback  → returns a degraded response if all else fails
        var response = await _httpClient.PostAsJsonAsync("/process", request);

        var json = await response.Content.ReadAsStringAsync();

        var result = JsonSerializer.Deserialize<PaymentResult>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        return result ?? new PaymentResult
        {
            Status = "unknown",
            Message = "Could not deserialize payment response."
        };
    }
}
