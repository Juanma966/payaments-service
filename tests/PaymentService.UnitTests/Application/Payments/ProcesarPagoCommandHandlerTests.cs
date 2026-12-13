using NSubstitute;
using NSubstitute.ExceptionExtensions;
using PaymentService.Application.Contracts.Monolith;
using PaymentService.Application.Contracts.Payments;
using PaymentService.Application.Contracts.Persistence;
using PaymentService.Application.Features.Payments.Commands.ProcesarPago;
using PaymentService.Domain.Entities;
using PaymentService.Domain.Enums;
using PaymentService.Domain.Exceptions;

namespace PaymentService.UnitTests.Application.Payments;

public class ProcesarPagoCommandHandlerTests
{
    private const string CardNumber = "4111111111111234";

    private readonly IMonolithClient _monolith = Substitute.For<IMonolithClient>();
    private readonly IPaymentGateway _gateway = Substitute.For<IPaymentGateway>();
    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly ProcesarPagoCommandHandler _sut;

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _prendaA = Guid.NewGuid();
    private readonly Guid _prendaB = Guid.NewGuid();

    public ProcesarPagoCommandHandlerTests()
    {
        _sut = new ProcesarPagoCommandHandler(_monolith, _gateway, _payments, _unitOfWork);
    }

    private ProcesarPagoCommand BuildCommand(params ItemDto[] items) => new()
    {
        Items = items.ToList(),
        NumeroTarjeta = CardNumber,
        Cvv = "123",
        UsuarioId = _userId
    };

    private void GivenPrenda(Guid id, decimal price, int stock, string name = "Shirt")
        => _monolith.GetPrendaAsync(id, Arg.Any<CancellationToken>())
            .Returns(new PrendaDto(id, name, price, stock));

    private Payment? CaptureAddedPayment()
    {
        var call = _payments.ReceivedCalls().SingleOrDefault(c => c.GetMethodInfo().Name == nameof(IPaymentRepository.AddAsync));
        return call?.GetArguments()[0] as Payment;
    }

    // ---------- Happy path ----------

    [Fact]
    public async Task Handle_GatewayApprovesAndOrderCreated_PersistsApprovedPaymentLinkedToOrder()
    {
        // Arrange
        GivenPrenda(_prendaA, price: 100m, stock: 10);
        GivenPrenda(_prendaB, price: 25.5m, stock: 10);
        var command = BuildCommand(new ItemDto(_prendaA, 2), new ItemDto(_prendaB, 1));
        const decimal expectedTotal = 225.5m;
        var orderId = Guid.NewGuid();

        _gateway.Cobrar(expectedTotal, CardNumber).Returns(new GatewayResult(true, "tx-1", null));
        _monolith.CrearPedidoAsync(Arg.Any<List<ItemDto>>(), Arg.Any<CancellationToken>())
            .Returns(new PedidoCreadoDto(orderId, expectedTotal));

        // Act
        var response = await _sut.Handle(command, CancellationToken.None);

        // Assert
        Assert.Equal("Aprobado", response.Estado);
        Assert.Equal(expectedTotal, response.Monto);
        Assert.Equal("tx-1", response.TransaccionId);
        Assert.Equal(orderId, response.PedidoId);
        Assert.Null(response.Motivo);

        var saved = CaptureAddedPayment();
        Assert.NotNull(saved);
        Assert.Equal(response.PaymentId, saved!.Id);
        Assert.Equal(_userId, saved.UsuarioId);
        Assert.Equal("1234", saved.UltimosDigitos);
        Assert.Equal(PaymentStatus.Aprobado, saved.Estado);
        Assert.Equal(orderId, saved.PedidoId);

        _gateway.Received(1).Cobrar(expectedTotal, CardNumber);
        await _monolith.Received(1).CrearPedidoAsync(command.Items, Arg.Any<CancellationToken>());
        await _payments.Received(1).AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_GatewayApproves_ChargesBeforeCreatingOrderAndPersistsAfterOrder()
    {
        // Arrange
        GivenPrenda(_prendaA, price: 10m, stock: 5);
        var command = BuildCommand(new ItemDto(_prendaA, 1));
        _gateway.Cobrar(Arg.Any<decimal>(), Arg.Any<string>()).Returns(new GatewayResult(true, "tx-1", null));
        _monolith.CrearPedidoAsync(Arg.Any<List<ItemDto>>(), Arg.Any<CancellationToken>())
            .Returns(new PedidoCreadoDto(Guid.NewGuid(), 10m));

        // Act
        await _sut.Handle(command, CancellationToken.None);

        // Assert
        Received.InOrder(() =>
        {
            _monolith.GetPrendaAsync(_prendaA, Arg.Any<CancellationToken>());
            _gateway.Cobrar(10m, CardNumber);
            _monolith.CrearPedidoAsync(command.Items, Arg.Any<CancellationToken>());
            _payments.AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
            _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task Handle_SamePrendaInSeveralItems_QueriesMonolithOnceAndSumsQuantity()
    {
        // Arrange
        GivenPrenda(_prendaA, price: 10m, stock: 5);
        var command = BuildCommand(new ItemDto(_prendaA, 2), new ItemDto(_prendaA, 3));
        _gateway.Cobrar(Arg.Any<decimal>(), Arg.Any<string>()).Returns(new GatewayResult(true, "tx-1", null));
        _monolith.CrearPedidoAsync(Arg.Any<List<ItemDto>>(), Arg.Any<CancellationToken>())
            .Returns(new PedidoCreadoDto(Guid.NewGuid(), 50m));

        // Act
        var response = await _sut.Handle(command, CancellationToken.None);

        // Assert
        Assert.Equal(50m, response.Monto);
        await _monolith.Received(1).GetPrendaAsync(_prendaA, Arg.Any<CancellationToken>());
        _gateway.Received(1).Cobrar(50m, CardNumber);
    }

    [Fact]
    public async Task Handle_CancellationTokenProvided_ForwardsItToCollaborators()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        var token = cts.Token;
        GivenPrenda(_prendaA, price: 10m, stock: 5);
        var command = BuildCommand(new ItemDto(_prendaA, 1));
        _gateway.Cobrar(Arg.Any<decimal>(), Arg.Any<string>()).Returns(new GatewayResult(true, "tx-1", null));
        _monolith.CrearPedidoAsync(Arg.Any<List<ItemDto>>(), Arg.Any<CancellationToken>())
            .Returns(new PedidoCreadoDto(Guid.NewGuid(), 10m));

        // Act
        await _sut.Handle(command, token);

        // Assert
        await _monolith.Received(1).GetPrendaAsync(_prendaA, token);
        await _monolith.Received(1).CrearPedidoAsync(command.Items, token);
        await _payments.Received(1).AddAsync(Arg.Any<Payment>(), token);
        await _unitOfWork.Received(1).SaveChangesAsync(token);
    }

    // ---------- Stock ----------

    [Fact]
    public async Task Handle_InsufficientStock_ThrowsDomainRuleExceptionWithoutCharging()
    {
        // Arrange
        GivenPrenda(_prendaA, price: 10m, stock: 4, name: "Jacket");
        var command = BuildCommand(new ItemDto(_prendaA, 3), new ItemDto(_prendaA, 2));

        // Act
        var ex = await Assert.ThrowsAsync<DomainRuleException>(() => _sut.Handle(command, CancellationToken.None));

        // Assert
        Assert.Equal("Not enough stock for 'Jacket': requested 5, available 4", ex.Message);
        _gateway.DidNotReceiveWithAnyArgs().Cobrar(default, default!);
        await _monolith.DidNotReceiveWithAnyArgs().CrearPedidoAsync(default!, default);
        await _payments.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task Handle_StockExactlyEqualToQuantity_Succeeds()
    {
        // Arrange
        GivenPrenda(_prendaA, price: 10m, stock: 3);
        var command = BuildCommand(new ItemDto(_prendaA, 3));
        _gateway.Cobrar(Arg.Any<decimal>(), Arg.Any<string>()).Returns(new GatewayResult(true, "tx-1", null));
        _monolith.CrearPedidoAsync(Arg.Any<List<ItemDto>>(), Arg.Any<CancellationToken>())
            .Returns(new PedidoCreadoDto(Guid.NewGuid(), 30m));

        // Act
        var response = await _sut.Handle(command, CancellationToken.None);

        // Assert
        Assert.Equal("Aprobado", response.Estado);
        Assert.Equal(30m, response.Monto);
    }

    // ---------- Monolith lookup failures ----------

    [Fact]
    public async Task Handle_PrendaNotFoundInMonolith_PropagatesNotFoundExceptionWithoutCharging()
    {
        // Arrange
        _monolith.GetPrendaAsync(_prendaA, Arg.Any<CancellationToken>())
            .ThrowsAsync(new NotFoundException("Prenda", _prendaA));
        var command = BuildCommand(new ItemDto(_prendaA, 1));

        // Act & Assert
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.Handle(command, CancellationToken.None));
        _gateway.DidNotReceiveWithAnyArgs().Cobrar(default, default!);
        await _payments.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await _unitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task Handle_MonolithUnavailableOnLookup_PropagatesExternalServiceExceptionWithoutCharging()
    {
        // Arrange
        _monolith.GetPrendaAsync(_prendaA, Arg.Any<CancellationToken>())
            .ThrowsAsync(new ExternalServiceException("down", servicioNoDisponible: true));
        var command = BuildCommand(new ItemDto(_prendaA, 1));

        // Act
        var ex = await Assert.ThrowsAsync<ExternalServiceException>(() => _sut.Handle(command, CancellationToken.None));

        // Assert
        Assert.True(ex.ServicioNoDisponible);
        _gateway.DidNotReceiveWithAnyArgs().Cobrar(default, default!);
        await _payments.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Fact]
    public async Task Handle_FreeItems_ThrowsDomainRuleExceptionBeforeCharging()
    {
        // Arrange: total = 0 makes Payment.Create reject the amount
        GivenPrenda(_prendaA, price: 0m, stock: 5);
        var command = BuildCommand(new ItemDto(_prendaA, 1));

        // Act
        var ex = await Assert.ThrowsAsync<DomainRuleException>(() => _sut.Handle(command, CancellationToken.None));

        // Assert
        Assert.Equal("The amount must be greater than zero", ex.Message);
        _gateway.DidNotReceiveWithAnyArgs().Cobrar(default, default!);
    }

    // ---------- Gateway rejection ----------

    [Fact]
    public async Task Handle_GatewayRejects_PersistsRejectedPaymentAndDoesNotCreateOrder()
    {
        // Arrange
        GivenPrenda(_prendaA, price: 40m, stock: 5);
        var command = BuildCommand(new ItemDto(_prendaA, 2));
        _gateway.Cobrar(80m, CardNumber).Returns(new GatewayResult(false, null, "Insufficient funds"));

        // Act
        var response = await _sut.Handle(command, CancellationToken.None);

        // Assert
        Assert.Equal("Rechazado", response.Estado);
        Assert.Equal(80m, response.Monto);
        Assert.Equal("Insufficient funds", response.Motivo);
        Assert.Null(response.TransaccionId);
        Assert.Null(response.PedidoId);

        var saved = CaptureAddedPayment();
        Assert.NotNull(saved);
        Assert.Equal(PaymentStatus.Rechazado, saved!.Estado);
        Assert.Equal(response.PaymentId, saved.Id);

        await _monolith.DidNotReceiveWithAnyArgs().CrearPedidoAsync(default!, default);
        await _payments.Received(1).AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_GatewayRejectsWithoutReason_UsesDefaultReason()
    {
        // Arrange
        GivenPrenda(_prendaA, price: 40m, stock: 5);
        var command = BuildCommand(new ItemDto(_prendaA, 1));
        _gateway.Cobrar(Arg.Any<decimal>(), Arg.Any<string>()).Returns(new GatewayResult(false, null, null));

        // Act
        var response = await _sut.Handle(command, CancellationToken.None);

        // Assert
        Assert.Equal("Rechazado", response.Estado);
        Assert.Equal("Payment rejected", response.Motivo);
    }

    // ---------- Order creation failures (compensation) ----------

    public static IEnumerable<object[]> CompensableOrderFailures() => new[]
    {
        new object[] { new ExternalServiceException("monolith 502") },
        new object[] { new ExternalServiceException("monolith timeout", servicioNoDisponible: true) },
        new object[] { new DomainRuleException("stock changed") },
        new object[] { new NotFoundException("Prenda", Guid.Empty) },
        new object[] { new HttpRequestException("socket closed") },
        new object[] { new TaskCanceledException("http client timeout") },
        new object[] { new OperationCanceledException("request aborted") },
        new object[] { new InvalidOperationException("unexpected failure") }
    };

    [Theory]
    [MemberData(nameof(CompensableOrderFailures))]
    public async Task Handle_OrderCreationFails_RefundsPersistsRevertedPaymentAndThrowsExternalServiceException(Exception failure)
    {
        // Arrange
        GivenPrenda(_prendaA, price: 10m, stock: 5);
        var command = BuildCommand(new ItemDto(_prendaA, 1));
        _gateway.Cobrar(Arg.Any<decimal>(), Arg.Any<string>()).Returns(new GatewayResult(true, "tx-1", null));
        _monolith.CrearPedidoAsync(Arg.Any<List<ItemDto>>(), Arg.Any<CancellationToken>()).ThrowsAsync(failure);

        // Act
        var ex = await Assert.ThrowsAsync<ExternalServiceException>(() => _sut.Handle(command, CancellationToken.None));

        // Assert
        var saved = CaptureAddedPayment();
        Assert.NotNull(saved);
        Assert.Equal(PaymentStatus.Revertido, saved!.Estado);
        Assert.Equal("tx-1", saved.TransaccionId);
        Assert.Null(saved.PedidoId);
        Assert.Equal($"Order could not be created: {failure.Message}", saved.Motivo);

        Assert.False(ex.ServicioNoDisponible);
        Assert.Contains(saved.Id.ToString(), ex.Message);
        Assert.Contains(failure.Message, ex.Message);
        Assert.Same(failure, ex.InnerException);

        _gateway.Received(1).Reembolsar("tx-1");
        await _payments.Received(1).AddAsync(saved, CancellationToken.None);
        await _unitOfWork.Received(1).SaveChangesAsync(CancellationToken.None);
        Received.InOrder(() =>
        {
            _gateway.Reembolsar("tx-1");
            _payments.AddAsync(saved, CancellationToken.None);
            _unitOfWork.SaveChangesAsync(CancellationToken.None);
        });
    }

    [Fact]
    public async Task Handle_OrderCreationFailsWithCancelledToken_StillPersistsCompensationWithNoneToken()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        GivenPrenda(_prendaA, price: 10m, stock: 5);
        var command = BuildCommand(new ItemDto(_prendaA, 1));
        _gateway.Cobrar(Arg.Any<decimal>(), Arg.Any<string>()).Returns(new GatewayResult(true, "tx-1", null));
        _monolith.CrearPedidoAsync(Arg.Any<List<ItemDto>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ExternalServiceException("down", servicioNoDisponible: true));

        // Act
        await Assert.ThrowsAsync<ExternalServiceException>(() => _sut.Handle(command, cts.Token));

        // Assert
        await _payments.Received(1).AddAsync(Arg.Any<Payment>(), CancellationToken.None);
        await _unitOfWork.Received(1).SaveChangesAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Handle_OrderCreationCancelledByCallerToken_StillRefundsAndPersistsWithNoneToken()
    {
        // Arrange: the caller's token is cancelled while the order is being created
        using var cts = new CancellationTokenSource();
        GivenPrenda(_prendaA, price: 10m, stock: 5);
        var command = BuildCommand(new ItemDto(_prendaA, 1));
        _gateway.Cobrar(Arg.Any<decimal>(), Arg.Any<string>()).Returns(new GatewayResult(true, "tx-1", null));
        _monolith.CrearPedidoAsync(Arg.Any<List<ItemDto>>(), Arg.Any<CancellationToken>())
            .Returns<Task<PedidoCreadoDto>>(_ =>
            {
                cts.Cancel();
                throw new OperationCanceledException(cts.Token);
            });

        // Act
        var ex = await Assert.ThrowsAsync<ExternalServiceException>(() => _sut.Handle(command, cts.Token));

        // Assert
        Assert.IsAssignableFrom<OperationCanceledException>(ex.InnerException);
        _gateway.Received(1).Reembolsar("tx-1");
        var saved = CaptureAddedPayment();
        Assert.Equal(PaymentStatus.Revertido, saved!.Estado);
        await _payments.Received(1).AddAsync(saved, CancellationToken.None);
        await _unitOfWork.Received(1).SaveChangesAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Handle_OrderCreationFailsAndRefundFails_PersistsRevertedPaymentFlaggedForAttention()
    {
        // Arrange
        GivenPrenda(_prendaA, price: 10m, stock: 5);
        var command = BuildCommand(new ItemDto(_prendaA, 1));
        var orderFailure = new HttpRequestException("socket closed");
        _gateway.Cobrar(Arg.Any<decimal>(), Arg.Any<string>()).Returns(new GatewayResult(true, "tx-1", null));
        _gateway.When(g => g.Reembolsar(Arg.Any<string>())).Do(_ => throw new InvalidOperationException("gateway down"));
        _monolith.CrearPedidoAsync(Arg.Any<List<ItemDto>>(), Arg.Any<CancellationToken>()).ThrowsAsync(orderFailure);

        // Act
        var ex = await Assert.ThrowsAsync<ExternalServiceException>(() => _sut.Handle(command, CancellationToken.None));

        // Assert: the record is never lost, even when the refund fails
        var saved = CaptureAddedPayment();
        Assert.NotNull(saved);
        Assert.Equal(PaymentStatus.Revertido, saved!.Estado);
        Assert.Equal("tx-1", saved.TransaccionId);
        Assert.Contains("Refund FAILED", saved.Motivo);
        Assert.Contains("gateway down", saved.Motivo);

        Assert.Contains("refund", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("failed", ex.Message);
        Assert.Contains("gateway down", ex.Message);
        Assert.Contains("tx-1", ex.Message);
        Assert.Same(orderFailure, ex.InnerException);

        _gateway.Received(1).Reembolsar("tx-1");
        await _payments.Received(1).AddAsync(saved, CancellationToken.None);
        await _unitOfWork.Received(1).SaveChangesAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Handle_OrderCreated_DoesNotRefund()
    {
        // Arrange
        GivenPrenda(_prendaA, price: 10m, stock: 5);
        var command = BuildCommand(new ItemDto(_prendaA, 1));
        _gateway.Cobrar(Arg.Any<decimal>(), Arg.Any<string>()).Returns(new GatewayResult(true, "tx-1", null));
        _monolith.CrearPedidoAsync(Arg.Any<List<ItemDto>>(), Arg.Any<CancellationToken>())
            .Returns(new PedidoCreadoDto(Guid.NewGuid(), 10m));

        // Act
        await _sut.Handle(command, CancellationToken.None);

        // Assert
        _gateway.DidNotReceiveWithAnyArgs().Reembolsar(default!);
    }

    // ---------- Gateway contract violation ----------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Handle_GatewayApprovesWithoutTransactionId_PersistsRejectedRecordAndThrowsExternalServiceException(string? transactionId)
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        GivenPrenda(_prendaA, price: 10m, stock: 5);
        var command = BuildCommand(new ItemDto(_prendaA, 1));
        _gateway.Cobrar(Arg.Any<decimal>(), Arg.Any<string>()).Returns(new GatewayResult(true, transactionId, null));

        // Act
        var ex = await Assert.ThrowsAsync<ExternalServiceException>(() => _sut.Handle(command, cts.Token));

        // Assert
        var saved = CaptureAddedPayment();
        Assert.NotNull(saved);
        Assert.Equal(PaymentStatus.Rechazado, saved!.Estado);
        Assert.Null(saved.TransaccionId);
        Assert.Contains("without a transaction id", saved.Motivo);
        Assert.Contains(saved.Id.ToString(), ex.Message);
        Assert.Contains("without a transaction id", ex.Message);
        Assert.False(ex.ServicioNoDisponible);

        await _payments.Received(1).AddAsync(saved, CancellationToken.None);
        await _unitOfWork.Received(1).SaveChangesAsync(CancellationToken.None);
        await _monolith.DidNotReceiveWithAnyArgs().CrearPedidoAsync(default!, default);
        _gateway.DidNotReceiveWithAnyArgs().Reembolsar(default!);
    }

    // ---------- Input edge cases (normally blocked by the validator) ----------

    [Fact]
    public async Task Handle_CardNumberShorterThanFourDigits_ThrowsArgumentOutOfRangeException()
    {
        // The handler relies on the validation pipeline; called directly it slices [^4..] without a guard.
        GivenPrenda(_prendaA, price: 10m, stock: 5);
        var command = BuildCommand(new ItemDto(_prendaA, 1));
        command.NumeroTarjeta = "123";

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => _sut.Handle(command, CancellationToken.None));
        _gateway.DidNotReceiveWithAnyArgs().Cobrar(default, default!);
    }
}
