using MediatR;
using PaymentService.Application.Contracts.Persistence;
using PaymentService.Domain.Entities;
using PaymentService.Domain.Exceptions;

namespace PaymentService.Application.Features.Payments.Queries.ObtenerPagoPorId;

public class ObtenerPagoPorIdQueryHandler : IRequestHandler<ObtenerPagoPorIdQuery, ObtenerPagoPorIdResponse>
{
    private readonly IPaymentRepository _payments;

    public ObtenerPagoPorIdQueryHandler(IPaymentRepository payments)
        => _payments = payments;

    public async Task<ObtenerPagoPorIdResponse> Handle(ObtenerPagoPorIdQuery request, CancellationToken cancellationToken)
    {
        var payment = await _payments.GetByIdAsync(request.Id, cancellationToken);

        // Another user's payment is reported as missing (do not leak its existence)
        if (payment is null || payment.UsuarioId != request.UsuarioId)
            throw new NotFoundException(nameof(Payment), request.Id);

        return new ObtenerPagoPorIdResponse
        {
            PaymentId = payment.Id,
            Estado = payment.Estado.ToString(),
            Monto = payment.Monto,
            UltimosDigitos = payment.UltimosDigitos,
            TransaccionId = payment.TransaccionId,
            PedidoId = payment.PedidoId,
            Motivo = payment.Motivo,
            Fecha = payment.Fecha
        };
    }
}
