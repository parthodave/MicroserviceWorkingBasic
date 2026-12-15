using System.Text;
using AuthService.Services;
using Microservices.Shared;

var builder = WebApplication.CreateBuilder(args);
var jwtSecret = builder.Configuration["Jwt:Secret"];
if (string.IsNullOrWhiteSpace(jwtSecret) || Encoding.UTF8.GetByteCount(jwtSecret) < 32)
{
    throw new InvalidOperationException("Configure Jwt:Secret with at least 32 UTF-8 bytes using user-secrets or an environment variable.");
}

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddServiceExceptionHandling();
builder.Services.AddSingleton(new JwtTokenService(
    jwtSecret,
    builder.Configuration["Jwt:Issuer"] ?? throw new InvalidOperationException("Jwt:Issuer is required."),
    builder.Configuration["Jwt:Audience"] ?? throw new InvalidOperationException("Jwt:Audience is required.")));

var app = builder.Build();
app.UseServiceExceptionHandling();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapControllers();
app.MapGet("/health", () => Results.Ok(new { status = "Healthy" }));

app.Run();
