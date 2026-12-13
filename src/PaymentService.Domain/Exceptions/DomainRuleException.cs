namespace PaymentService.Domain.Exceptions;

public class DomainRuleException : DomainException
{
    public DomainRuleException(string message) : base(message) { }
}
