using DeviceAPI.Manager.Business.Interfaces;
using DeviceAPI.Manager.Business.Services;
using DeviceAPI.Manager.Data.Interfaces;
using DeviceAPI.Manager.Data.Repositories;
using DeviceAPI.Manager.Web.Middleware;
using DeviceAPI.Manager.Web.Services;
using Prometheus;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "Device Manager API",
        Version = "v1",
        Description = "Una API para interactuar con un microcontrolador",
    });
});

// allow cors
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        if (builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Docker"))
        {
            // Dev / Docker: permitir CORS abierto para facilitar el laboratorio
            policy.AllowAnyOrigin()
                  .AllowAnyHeader()
                  .AllowAnyMethod();
            return;
        }

        // Otros ambientes: restringir a orígenes configurados
        var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        if (allowedOrigins.Length > 0)
        {
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyHeader()
                  .AllowAnyMethod();
        }
    });
});

// // Add services to the container.
builder.Services.AddControllers();

// Register dependencies for IDeviceService and IDeviceRepository
builder.Services.AddScoped<IDeviceService, DeviceService>();
builder.Services.AddSingleton<IDeviceRepository, DeviceRepository>();

// Cliente de Split (Lab 5, feature flags): singleton porque el SDK mantiene su propia
// conexión/sincronización de larga vida. Se degrada a "apagado" sin romper el arranque
// si falta la API key (ver SplitFeatureFlagService).
builder.Services.AddSingleton<IFeatureFlagService, SplitFeatureFlagService>();


var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Docker"))
{
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI(c =>
    {
        c.SwaggerEndpoint("/swagger/v1/swagger.json", "Device Manager API V1");
        c.RoutePrefix = string.Empty;
    });
}

// Solo redirigir a HTTPS si Kestrel escucha HTTPS en este proceso. En Docker/K8s la imagen
// define ASPNETCORE_URLS=http://+:8080; el TLS lo termina ingress/load balancer.
var urls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS") ?? string.Empty;
if (urls.Contains("https://", StringComparison.OrdinalIgnoreCase))
{
    app.UseHttpsRedirection();
}

// Métricas HTTP genéricas (duración, status code, etc.) para scrape de Prometheus.
// Se registra antes que el fault injection para que los 500 simulados también se cuenten.
app.UseHttpMetrics();

app.UseCors();
app.UseMiddleware<FaultInjectionMiddleware>();
app.MapControllers();
app.MapMetrics(); // expone /metrics

app.Run();