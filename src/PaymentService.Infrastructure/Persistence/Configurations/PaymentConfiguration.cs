using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PaymentService.Domain.Entities;

namespace PaymentService.Infrastructure.Persistence.Configurations;

public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments");

        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever(); // Guid generated in the domain

        builder.Property(p => p.UsuarioId).IsRequired();
        builder.HasIndex(p => p.UsuarioId);

        builder.Property(p => p.Monto).HasPrecision(18, 2);

        // Never the full card number: only the last 4 digits
        builder.Property(p => p.UltimosDigitos)
               .HasMaxLength(4)
               .IsRequired();

        // Store the enum as readable text, not as a number
        builder.Property(p => p.Estado)
               .HasConversion<string>()
               .HasMaxLength(20)
               .IsRequired();

        builder.Property(p => p.TransaccionId).HasMaxLength(100);
        builder.Property(p => p.Motivo).HasMaxLength(500);
        builder.Property(p => p.Fecha).IsRequired();
    }
}
