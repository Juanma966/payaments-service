using Microsoft.EntityFrameworkCore;
using PaymentService.Application.Contracts.Persistence;
using PaymentService.Domain.Entities;
using PaymentService.Infrastructure.Persistence.Contexts;

namespace PaymentService.Infrastructure.Repositories;

public class PaymentRepository : IPaymentRepository
{
    private readonly PaymentDbContext _context;

    public PaymentRepository(PaymentDbContext context)
        => _context = context;

    public Task<Payment?> GetByIdAsync(Guid id, CancellationToken ct)
        => _context.Payments.FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task AddAsync(Payment payment, CancellationToken ct)
        => await _context.Payments.AddAsync(payment, ct);
}
