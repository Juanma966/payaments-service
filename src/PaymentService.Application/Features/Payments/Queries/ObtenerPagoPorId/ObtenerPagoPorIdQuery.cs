using MediatR;

namespace PaymentService.Application.Features.Payments.Queries.ObtenerPagoPorId;

public class ObtenerPagoPorIdQuery : IRequest<ObtenerPagoPorIdResponse>
{
    public Guid Id { get; set; }
    public Guid UsuarioId { get; set; }
}
