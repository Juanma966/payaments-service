using System.Security.Claims;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PaymentService.Application.Features.Payments.Commands.ProcesarPago;
using PaymentService.Application.Features.Payments.Queries.ObtenerPagoPorId;

namespace PaymentService.WebApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class PaymentsController : ControllerBase
{
    private readonly IMediator _mediator;

    public PaymentsController(IMediator mediator)
    {
        _mediator = mediator;
    }

    [HttpPost]
    [ProducesResponseType(typeof(ProcesarPagoResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<ProcesarPagoResponse>> Procesar(
        [FromBody] ProcesarPagoCommand command,
        CancellationToken cancellationToken)
    {
        command.UsuarioId = GetUsuarioId();

        var resultado = await _mediator.Send(command, cancellationToken);
        return CreatedAtAction(nameof(ObtenerPorId), new { id = resultado.PaymentId }, resultado);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ObtenerPagoPorIdResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ObtenerPagoPorIdResponse>> ObtenerPorId(Guid id, CancellationToken cancellationToken)
    {
        var query = new ObtenerPagoPorIdQuery { Id = id, UsuarioId = GetUsuarioId() };

        var resultado = await _mediator.Send(query, cancellationToken);
        return Ok(resultado);
    }

    private Guid GetUsuarioId()
        => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
