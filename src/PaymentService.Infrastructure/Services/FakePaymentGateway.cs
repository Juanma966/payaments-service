using PaymentService.Application.Contracts.Payments;

namespace PaymentService.Infrastructure.Services;

/// <summary>
/// Simulated gateway: the result depends only on the card number.
/// </summary>
public class FakePaymentGateway : IPaymentGateway
{
    public const string TarjetaAprobada = "4111111111111111";
    public const string TarjetaSinFondos = "4000000000000002";

    public GatewayResult Cobrar(decimal monto, string numeroTarjeta) => numeroTarjeta switch
    {
        TarjetaAprobada => new GatewayResult(true, $"TX-{Guid.NewGuid()}", null),
        TarjetaSinFondos => new GatewayResult(false, null, "Fondos insuficientes"),
        _ => new GatewayResult(false, null, "Tarjeta no reconocida")
    };

    public void Reembolsar(string transaccionId)
    {
        // Simulated: any non-empty transaction id is refunded successfully.
        if (string.IsNullOrWhiteSpace(transaccionId))
            throw new ArgumentException("A transaction id is required to refund a charge", nameof(transaccionId));
    }
}
