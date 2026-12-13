using MediatR;
using PaymentService.Application.Contracts.Monolith;
using PaymentService.Application.Contracts.Payments;
using PaymentService.Application.Contracts.Persistence;
using PaymentService.Domain.Entities;
using PaymentService.Domain.Exceptions;

namespace PaymentService.Application.Features.Payments.Commands.ProcesarPago;

public class ProcesarPagoCommandHandler : IRequestHandler<ProcesarPagoCommand, ProcesarPagoResponse>
{
    private readonly IMonolithClient _monolith;
    private readonly IPaymentGateway _gateway;
    private readonly IPaymentRepository _payments;
    private readonly IUnitOfWork _unitOfWork;

    public ProcesarPagoCommandHandler(
        IMonolithClient monolith,
        IPaymentGateway gateway,
        IPaymentRepository payments,
        IUnitOfWork unitOfWork)
    {
        _monolith = monolith;
        _gateway = gateway;
        _payments = payments;
        _unitOfWork = unitOfWork;
    }

    public async Task<ProcesarPagoResponse> Handle(ProcesarPagoCommand request, CancellationToken cancellationToken)
    {
        // 1. Prices and stock come from the monolith (never from the client).
        //    Same prenda repeated in several items -> check the summed quantity.
        var total = 0m;
        foreach (var grupo in request.Items.GroupBy(i => i.PrendaId))
        {
            var cantidad = grupo.Sum(i => i.Cantidad);
            var prenda = await _monolith.GetPrendaAsync(grupo.Key, cancellationToken); // 404 if missing

            if (prenda.StockDisponible < cantidad)
                throw new DomainRuleException(
                    $"Not enough stock for '{prenda.Nombre}': requested {cantidad}, available {prenda.StockDisponible}");

            // 2. total = sum(price x quantity)
            total += prenda.Precio * cantidad;
        }

        // 3. Only the last 4 digits are ever stored
        var ultimosDigitos = request.NumeroTarjeta[^4..];
        var payment = Payment.Create(request.UsuarioId, total, ultimosDigitos);

        var resultado = _gateway.Cobrar(total, request.NumeroTarjeta);

        // 4. Rejected -> persist and return; the monolith is not touched
        if (!resultado.Aprobado)
        {
            payment.Rechazar(resultado.Motivo ?? "Payment rejected");
            await _payments.AddAsync(payment, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return ToResponse(payment);
        }

        // 5. Approved -> ask the monolith to create the order (forwarding the user's JWT)
        payment.Aprobar(resultado.TransaccionId!);

        PedidoCreadoDto pedido;
        try
        {
            pedido = await _monolith.CrearPedidoAsync(request.Items, cancellationToken);
        }
        catch (Exception ex) when (ex is DomainException or ExternalServiceException)
        {
            // Compensation: never keep a charge without an order
            payment.Revertir($"Order could not be created: {ex.Message}");
            await _payments.AddAsync(payment, CancellationToken.None);
            await _unitOfWork.SaveChangesAsync(CancellationToken.None);

            throw new ExternalServiceException(
                $"The payment {payment.Id} was reverted because the monolith could not create the order: {ex.Message}");
        }

        payment.AsignarPedido(pedido.PedidoId);
        await _payments.AddAsync(payment, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ToResponse(payment);
    }

    private static ProcesarPagoResponse ToResponse(Payment payment) => new()
    {
        PaymentId = payment.Id,
        Estado = payment.Estado.ToString(),
        Monto = payment.Monto,
        TransaccionId = payment.TransaccionId,
        PedidoId = payment.PedidoId,
        Motivo = payment.Motivo
    };
}
