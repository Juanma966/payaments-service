using FluentValidation;

namespace PaymentService.Application.Features.Payments.Commands.ProcesarPago;

public class ProcesarPagoCommandValidator : AbstractValidator<ProcesarPagoCommand>
{
    public ProcesarPagoCommandValidator()
    {
        RuleFor(x => x.Items)
            .NotEmpty().WithMessage("At least one item is required");

        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.PrendaId)
                .NotEmpty().WithMessage("PrendaId is required");

            item.RuleFor(i => i.Cantidad)
                .InclusiveBetween(1, 100).WithMessage("Cantidad must be between 1 and 100");
        });

        RuleFor(x => x.NumeroTarjeta)
            .NotEmpty().WithMessage("NumeroTarjeta is required")
            .Matches(@"^\d{13,19}$").WithMessage("NumeroTarjeta must contain only digits (13 to 19)");

        RuleFor(x => x.Cvv)
            .NotEmpty().WithMessage("Cvv is required")
            .Matches(@"^\d{3,4}$").WithMessage("Cvv must contain only digits (3 to 4)");
    }
}
