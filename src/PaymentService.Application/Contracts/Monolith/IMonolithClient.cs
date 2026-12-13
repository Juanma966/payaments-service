namespace PaymentService.Application.Contracts.Monolith;

/// <summary>
/// Port to the MiApp monolith. The HttpClient implementation lives in Infrastructure.
/// </summary>
public interface IMonolithClient
{
    Task<PrendaDto> GetPrendaAsync(Guid prendaId, CancellationToken ct);
    Task<PedidoCreadoDto> CrearPedidoAsync(List<ItemDto> items, CancellationToken ct);
}
