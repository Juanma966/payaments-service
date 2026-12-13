using FluentValidation;
using MediatR;

namespace PaymentService.Application.Common.Behaviors;

/// <summary>
/// MediatR pipeline behavior that runs every FluentValidation validator
/// registered for the request before the handler executes.
/// </summary>
public class ValidationBehavior<TRequest, TResponse>
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly IEnumerable<IValidator<TRequest>> _validators;

    public ValidationBehavior(IEnumerable<IValidator<TRequest>> validators)
        => _validators = validators;

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        // No validators registered for this request -> continue
        if (!_validators.Any())
            return await next();

        // Run every validator and collect all failures
        var context = new ValidationContext<TRequest>(request);
        var failures = _validators
            .Select(v => v.Validate(context))
            .SelectMany(result => result.Errors)
            .Where(failure => failure is not null)
            .ToList();

        // Any failure -> stop the pipeline (GlobalExceptionHandler maps it to 400)
        if (failures.Count != 0)
            throw new ValidationException(failures);

        return await next();
    }
}
