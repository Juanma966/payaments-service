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
    public void Create_ValidArguments_StartsInPendingStatus()
    {
        var payment = CreateValidPayment();

        Assert.Equal(PaymentStatus.Pendiente, payment.Estado);
        Assert.True(Enum.IsDefined(payment.Estado));
    }

    [Fact]
    public void PaymentStatus_ExistingNumericValues_AreUnchanged()
    {
        Assert.Equal(0, (int)PaymentStatus.Pendiente);
        Assert.Equal(1, (int)PaymentStatus.Aprobado);
        Assert.Equal(2, (int)PaymentStatus.Rechazado);
        Assert.Equal(3, (int)PaymentStatus.Revertido);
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
        Assert.Equal(PaymentStatus.Pendiente, payment.Estado);
        Assert.Null(payment.TransaccionId);
    }

    [Fact]
    public void Aprobar_RejectedPayment_ThrowsDomainRuleExceptionAndKeepsState()
    {
        var payment = CreateValidPayment();
        payment.Rechazar("insufficient funds");

        var ex = Assert.Throws<DomainRuleException>(() => payment.Aprobar("tx-1"));

        Assert.Equal("Only a pending payment can be approved (current status: Rechazado)", ex.Message);
        Assert.Equal(PaymentStatus.Rechazado, payment.Estado);
        Assert.Null(payment.TransaccionId);
        Assert.Equal("insufficient funds", payment.Motivo);
    }

    [Fact]
    public void Aprobar_RevertedPayment_ThrowsDomainRuleExceptionAndKeepsState()
    {
        var payment = CreateApprovedPayment();
        payment.Revertir("order failed");

        var ex = Assert.Throws<DomainRuleException>(() => payment.Aprobar("tx-2"));

        Assert.Equal("Only a pending payment can be approved (current status: Revertido)", ex.Message);
        Assert.Equal(PaymentStatus.Revertido, payment.Estado);
        Assert.Equal("tx-123", payment.TransaccionId);
        Assert.Equal("order failed", payment.Motivo);
    }

    [Fact]
    public void Aprobar_AlreadyApprovedPayment_ThrowsDomainRuleExceptionAndKeepsTransactionId()
    {
        var payment = CreateApprovedPayment();

        var ex = Assert.Throws<DomainRuleException>(() => payment.Aprobar("tx-other"));

        Assert.Equal("Only a pending payment can be approved (current status: Aprobado)", ex.Message);
        Assert.Equal(PaymentStatus.Aprobado, payment.Estado);
        Assert.Equal("tx-123", payment.TransaccionId);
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

        Assert.Equal("Only a pending payment can be rejected (current status: Aprobado)", ex.Message);
        Assert.Equal(PaymentStatus.Aprobado, payment.Estado);
        Assert.Null(payment.Motivo);
    }

    [Fact]
    public void Rechazar_RevertedPayment_ThrowsDomainRuleExceptionAndKeepsState()
    {
        var payment = CreateApprovedPayment();
        payment.Revertir("order failed");

        var ex = Assert.Throws<DomainRuleException>(() => payment.Rechazar("rejected after revert"));

        Assert.Equal("Only a pending payment can be rejected (current status: Revertido)", ex.Message);
        Assert.Equal(PaymentStatus.Revertido, payment.Estado);
        Assert.Equal("order failed", payment.Motivo);
    }

    [Fact]
    public void Rechazar_AlreadyRejectedPayment_ThrowsDomainRuleExceptionAndKeepsReason()
    {
        var payment = CreateValidPayment();
        payment.Rechazar("first");

        var ex = Assert.Throws<DomainRuleException>(() => payment.Rechazar("second"));

        Assert.Equal("Only a pending payment can be rejected (current status: Rechazado)", ex.Message);
        Assert.Equal(PaymentStatus.Rechazado, payment.Estado);
        Assert.Equal("first", payment.Motivo);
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

        Assert.Equal("Only an approved payment can be reverted (current status: Pendiente)", ex.Message);
        Assert.Equal(PaymentStatus.Pendiente, payment.Estado);
    }

    [Fact]
    public void Revertir_RejectedPayment_ThrowsDomainRuleException()
    {
        var payment = CreateValidPayment();
        payment.Rechazar("declined");

        var ex = Assert.Throws<DomainRuleException>(() => payment.Revertir("x"));

        Assert.Equal("Only an approved payment can be reverted (current status: Rechazado)", ex.Message);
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

        Assert.Equal("Only an approved payment can be reverted (current status: Revertido)", ex.Message);
        Assert.Equal("first", payment.Motivo);
    }
}
