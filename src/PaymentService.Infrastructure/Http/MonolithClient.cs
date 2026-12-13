using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PaymentService.Application.Contracts.Monolith;
using PaymentService.Domain.Exceptions;

namespace PaymentService.Infrastructure.Http;

/// <summary>
/// HttpClient adapter to the MiApp monolith. Translates HTTP failures into domain/application exceptions.
/// </summary>
public class MonolithClient : IMonolithClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _httpClient;

    public MonolithClient(HttpClient httpClient)
        => _httpClient = httpClient;

    public async Task<PrendaDto> GetPrendaAsync(Guid prendaId, CancellationToken ct)
    {
        using var response = await SendAsync(
            () => _httpClient.GetAsync($"api/prendas/{prendaId}", ct), ct);

        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new NotFoundException("Prenda", prendaId);

        await EnsureSuccessAsync(response, ct);

        var prenda = await ReadJsonAsync<PrendaResponse>(response, ct);
        return new PrendaDto(prenda.Id, prenda.Nombre ?? string.Empty, prenda.Precio, prenda.StockDisponible);
    }

    public async Task<PedidoCreadoDto> CrearPedidoAsync(List<ItemDto> items, CancellationToken ct)
    {
        var body = new
        {
            items = items.Select(i => new { prendaId = i.PrendaId, cantidad = i.Cantidad })
        };

        using var response = await SendAsync(
            () => _httpClient.PostAsJsonAsync("api/pedidos", body, JsonOptions, ct), ct);

        await EnsureSuccessAsync(response, ct);

        var pedido = await ReadJsonAsync<CrearPedidoResponse>(response, ct);
        if (pedido.PedidoId == Guid.Empty)
            throw new ExternalServiceException("The monolith did not return a pedidoId");

        return new PedidoCreadoDto(pedido.PedidoId, pedido.Total);
    }

    // Network failure or timeout -> 503 (monolith unavailable)
    private static async Task<HttpResponseMessage> SendAsync(Func<Task<HttpResponseMessage>> send, CancellationToken ct)
    {
        try
        {
            return await send();
        }
        catch (HttpRequestException ex)
        {
            throw new ExternalServiceException("The monolith is not available", servicioNoDisponible: true, ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new ExternalServiceException("The monolith did not respond in time", servicioNoDisponible: true, ex);
        }
    }

    // 404 -> NotFound, 422 -> DomainRule, anything else (401, 5xx, ...) -> 502
    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
            return;

        var mensaje = await TryReadProblemMessageAsync(response, ct);

        switch (response.StatusCode)
        {
            case HttpStatusCode.NotFound:
                throw new DomainRuleException(mensaje ?? "The monolith could not find a requested resource");
            case HttpStatusCode.UnprocessableEntity:
                throw new DomainRuleException(mensaje ?? "The monolith rejected the request");
            default:
                throw new ExternalServiceException(
                    $"The monolith answered {(int)response.StatusCode} ({response.StatusCode})" +
                    (mensaje is null ? string.Empty : $": {mensaje}"));
        }
    }

    private static async Task<T> ReadJsonAsync<T>(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(JsonOptions, ct)
                   ?? throw new ExternalServiceException("The monolith returned an empty body");
        }
        catch (JsonException ex)
        {
            throw new ExternalServiceException("The monolith returned an invalid body", servicioNoDisponible: false, ex);
        }
    }

    // The monolith writes ProblemDetails with the message in "title" (or "detail")
    private static async Task<string?> TryReadProblemMessageAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<ProblemResponse>(JsonOptions, ct);
            return !string.IsNullOrWhiteSpace(problem?.Detail) ? problem!.Detail
                 : !string.IsNullOrWhiteSpace(problem?.Title) ? problem!.Title
                 : null;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }

    // Monolith JSON contracts (own types: no code is shared with the monolith)
    private sealed record PrendaResponse(Guid Id, string? Nombre, decimal Precio, int StockDisponible);
    private sealed record CrearPedidoResponse(bool Exito, string? Mensaje, Guid PedidoId, decimal Total);
    private sealed record ProblemResponse(string? Title, string? Detail);
}
