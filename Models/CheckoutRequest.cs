namespace CircuitBreakerDemo.Models;

public class CheckoutRequest
{
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";
    public string OrderId { get; set; } = string.Empty;
}
