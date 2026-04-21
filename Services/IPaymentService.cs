using CircuitBreakerDemo.Models;

namespace CircuitBreakerDemo.Services;

public interface IPaymentService
{
    Task<PaymentResult> ProcessPaymentAsync(CheckoutRequest request);
}
