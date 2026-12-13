using PaymentService.Domain.Entities;
using PaymentService.Domain.Enums;
using PaymentService.Domain.Exceptions;

namespace PaymentService.UnitTests.Domain;

public class PaymentTests
{
    private static readonly Guid UserId = Guid.NewGuid();

    private static Payment CreateValidPayment() => Payment.Create(UserId, 150.50m, "4242");

    private static Payment CreateApprovedPayment()
    {
        var payment = CreateValidPayment();
        payment.Aprobar("tx-123");
        return payment;
    }

    // ---------- Create ----------

    [Fact]
    public void Create_ValidArguments_ReturnsPaymentWithGivenData()
    {
        // Arrange
        var before = DateTime.UtcNow;

        // Act
        var payment = Payment.Create(UserId, 150.50m, "4242");

        // Assert
        Assert.NotEqual(Guid.Empty, payment.Id);
        Assert.Equal(UserId, payment.UsuarioId);
        Assert.Equal(150.50m, payment.Monto);
        Assert.Equal("4242", payment.UltimosDigitos);
        Assert.Null(payment.TransaccionId);
        Assert.Null(payment.PedidoId);
        Assert.Null(payment.Motivo);
        Assert.InRange(payment.Fecha, before, DateTime.UtcNow);
        Assert.Equal(DateTimeKind.Utc, payment.Fecha.Kind);
    }

    [Fact]
    public void Create_ValidArguments_StartsInUndefinedStatus()
    {
        // Documents current behavior: no initial status is assigned, so Estado is default(PaymentStatus) = 0,
        // which is not a defined enum member (enum starts at Aprobado = 1).
        var payment = CreateValidPayment();

        Assert.Equal((PaymentStatus)0, payment.Estado);
        Assert.False(Enum.IsDefined(payment.Estado));
    }

    [Fact]
    public void Create_TwoPayments_GeneratesDistinctIds()
    {
        var first = CreateValidPayment();
        var second = CreateValidPayment();

        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public void Create_EmptyUserId_ThrowsDomainRuleException()
    {
        var ex = Assert.Throws<DomainRuleException>(() => Payment.Create(Guid.Empty, 10m, "4242"));

        Assert.Equal("The user is required", ex.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-0.01)]
    [InlineData(-100)]
    public void Create_NonPositiveAmount_ThrowsDomainRuleException(double amount)
    {
        var ex = Assert.Throws<DomainRuleException>(() => Payment.Create(UserId, (decimal)amount, "4242"));

        Assert.Equal("The amount must be greater than zero", ex.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("    ")]
    [InlineData("123")]
    [InlineData("12345")]
    [InlineData("12a4")]
    [InlineData("4242424242424242")]
    public void Create_InvalidLastDigits_ThrowsDomainRuleException(string? lastDigits)
    {
        var ex = Assert.Throws<DomainRuleException>(() => Payment.Create(UserId, 10m, lastDigits!));

        Assert.Equal("Only the last 4 digits of the card can be stored", ex.Message);
    }

    [Fact]
    public void Create_SmallestPositiveAmount_Succeeds()
    {
        var payment = Payment.Create(UserId, 0.01m, "0000");

        Assert.Equal(0.01m, payment.Monto);
    }

    [Fact]
    public void Create_DomainRuleException_IsDomainException()
    {
        var ex = Assert.Throws<DomainRuleException>(() => Payment.Create(Guid.Empty, 10m, "4242"));

        Assert.IsAssignableFrom<DomainException>(ex);
    }

    // ---------- Aprobar ----------

    [Fact]
    public void Aprobar_ValidTransactionId_SetsApprovedStatusAndTransactionId()
    {
        var payment = CreateValidPayment();

        payment.Aprobar("tx-999");

        Assert.Equal(PaymentStatus.Aprobado, payment.Estado);
        Assert.Equal("tx-999", payment.TransaccionId);
        Assert.Null(payment.Motivo);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Aprobar_MissingTransactionId_ThrowsDomainRuleExceptionAndKeepsState(string? transactionId)
    {
        var payment = CreateValidPayment();

        var ex = Assert.Throws<DomainRuleException>(() => payment.Aprobar(transactionId!));

        Assert.Equal("An approved payment requires a transaction id", ex.Message);
        Assert.NotEqual(PaymentStatus.Aprobado, payment.Estado);
        Assert.Null(payment.TransaccionId);
    }

    [Fact]
    public void Aprobar_RejectedPayment_ApprovesAndClearsReason()
    {
        // Documents current behavior: Aprobar has no guard on the current status,
        // so a rejected payment can be approved afterwards.
        var payment = CreateValidPayment();
        payment.Rechazar("insufficient funds");

        payment.Aprobar("tx-1");

        Assert.Equal(PaymentStatus.Aprobado, payment.Estado);
        Assert.Equal("tx-1", payment.TransaccionId);
        Assert.Null(payment.Motivo);
    }

    [Fact]
    public void Aprobar_RevertedPayment_ApprovesAgain()
    {
        // Documents current behavior: a reverted payment can be re-approved (no status guard).
        var payment = CreateApprovedPayment();
        payment.Revertir("order failed");

        payment.Aprobar("tx-2");

        Assert.Equal(PaymentStatus.Aprobado, payment.Estado);
        Assert.Equal("tx-2", payment.TransaccionId);
        Assert.Null(payment.Motivo);
    }

    // ---------- Rechazar ----------

    [Fact]
    public void Rechazar_NewPayment_SetsRejectedStatusAndReason()
    {
        var payment = CreateValidPayment();

        payment.Rechazar("insufficient funds");

        Assert.Equal(PaymentStatus.Rechazado, payment.Estado);
        Assert.Equal("insufficient funds", payment.Motivo);
        Assert.Null(payment.TransaccionId);
    }

    [Fact]
    public void Rechazar_ApprovedPayment_ThrowsDomainRuleExceptionAndKeepsState()
    {
        var payment = CreateApprovedPayment();

        var ex = Assert.Throws<DomainRuleException>(() => payment.Rechazar("too late"));

        Assert.Equal("An approved payment cannot be rejected", ex.Message);
        Assert.Equal(PaymentStatus.Aprobado, payment.Estado);
        Assert.Null(payment.Motivo);
    }

    [Fact]
    public void Rechazar_RevertedPayment_SetsRejectedStatus()
    {
        // Documents current behavior: only Aprobado is guarded, so Revertido -> Rechazado is allowed.
        var payment = CreateApprovedPayment();
        payment.Revertir("order failed");

        payment.Rechazar("rejected after revert");

        Assert.Equal(PaymentStatus.Rechazado, payment.Estado);
        Assert.Equal("rejected after revert", payment.Motivo);
    }

    // ---------- AsignarPedido ----------

    [Fact]
    public void AsignarPedido_ApprovedPaymentAndValidOrderId_LinksOrder()
    {
        var payment = CreateApprovedPayment();
        var orderId = Guid.NewGuid();

        payment.AsignarPedido(orderId);

        Assert.Equal(orderId, payment.PedidoId);
        Assert.Equal(PaymentStatus.Aprobado, payment.Estado);
    }

    [Fact]
    public void AsignarPedido_NewPayment_ThrowsDomainRuleException()
    {
        var payment = CreateValidPayment();

        var ex = Assert.Throws<DomainRuleException>(() => payment.AsignarPedido(Guid.NewGuid()));

        Assert.Equal("Only an approved payment can be linked to an order", ex.Message);
        Assert.Null(payment.PedidoId);
    }

    [Fact]
    public void AsignarPedido_RejectedPayment_ThrowsDomainRuleException()
    {
        var payment = CreateValidPayment();
        payment.Rechazar("declined");

        var ex = Assert.Throws<DomainRuleException>(() => payment.AsignarPedido(Guid.NewGuid()));

        Assert.Equal("Only an approved payment can be linked to an order", ex.Message);
        Assert.Null(payment.PedidoId);
    }

    [Fact]
    public void AsignarPedido_EmptyOrderId_ThrowsDomainRuleException()
    {
        var payment = CreateApprovedPayment();

        var ex = Assert.Throws<DomainRuleException>(() => payment.AsignarPedido(Guid.Empty));

        Assert.Equal("The order id is required", ex.Message);
        Assert.Null(payment.PedidoId);
    }

    // ---------- Revertir ----------

    [Fact]
    public void Revertir_ApprovedPaymentWithoutOrder_SetsRevertedStatusAndReason()
    {
        var payment = CreateApprovedPayment();

        payment.Revertir("order could not be created");

        Assert.Equal(PaymentStatus.Revertido, payment.Estado);
        Assert.Equal("order could not be created", payment.Motivo);
        Assert.Equal("tx-123", payment.TransaccionId);
    }

    [Fact]
    public void Revertir_NewPayment_ThrowsDomainRuleException()
    {
        var payment = CreateValidPayment();

        var ex = Assert.Throws<DomainRuleException>(() => payment.Revertir("x"));

        Assert.Equal("Only an approved payment can be reverted", ex.Message);
    }

    [Fact]
    public void Revertir_RejectedPayment_ThrowsDomainRuleException()
    {
        var payment = CreateValidPayment();
        payment.Rechazar("declined");

        var ex = Assert.Throws<DomainRuleException>(() => payment.Revertir("x"));

        Assert.Equal("Only an approved payment can be reverted", ex.Message);
        Assert.Equal(PaymentStatus.Rechazado, payment.Estado);
    }

    [Fact]
    public void Revertir_ApprovedPaymentWithOrder_ThrowsDomainRuleException()
    {
        var payment = CreateApprovedPayment();
        payment.AsignarPedido(Guid.NewGuid());

        var ex = Assert.Throws<DomainRuleException>(() => payment.Revertir("x"));

        Assert.Equal("A payment that already has an order cannot be reverted", ex.Message);
        Assert.Equal(PaymentStatus.Aprobado, payment.Estado);
    }

    [Fact]
    public void Revertir_AlreadyRevertedPayment_ThrowsDomainRuleException()
    {
        var payment = CreateApprovedPayment();
        payment.Revertir("first");

        var ex = Assert.Throws<DomainRuleException>(() => payment.Revertir("second"));

        Assert.Equal("Only an approved payment can be reverted", ex.Message);
        Assert.Equal("first", payment.Motivo);
    }
}
