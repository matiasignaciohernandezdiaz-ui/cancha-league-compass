using System.Text.Json;
using System.Text.Json.Serialization;
using CanchaPro.Api.Auth;
using CanchaPro.Api.Endpoints;
using CanchaPro.Api.Infrastructure;
using CanchaPro.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// Kestrel: sin cabecera "Server" (no revelar tecnología) y límite de tamaño del cuerpo.
builder.WebHost.ConfigureKestrel(k =>
{
    k.AddServerHeader = false;
    k.Limits.MaxRequestBodySize = SecurityExtensions.MaxRequestBodyBytes;
});

// JSON: camelCase, enum en kebab-case ("en-curso"), opcionales omitidos (sin null).
// Campos desconocidos → 400: evita asignación masiva de propiedades que el DTO no declara (API3:2023).
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.KebabCaseLower, allowIntegerValues: false));
    o.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    o.SerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
    o.SerializerOptions.MaxDepth = 16;
});

// Errores en formato ProblemDetails (RFC 9457) con traceId; sin detalles internos.
builder.Services.AddProblemDetails(o => o.CustomizeProblemDetails = ctx =>
    ctx.ProblemDetails.Extensions["traceId"] = ctx.HttpContext.TraceIdentifier);
builder.Services.AddExceptionHandler<UnhandledExceptionHandler>();

// CORS: solo orígenes configurados (validados al iniciar) y los métodos y cabeceras que usa la API,
// con credenciales para la cookie de refresco.
var origins = SecurityExtensions.ReadAllowedOrigins(builder.Configuration);
builder.Services.AddCors(o => o.AddPolicy("Frontend", p => p
    .WithOrigins(origins)
    .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")
    .WithHeaders("Content-Type", "Authorization", "If-Match", "X-CSRF-TOKEN")
    .WithExposedHeaders("ETag", "Retry-After")
    .AllowCredentials()
    .SetPreflightMaxAge(TimeSpan.FromMinutes(10))));

builder.Services.AddApiSecurity(builder.Configuration);
SecurityExtensions.ValidateAllowedHosts(builder.Configuration, builder.Environment);
var behindProxy = builder.Services.AddTrustedProxies(builder.Configuration);
builder.Services.AddInfrastructure(builder.Configuration);
// JWT (HS256, issuer/audience/expiración/firma validados) + usuario actual leído de la BD.
builder.Services.AddApiAuthentication(builder.Configuration);

var app = builder.Build();

// Comando de consola: crea el primer administrador y termina (no inicia el servidor web).
if (args.Length > 0 && args[0] == AdminCli.Command)
{
    Environment.ExitCode = await AdminCli.RunAsync(app.Services);
    return;
}

// Primero: la IP y el esquema reales (solo desde proxies de confianza) los usan todos los demás.
if (behindProxy) app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSecurityHeaders();
if (!app.Environment.IsDevelopment()) app.UseHsts();
app.UseHttpsRedirection();
app.UseCors("Frontend");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok" })).ExcludeFromDescription();

app.MapGroup("/api/v1").MapAuth().MapSeasons().MapTeams().MapPlayers().MapTournaments().MapMatches().MapStatistics().MapDiscipline().MapUsers().MapNotifications();

await app.RunAsync();

public partial class Program;
