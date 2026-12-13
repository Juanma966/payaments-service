namespace PaymentService.Application.Contracts.Payments;

/// <summary>
/// Simulated payment gateway.
/// </summary>
public interface IPaymentGateway
{
    GatewayResult Cobrar(decimal monto, string numeroTarjeta);

    /// <summary>
    /// Refunds a previously approved charge. Throws if the refund could not be performed.
    /// </summary>
    void Reembolsar(string transaccionId);
}
