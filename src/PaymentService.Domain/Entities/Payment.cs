using PaymentService.Domain.Enums;
using PaymentService.Domain.Exceptions;

namespace PaymentService.Domain.Entities;

public class Payment : BaseEntity
{
    public Guid UsuarioId { get; private set; }
    public decimal Monto { get; private set; }
    public string UltimosDigitos { get; private set; } = string.Empty;
    public PaymentStatus Estado { get; private set; }
    public string? TransaccionId { get; private set; }
    public Guid? PedidoId { get; private set; }
    public string? Motivo { get; private set; }
    public DateTime Fecha { get; private set; }

    // Required by EF Core
    private Payment() { }

    private Payment(Guid usuarioId, decimal monto, string ultimosDigitos)
    {
        UsuarioId = usuarioId;
        Monto = monto;
        UltimosDigitos = ultimosDigitos;
        Estado = PaymentStatus.Pendiente;
        Fecha = DateTime.UtcNow;
    }

    public static Payment Create(Guid usuarioId, decimal monto, string ultimosDigitos)
    {
        if (usuarioId == Guid.Empty)
            throw new DomainRuleException("The user is required");

        if (monto <= 0)
            throw new DomainRuleException("The amount must be greater than zero");

        if (string.IsNullOrWhiteSpace(ultimosDigitos)
            || ultimosDigitos.Length != 4
            || !ultimosDigitos.All(char.IsDigit))
            throw new DomainRuleException("Only the last 4 digits of the card can be stored");

        return new Payment(usuarioId, monto, ultimosDigitos);
    }

    public void Aprobar(string transaccionId)
    {
        if (Estado != PaymentStatus.Pendiente)
            throw new DomainRuleException($"Only a pending payment can be approved (current status: {Estado})");

        if (string.IsNullOrWhiteSpace(transaccionId))
            throw new DomainRuleException("An approved payment requires a transaction id");

        Estado = PaymentStatus.Aprobado;
        TransaccionId = transaccionId;
        Motivo = null;
    }

    public void Rechazar(string motivo)
    {
        if (Estado != PaymentStatus.Pendiente)
            throw new DomainRuleException($"Only a pending payment can be rejected (current status: {Estado})");

        Estado = PaymentStatus.Rechazado;
        Motivo = motivo;
    }

    public void AsignarPedido(Guid pedidoId)
    {
        if (Estado != PaymentStatus.Aprobado)
            throw new DomainRuleException("Only an approved payment can be linked to an order");

        if (pedidoId == Guid.Empty)
            throw new DomainRuleException("The order id is required");

        PedidoId = pedidoId;
    }

    public void Revertir(string motivo)
    {
        if (Estado != PaymentStatus.Aprobado)
            throw new DomainRuleException($"Only an approved payment can be reverted (current status: {Estado})");

        if (PedidoId is not null)
            throw new DomainRuleException("A payment that already has an order cannot be reverted");

        Estado = PaymentStatus.Revertido;
        Motivo = motivo;
    }
}
