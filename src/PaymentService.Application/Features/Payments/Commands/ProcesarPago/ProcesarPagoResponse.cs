namespace PaymentService.Application.Features.Payments.Commands.ProcesarPago;

public class ProcesarPagoResponse
{
    public Guid PaymentId { get; set; }
    public string Estado { get; set; } = string.Empty;
    public decimal Monto { get; set; }
    public string? TransaccionId { get; set; }
    public Guid? PedidoId { get; set; }
    public string? Motivo { get; set; }
}
