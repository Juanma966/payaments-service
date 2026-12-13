using NSubstitute;
using PaymentService.Application.Contracts.Persistence;
using PaymentService.Application.Features.Payments.Queries.ObtenerPagoPorId;
using PaymentService.Domain.Entities;
using PaymentService.Domain.Exceptions;

namespace PaymentService.UnitTests.Application.Payments;

public class ObtenerPagoPorIdQueryHandlerTests
{
    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();
    private readonly ObtenerPagoPorIdQueryHandler _sut;
    private readonly Guid _userId = Guid.NewGuid();

    public ObtenerPagoPorIdQueryHandlerTests()
    {
        _sut = new ObtenerPagoPorIdQueryHandler(_payments);
    }

    [Fact]
    public async Task Handle_PaymentExistsAndBelongsToUser_ReturnsMappedResponse()
    {
        // Arrange
        var payment = Payment.Create(_userId, 99.99m, "4321");
        payment.Aprobar("tx-42");
        var orderId = Guid.NewGuid();
        payment.AsignarPedido(orderId);
        _payments.GetByIdAsync(payment.Id, Arg.Any<CancellationToken>()).Returns(payment);

        // Act
        var response = await _sut.Handle(
            new ObtenerPagoPorIdQuery { Id = payment.Id, UsuarioId = _userId }, CancellationToken.None);

        // Assert
        Assert.Equal(payment.Id, response.PaymentId);
        Assert.Equal("Aprobado", response.Estado);
        Assert.Equal(99.99m, response.Monto);
        Assert.Equal("4321", response.UltimosDigitos);
        Assert.Equal("tx-42", response.TransaccionId);
        Assert.Equal(orderId, response.PedidoId);
        Assert.Null(response.Motivo);
        Assert.Equal(payment.Fecha, response.Fecha);
    }

    [Fact]
    public async Task Handle_RejectedPayment_ReturnsReasonAndRejectedStatus()
    {
        // Arrange
        var payment = Payment.Create(_userId, 10m, "0001");
        payment.Rechazar("Insufficient funds");
        _payments.GetByIdAsync(payment.Id, Arg.Any<CancellationToken>()).Returns(payment);

        // Act
        var response = await _sut.Handle(
            new ObtenerPagoPorIdQuery { Id = payment.Id, UsuarioId = _userId }, CancellationToken.None);

        // Assert
        Assert.Equal("Rechazado", response.Estado);
        Assert.Equal("Insufficient funds", response.Motivo);
        Assert.Null(response.TransaccionId);
        Assert.Null(response.PedidoId);
    }

    [Fact]
    public async Task Handle_PaymentNotFound_ThrowsNotFoundException()
    {
        // Arrange
        var id = Guid.NewGuid();
        _payments.GetByIdAsync(id, Arg.Any<CancellationToken>()).Returns((Payment?)null);

        // Act
        var ex = await Assert.ThrowsAsync<NotFoundException>(() =>
            _sut.Handle(new ObtenerPagoPorIdQuery { Id = id, UsuarioId = _userId }, CancellationToken.None));

        // Assert
        Assert.Equal($"Payment with id {id} was not found", ex.Message);
    }

    [Fact]
    public async Task Handle_PaymentBelongsToAnotherUser_ThrowsNotFoundException()
    {
        // Arrange
        var payment = Payment.Create(Guid.NewGuid(), 10m, "1111");
        _payments.GetByIdAsync(payment.Id, Arg.Any<CancellationToken>()).Returns(payment);

        // Act
        var ex = await Assert.ThrowsAsync<NotFoundException>(() =>
            _sut.Handle(new ObtenerPagoPorIdQuery { Id = payment.Id, UsuarioId = _userId }, CancellationToken.None));

        // Assert: same message as a missing payment, so existence is not leaked
        Assert.Equal($"Payment with id {payment.Id} was not found", ex.Message);
    }

    [Fact]
    public async Task Handle_AnyRequest_ForwardsIdAndCancellationTokenToRepository()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var id = Guid.NewGuid();
        _payments.GetByIdAsync(id, cts.Token).Returns((Payment?)null);

        // Act
        await Assert.ThrowsAsync<NotFoundException>(() =>
            _sut.Handle(new ObtenerPagoPorIdQuery { Id = id, UsuarioId = _userId }, cts.Token));

        // Assert
        await _payments.Received(1).GetByIdAsync(id, cts.Token);
    }
}
