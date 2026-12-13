namespace PaymentService.Application.Contracts.Payments;

/// <summary>
/// Simulated payment gateway.
/// </summary>
public interface IPaymentGateway
{
    GatewayResult Cobrar(decimal monto, string numeroTarjeta);
}
