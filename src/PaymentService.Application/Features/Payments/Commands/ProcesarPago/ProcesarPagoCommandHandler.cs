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

        // 5. Approved without a transaction id -> gateway contract violation.
        //    The charge cannot be refunded or traced, so keep a record for manual review and fail.
        if (string.IsNullOrWhiteSpace(resultado.TransaccionId))
        {
            payment.Rechazar("Gateway approved the charge without a transaction id; manual review required");
            await _payments.AddAsync(payment, CancellationToken.None);
            await _unitOfWork.SaveChangesAsync(CancellationToken.None);

            throw new ExternalServiceException(
                $"The payment gateway approved payment {payment.Id} without a transaction id; it was recorded for manual review");
        }

        // 6. Approved -> ask the monolith to create the order (forwarding the user's JWT)
        payment.Aprobar(resultado.TransaccionId);

        PedidoCreadoDto pedido;
        try
        {
            pedido = await _monolith.CrearPedidoAsync(request.Items, cancellationToken);
        }
        catch (Exception ex)
        {
            // Compensation: never keep a charge without an order, whatever the failure was
            // (domain/monolith errors, transport errors, timeouts, cancellation...).
            throw await CompensarAsync(payment, ex);
        }

        payment.AsignarPedido(pedido.PedidoId);
        await _payments.AddAsync(payment, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return ToResponse(payment);
    }

    /// <summary>
    /// Refunds the charge at the gateway, marks the payment as reverted and persists it
    /// (with CancellationToken.None so a cancelled request never loses the record).
    /// Returns the exception the caller must throw.
    /// </summary>
    private async Task<ExternalServiceException> CompensarAsync(Payment payment, Exception failure)
    {
        Exception? refundFailure = null;
        try
        {
            _gateway.Reembolsar(payment.TransaccionId!);
        }
        catch (Exception ex)
        {
            refundFailure = ex;
        }

        var motivo = refundFailure is null
            ? $"Order could not be created: {failure.Message}"
            : $"Order could not be created: {failure.Message}. Refund FAILED, manual attention required: {refundFailure.Message}";

        payment.Revertir(motivo);
        await _payments.AddAsync(payment, CancellationToken.None);
        await _unitOfWork.SaveChangesAsync(CancellationToken.None);

        var mensaje = refundFailure is null
            ? $"The payment {payment.Id} was reverted because the monolith could not create the order: {failure.Message}"
            : $"The payment {payment.Id} was reverted because the monolith could not create the order: {failure.Message}. " +
              $"The refund of transaction {payment.TransaccionId} failed and requires manual attention: {refundFailure.Message}";

        return new ExternalServiceException(mensaje, servicioNoDisponible: false, innerException: failure);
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
