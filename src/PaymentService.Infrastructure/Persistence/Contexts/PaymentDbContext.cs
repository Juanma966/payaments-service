using Microsoft.EntityFrameworkCore;
using PaymentService.Application.Contracts.Persistence;
using PaymentService.Domain.Entities;

namespace PaymentService.Infrastructure.Persistence.Contexts;

// DbContext already exposes SaveChangesAsync, so it is the Unit of Work
public class PaymentDbContext : DbContext, IUnitOfWork
{
    public PaymentDbContext(DbContextOptions<PaymentDbContext> options) : base(options) { }

    public DbSet<Payment> Payments { get; set; } = null!;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Applies every IEntityTypeConfiguration<T> in this assembly
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PaymentDbContext).Assembly);

        base.OnModelCreating(modelBuilder);
    }
}
