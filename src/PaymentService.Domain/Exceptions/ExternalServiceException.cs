namespace PaymentService.Domain.Exceptions;

/// <summary>
/// The monolith failed (502) or could not be reached at all (503).
/// Not a DomainException on purpose: it must not be mapped to 422.
/// </summary>
public class ExternalServiceException : Exception
{
    /// <summary>True when the monolith is down or timed out (503); false when it answered with an error (502).</summary>
    public bool ServicioNoDisponible { get; }

    public ExternalServiceException(string mensaje)
        : this(mensaje, servicioNoDisponible: false) { }

    public ExternalServiceException(string mensaje, bool servicioNoDisponible, Exception? innerException = null)
        : base(mensaje, innerException)
    {
        ServicioNoDisponible = servicioNoDisponible;
    }
}
