namespace PaymentService.Application.Features.Payments.Queries.ObtenerPagoPorId;

public class ObtenerPagoPorIdResponse
{
    public Guid PaymentId { get; set; }
    public string Estado { get; set; } = string.Empty;
    public decimal Monto { get; set; }
    public string UltimosDigitos { get; set; } = string.Empty;
    public string? TransaccionId { get; set; }
    public Guid? PedidoId { get; set; }
    public string? Motivo { get; set; }
    public DateTime Fecha { get; set; }
}
