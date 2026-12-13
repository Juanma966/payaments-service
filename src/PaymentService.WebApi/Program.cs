using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using PaymentService.Application;
using PaymentService.Infrastructure;
using PaymentService.Infrastructure.Middleware;
using PaymentService.Infrastructure.Persistence.Contexts;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

// ── Framework ──
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    // "Authorize" button in Swagger UI to send the JWT issued by the monolith
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Paste only the token (without the word Bearer)"
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});

// ── Application: MediatR + FluentValidation + ValidationBehavior ──
builder.Services.AddApplication();

// ── Infrastructure: DbContext, repository, gateway, HTTP client to the monolith ──
builder.Services.AddInfrastructure(builder.Configuration);

// ── Global error handling ──
builder.Services
    .AddExceptionHandler<GlobalExceptionHandler>()
    .AddProblemDetails();

// ── JWT security (validate only; tokens are issued by the monolith) ──
// The key is NOT in appsettings.json: it comes from User Secrets (dev) or the Jwt__Key env variable (prod).
// It must be the SAME key as the monolith, otherwise every token is rejected with 401.
var jwtKey = config["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey) || jwtKey.Length < 32)
    throw new InvalidOperationException(
        "Missing 'Jwt:Key' (min 32 chars, same key as the monolith). Set it with: " +
        "dotnet user-secrets set \"Jwt:Key\" \"<key>\" --project src/PaymentService.WebApi");

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = config["Jwt:Issuer"],
            ValidateAudience = true,
            ValidAudience = config["Jwt:Audience"],
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
        };
    });
builder.Services.AddAuthorization();

var app = builder.Build();

// Development only: apply pending migrations
if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
    db.Database.Migrate();
}

// ── HTTP pipeline (order matters) ──
app.UseExceptionHandler();          // 1st: wraps the whole chain

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseAuthentication();            // who are you?
app.UseAuthorization();             // what can you do?
app.MapControllers();

app.Run();
