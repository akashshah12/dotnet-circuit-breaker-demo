namespace CircuitBreakerDemo.Models;

public class PaymentResult
{
    public string Status { get; set; } = string.Empty;
    public string? TransactionId { get; set; }
    public string? Message { get; set; }
    public bool IsDegraded => Status == "degraded";
}
