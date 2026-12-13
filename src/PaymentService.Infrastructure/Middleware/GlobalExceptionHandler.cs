using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using PaymentService.Domain.Exceptions;

namespace PaymentService.Infrastructure.Middleware;

public class GlobalExceptionHandler : IExceptionHandler
{
    private const string ProblemJson = "application/problem+json";

    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
        => _logger = logger;

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        // 1. Always log the full exception before responding
        _logger.LogError(exception, "Unhandled exception: {Message}", exception.Message);

        // 2. Validation errors -> 400 with the "errors" field grouped by property
        if (exception is ValidationException validationException)
        {
            var errors = validationException.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());

            httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
            await httpContext.Response.WriteAsJsonAsync(
                new ValidationProblemDetails(errors)
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Validation failed",
                    Instance = httpContext.Request.Path
                },
                options: null,
                contentType: ProblemJson,
                cancellationToken: cancellationToken);
            return true;
        }

        // 3. Map exception type -> HTTP status + title
        //    NotFoundException must go before DomainException (it inherits from it)
        var (statusCode, title) = exception switch
        {
            ExternalServiceException { ServicioNoDisponible: true } => (StatusCodes.Status503ServiceUnavailable, exception.Message),
            ExternalServiceException => (StatusCodes.Status502BadGateway, exception.Message),
            NotFoundException => (StatusCodes.Status404NotFound, exception.Message),
            DomainException => (StatusCodes.Status422UnprocessableEntity, exception.Message),
            _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred")
        };

        // 4. Write the response as RFC 7807 ProblemDetails
        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Status = statusCode,
                Title = title,
                Instance = httpContext.Request.Path
            },
            options: null,
            contentType: ProblemJson,
            cancellationToken: cancellationToken);

        // 5. true = handled, the framework will not look for another handler
        return true;
    }
}
