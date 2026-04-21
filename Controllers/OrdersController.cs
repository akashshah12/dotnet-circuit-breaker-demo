using CircuitBreakerDemo.Models;
using CircuitBreakerDemo.Services;
using Microsoft.AspNetCore.Mvc;

namespace CircuitBreakerDemo.Controllers;

[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public class OrdersController : ControllerBase
{
    private readonly IPaymentService _paymentService;
    private readonly ILogger<OrdersController> _logger;

    public OrdersController(IPaymentService paymentService, ILogger<OrdersController> logger)
    {
        _paymentService = paymentService;
        _logger = logger;
    }

    /// <summary>
    /// Process a checkout payment.
    /// Returns 200 OK with real data on success, or 202 Accepted with a
    /// degraded response when the payment service is unavailable.
    /// Never returns a raw 500 — the Polly fallback ensures a structured response always.
    /// </summary>
    [HttpPost("checkout")]
    [ProducesResponseType(typeof(PaymentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(PaymentResult), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> Checkout([FromBody] CheckoutRequest request)
    {
        if (request.Amount <= 0)
            return BadRequest(new { error = "Amount must be greater than zero." });

        _logger.LogInformation(
            "Checkout request received — OrderId: {OrderId}", request.OrderId);

        var result = await _paymentService.ProcessPaymentAsync(request);

        // IsDegraded = true means the Polly fallback fired.
        // We return 202 Accepted so the client knows to retry later.
        if (result.IsDegraded)
        {
            _logger.LogWarning(
                "Degraded response returned for OrderId: {OrderId}", request.OrderId);

            return Accepted(result);
        }

        return Ok(result);
    }

    /// <summary>
    /// Health check endpoint — useful to verify the API itself is alive
    /// independently of the payment dependency.
    /// </summary>
    [HttpGet("health")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult Health() =>
        Ok(new { status = "healthy", timestamp = DateTime.UtcNow });
}
