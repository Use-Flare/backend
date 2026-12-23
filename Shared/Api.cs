using Microsoft.OpenApi.Models;
using Serilog;
using System.Threading.RateLimiting;

public static class Api
{
    public static WebApplicationBuilder Create(string[] args, string name)
    {
        var b = WebApplication.CreateBuilder(args);
        b.Host.UseSerilog((_, log) => log.MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Fatal)
            .MinimumLevel.Override("System", Serilog.Events.LogEventLevel.Fatal)
            .WriteTo.Console());
        b.Services.AddControllers();
        b.Services.AddProblemDetails();
        b.Services.AddEndpointsApiExplorer();
        b.Services.AddSwaggerGen(o =>
        {
            o.SwaggerDoc("v1", new OpenApiInfo { Title = name, Version = "v1" });
            if (name == "Payments") return;
            o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT"
            });
            o.OperationFilter<ProtectedRoute>();
        });
        b.Services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = 429;
            o.AddPolicy("limited", c => RateLimitPartition.GetFixedWindowLimiter(
                c.Connection.RemoteIpAddress?.ToString() ?? "local",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }));
        });
        return b;
    }

    public static void Setup(this WebApplication app)
    {
        app.UseExceptionHandler(error => error.Run(c => Results.Problem(statusCode:500).ExecuteAsync(c)));
        app.UseStatusCodePages();
        app.UseSwagger();
        app.UseSwaggerUI();
        app.UseRouting();
        app.UseRateLimiter();
        app.MapGet("/health", () => new { status = "ok" });
        app.MapControllers();
        app.Logger.LogInformation("Starting {Service}", app.Environment.ApplicationName);
    }

    public static string Need(this IConfiguration config, string key) =>
        !string.IsNullOrWhiteSpace(config[key]) ? config[key]! : throw new Exception("Missing " + key);
}

public class ProtectedRoute : Swashbuckle.AspNetCore.SwaggerGen.IOperationFilter
{
    public void Apply(OpenApiOperation op, Swashbuckle.AspNetCore.SwaggerGen.OperationFilterContext context)
    {
        if (!context.ApiDescription.ActionDescriptor.EndpointMetadata.Any(x =>
            x is Microsoft.AspNetCore.Authorization.IAuthorizeData) &&
            !context.ApiDescription.RelativePath!.StartsWith("audio")) return;
        op.Security = new List<OpenApiSecurityRequirement>
        {
            new() { [new OpenApiSecurityScheme { Reference = new OpenApiReference
                { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = Array.Empty<string>() }
        };
    }
}
