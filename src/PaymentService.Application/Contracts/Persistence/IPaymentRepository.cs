using PaymentService.Domain.Entities;

namespace PaymentService.Application.Contracts.Persistence;

public interface IPaymentRepository
{
    Task<Payment?> GetByIdAsync(Guid id, CancellationToken ct);
    Task AddAsync(Payment payment, CancellationToken ct);
}
