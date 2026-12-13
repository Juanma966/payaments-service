namespace PaymentService.Application.Contracts.Monolith;

public record PrendaDto(Guid Id, string Nombre, decimal Precio, int StockDisponible);
