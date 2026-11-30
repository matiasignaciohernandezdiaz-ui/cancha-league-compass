using System.Threading.RateLimiting;

namespace CanchaPro.Api.Infrastructure;

/// <summary>
/// Controles transversales de seguridad:
/// cabeceras HTTP, límites de tamaño, rate limiting y validación de CORS.
/// </summary>
public static class SecurityExtensions
{
    /// <summary>Política más estricta para inicio de sesión y renovación (se usará en la etapa de autenticación).</summary>
    public const string AuthPolicy = "auth";

    /// <summary>Tamaño máximo del cuerpo JSON. Las imágenes irán a un almacenamiento, no en el JSON.</summary>
    public const long MaxRequestBodyBytes = 256 * 1024;

    public static IServiceCollection AddApiSecurity(this IServiceCollection services, IConfiguration config)
    {
        // Rate limiting por IP (API4:2023 consumo de recursos sin límite). Detrás de un proxy hay que
        // configurar ForwardedHeaders para obtener la IP real.
        // Los contadores viven en la memoria de cada instancia: con N instancias el límite efectivo es N veces
        // el configurado. El bloqueo de cuentas y las sesiones están en la base y sí se comparten. Para varias
        // instancias, limitar también en el proxy o gateway, o usar un almacén compartido (decisión de infraestructura).
        var perMinute = config.GetValue("RateLimiting:PermitsPerMinute", 120);
        var authPerMinute = config.GetValue("RateLimiting:AuthPermitsPerMinute", 10);
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
                RateLimitPartition.GetFixedWindowLimiter(ClientKey(ctx), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = perMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
            o.AddPolicy(AuthPolicy, ctx =>
                RateLimitPartition.GetFixedWindowLimiter(ClientKey(ctx), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = authPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));
            o.OnRejected = async (ctx, ct) =>
            {
                if (ctx.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retry))
                    ctx.HttpContext.Response.Headers.RetryAfter = ((int)retry.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
                await Results.Problem(
                        title: "Demasiadas solicitudes. Espera un momento.",
                        statusCode: StatusCodes.Status429TooManyRequests)
                    .ExecuteAsync(ctx.HttpContext);
            };
        });
        return services;
    }

    /// <summary>
    /// Valida la configuración de CORS al iniciar: no se permite "*" junto con credenciales
    /// (cookie de refresco), ni orígenes que no sean URL absolutas.
    /// </summary>
    public static string[] ReadAllowedOrigins(IConfiguration config)
    {
        var origins = config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        foreach (var o in origins)
            if (o == "*" || !Uri.TryCreate(o, UriKind.Absolute, out var uri) || uri.AbsolutePath != "/")
                throw new InvalidOperationException(
                    $"Origen CORS no válido: '{o}'. Usa URLs completas sin ruta (p. ej. https://app.ejemplo.cl); nunca '*'.");
        return origins;
    }

    /// <summary>Cabeceras de seguridad para una API JSON (ASVS V3/V14).</summary>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.Use(async (ctx, next) =>
        {
            ctx.Response.OnStarting(() =>
            {
                var h = ctx.Response.Headers;
                h.XContentTypeOptions = "nosniff";
                h.XFrameOptions = "DENY";
                h["Referrer-Policy"] = "no-referrer";
                h.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
                h["Cross-Origin-Resource-Policy"] = "same-site";
                // Las respuestas de la API pueden contener datos personales: no se almacenan en caché.
                if (!h.ContainsKey("Cache-Control")) h.CacheControl = "no-store";
                return Task.CompletedTask;
            });
            await next();
        });

    /// <summary>
    /// Proxies de confianza (sección "ForwardedHeaders": KnownProxies = IPs, KnownNetworks = CIDR, ForwardLimit).
    /// Sin ninguno configurado, X-Forwarded-* se ignoran y vale la IP de la conexión. Con proxies, solo se
    /// aceptan las cabeceras que llegan desde ellos: la IP real y el esquema (HTTPS) quedan para el límite de
    /// solicitudes, la auditoría, la redirección y HSTS. Devuelve si hay que activar el middleware.
    /// </summary>
    public static bool AddTrustedProxies(this IServiceCollection services, IConfiguration config)
    {
        // La variable de hosting que activa ForwardedHeaders confiando en cualquier origen queda prohibida.
        if (string.Equals(config["FORWARDEDHEADERS_ENABLED"], "true", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "ASPNETCORE_FORWARDEDHEADERS_ENABLED confía en cualquier origen. Usa ForwardedHeaders:KnownProxies o KnownNetworks.");

        var section = config.GetSection("ForwardedHeaders");
        var proxies = (section.GetSection("KnownProxies").Get<string[]>() ?? []).Select(p =>
            System.Net.IPAddress.TryParse(p, out var ip) ? ip : throw new InvalidOperationException($"Proxy no válido en ForwardedHeaders:KnownProxies: '{p}'.")).ToList();
        var networks = (section.GetSection("KnownNetworks").Get<string[]>() ?? []).Select(n =>
            System.Net.IPNetwork.TryParse(n, out var net) ? net : throw new InvalidOperationException($"Red no válida en ForwardedHeaders:KnownNetworks: '{n}' (formato CIDR).")).ToList();
        var limit = section.GetValue("ForwardLimit", 1);
        if (limit is < 1 or > 5) throw new InvalidOperationException("ForwardedHeaders:ForwardLimit debe estar entre 1 y 5.");
        if (proxies.Count == 0 && networks.Count == 0) return false;

        services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(o =>
        {
            o.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
            o.KnownProxies.Clear(); // por defecto confía en loopback: aquí solo lo configurado
            o.KnownIPNetworks.Clear();
            foreach (var p in proxies) o.KnownProxies.Add(p);
            foreach (var n in networks) o.KnownIPNetworks.Add(n);
            o.ForwardLimit = limit;
        });
        return true;
    }

    /// <summary>
    /// Fuera de Development y Testing, AllowedHosts es obligatorio y explícito (sin "*"): se configura con la
    /// variable de entorno AllowedHosts (p. ej. "api.midominio.cl"), nunca en archivos versionados.
    /// </summary>
    public static void ValidateAllowedHosts(IConfiguration config, IHostEnvironment env)
    {
        if (env.IsDevelopment() || env.IsEnvironment("Testing")) return;
        var hosts = (config["AllowedHosts"] ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (hosts.Length == 0 || hosts.Contains("*"))
            throw new InvalidOperationException("AllowedHosts debe indicar los dominios de la API (separados por ';'), sin '*'.");
    }

    private static string ClientKey(HttpContext ctx) =>
        ctx.Connection.RemoteIpAddress?.ToString() ?? "desconocido";
}
