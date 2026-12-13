namespace PaymentService.Application.Contracts.Payments;

public record GatewayResult(bool Aprobado, string? TransaccionId, string? Motivo);
