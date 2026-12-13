using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PaymentService.Infrastructure.Persistence.Contexts;

// Used only by "dotnet ef" so migrations do not need Jwt:Key (Program.cs fails fast without it)
public class PaymentDbContextFactory : IDesignTimeDbContextFactory<PaymentDbContext>
{
    public PaymentDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<PaymentDbContext>()
            .UseSqlite("Data Source=payments.db")
            .Options;

        return new PaymentDbContext(options);
    }
}
