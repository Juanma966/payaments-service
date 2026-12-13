using MediatR;
using PaymentService.Application.Contracts.Monolith;

namespace PaymentService.Application.Features.Payments.Commands.ProcesarPago;

public class ProcesarPagoCommand : IRequest<ProcesarPagoResponse>
{
    public List<ItemDto> Items { get; set; } = new();
    public string NumeroTarjeta { get; set; } = string.Empty;
    public string Cvv { get; set; } = string.Empty;

    // Set by the controller from the JWT, never by the client
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid UsuarioId { get; set; }
}
