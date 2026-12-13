using FluentValidation.TestHelper;
using PaymentService.Application.Contracts.Monolith;
using PaymentService.Application.Features.Payments.Commands.ProcesarPago;

namespace PaymentService.UnitTests.Application.Payments;

public class ProcesarPagoCommandValidatorTests
{
    private readonly ProcesarPagoCommandValidator _sut = new();

    private static ProcesarPagoCommand ValidCommand() => new()
    {
        Items = new List<ItemDto> { new(Guid.NewGuid(), 1) },
        NumeroTarjeta = "4111111111111111",
        Cvv = "123",
        UsuarioId = Guid.NewGuid()
    };

    [Fact]
    public void Validate_ValidCommand_HasNoErrors()
    {
        var result = _sut.TestValidate(ValidCommand());

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData("4111111111111")]        // 13 digits
    [InlineData("4111111111111111111")]  // 19 digits
    public void Validate_CardNumberAtLengthBoundaries_HasNoErrors(string cardNumber)
    {
        var command = ValidCommand();
        command.NumeroTarjeta = cardNumber;

        var result = _sut.TestValidate(command);

        result.ShouldNotHaveValidationErrorFor(x => x.NumeroTarjeta);
    }

    [Theory]
    [InlineData("123")]
    [InlineData("1234")]
    public void Validate_CvvWithThreeOrFourDigits_HasNoErrors(string cvv)
    {
        var command = ValidCommand();
        command.Cvv = cvv;

        var result = _sut.TestValidate(command);

        result.ShouldNotHaveValidationErrorFor(x => x.Cvv);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    public void Validate_QuantityAtBoundaries_HasNoErrors(int quantity)
    {
        var command = ValidCommand();
        command.Items = new List<ItemDto> { new(Guid.NewGuid(), quantity) };

        var result = _sut.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validate_EmptyItems_HasItemsError()
    {
        var command = ValidCommand();
        command.Items = new List<ItemDto>();

        var result = _sut.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Items)
            .WithErrorMessage("At least one item is required");
    }

    [Fact]
    public void Validate_NullItems_HasItemsError()
    {
        var command = ValidCommand();
        command.Items = null!;

        var result = _sut.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Items)
            .WithErrorMessage("At least one item is required");
    }

    [Fact]
    public void Validate_ItemWithEmptyPrendaId_HasPrendaIdError()
    {
        var command = ValidCommand();
        command.Items = new List<ItemDto> { new(Guid.Empty, 1) };

        var result = _sut.TestValidate(command);

        result.ShouldHaveValidationErrorFor("Items[0].PrendaId")
            .WithErrorMessage("PrendaId is required");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(101)]
    public void Validate_ItemQuantityOutOfRange_HasCantidadError(int quantity)
    {
        var command = ValidCommand();
        command.Items = new List<ItemDto> { new(Guid.NewGuid(), 1), new(Guid.NewGuid(), quantity) };

        var result = _sut.TestValidate(command);

        result.ShouldHaveValidationErrorFor("Items[1].Cantidad")
            .WithErrorMessage("Cantidad must be between 1 and 100");
        result.ShouldNotHaveValidationErrorFor("Items[0].Cantidad");
    }

    [Fact]
    public void Validate_EmptyCardNumber_HasRequiredError()
    {
        var command = ValidCommand();
        command.NumeroTarjeta = string.Empty;

        var result = _sut.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.NumeroTarjeta)
            .WithErrorMessage("NumeroTarjeta is required");
    }

    [Theory]
    [InlineData("411111111111")]          // 12 digits
    [InlineData("41111111111111111111")]  // 20 digits
    [InlineData("4111-1111-1111-1111")]
    [InlineData("4111 1111 1111 1111")]
    [InlineData("41111111111111a1")]
    public void Validate_MalformedCardNumber_HasFormatError(string cardNumber)
    {
        var command = ValidCommand();
        command.NumeroTarjeta = cardNumber;

        var result = _sut.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.NumeroTarjeta)
            .WithErrorMessage("NumeroTarjeta must contain only digits (13 to 19)");
    }

    [Fact]
    public void Validate_EmptyCvv_HasRequiredError()
    {
        var command = ValidCommand();
        command.Cvv = string.Empty;

        var result = _sut.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Cvv)
            .WithErrorMessage("Cvv is required");
    }

    [Theory]
    [InlineData("12")]
    [InlineData("12345")]
    [InlineData("12a")]
    public void Validate_MalformedCvv_HasFormatError(string cvv)
    {
        var command = ValidCommand();
        command.Cvv = cvv;

        var result = _sut.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Cvv)
            .WithErrorMessage("Cvv must contain only digits (3 to 4)");
    }

    [Fact]
    public void Validate_EmptyUserId_HasNoErrors()
    {
        // UsuarioId comes from the JWT and is not validated here; Payment.Create guards it instead.
        var command = ValidCommand();
        command.UsuarioId = Guid.Empty;

        var result = _sut.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }
}
