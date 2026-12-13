using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PaymentService.Application.Contracts.Monolith;
using PaymentService.Application.Contracts.Payments;
using PaymentService.Application.Contracts.Persistence;
using PaymentService.Infrastructure.Http;
using PaymentService.Infrastructure.Persistence.Contexts;
using PaymentService.Infrastructure.Repositories;
using PaymentService.Infrastructure.Services;

namespace PaymentService.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // DbContext (Scoped: one instance per HTTP request) with SQLite
        services.AddDbContext<PaymentDbContext>(options =>
            options.UseSqlite(configuration.GetConnectionString("DefaultConnection")));

        // Unit of Work = the same scoped DbContext the repositories use
        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<PaymentDbContext>());

        // Repositories (Scoped)
        services.AddScoped<IPaymentRepository, PaymentRepository>();

        // Simulated gateway (stateless)
        services.AddSingleton<IPaymentGateway, FakePaymentGateway>();

        // HTTP client to the monolith, forwarding the user's JWT
        var monolithBaseUrl = configuration["Monolith:BaseUrl"];
        if (string.IsNullOrWhiteSpace(monolithBaseUrl))
            throw new InvalidOperationException("Missing 'Monolith:BaseUrl' configuration");

        services.AddHttpContextAccessor();
        services.AddTransient<ForwardAuthorizationHandler>();

        services.AddHttpClient<IMonolithClient, MonolithClient>(client =>
        {
            client.BaseAddress = new Uri(monolithBaseUrl);
            client.Timeout = TimeSpan.FromSeconds(10);
        })
        .AddHttpMessageHandler<ForwardAuthorizationHandler>();

        return services;
    }
}
