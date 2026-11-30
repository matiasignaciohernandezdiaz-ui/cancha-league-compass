using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CanchaPro.Tests.Api;

/// <summary>Configuración de producción: proxies de confianza, AllowedHosts y clave JWT.</summary>
public sealed class HardeningTests
{
    private const string PeerHeader = "X-Test-Peer";

    /// <summary>Simula la IP de la conexión (TestServer no tiene socket) antes de todo el pipeline de la API.</summary>
    private sealed class PeerFactory : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(s => s.AddSingleton<IStartupFilter, PeerFilter>());
        }
    }

    private sealed class PeerFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((ctx, nextMiddleware) =>
            {
                if (IPAddress.TryParse(ctx.Request.Headers[PeerHeader], out var ip)) ctx.Connection.RemoteIpAddress = ip;
                ctx.Request.Headers.Remove(PeerHeader);
                return nextMiddleware(ctx);
            });
            next(app);
        };
    }

    private static HttpClient Client(ApiFactory api, string scheme = "https") =>
        api.CreateClient(new() { BaseAddress = new Uri($"{scheme}://localhost"), HandleCookies = false, AllowAutoRedirect = false });

    private static async Task<HttpStatusCode> LoginAsync(HttpClient client, string peer, string? forwardedFor = null, string? proto = null, string email = "nadie@test.cl")
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { email, password = "incorrecta" }) };
        req.Headers.Add(PeerHeader, peer);
        if (forwardedFor is not null) req.Headers.Add("X-Forwarded-For", forwardedFor);
        if (proto is not null) req.Headers.Add("X-Forwarded-Proto", proto);
        using var res = await client.SendAsync(req);
        return res.StatusCode;
    }

    // SQLite no ordena DateTimeOffset en la base: se ordena en memoria.
    private static Task<string?> LastLoginIpAsync(ApiFactory api) => api.WithDbAsync(async db =>
        (await db.AuditLogs.AsNoTracking().Where(a => a.Action == "auth.login").ToListAsync()).OrderBy(a => a.OccurredAt).Last().IpAddress);

    [Fact]
    public async Task SinProxyConfiguradoLasCabecerasForwardedSeIgnoran()
    {
        using var api = new PeerFactory();
        using var client = Client(api);
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, "198.51.100.9", "203.0.113.7", "https"));
        Assert.Equal("198.51.100.9", await LastLoginIpAsync(api));
    }

    [Fact]
    public async Task ProxyDeConfianzaAportaIpRealYProxyAjenoNoPuedeFalsificarla()
    {
        using var api = (PeerFactory)new PeerFactory().With("ForwardedHeaders:KnownProxies:0", "10.0.0.5");
        using var client = Client(api);
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, "10.0.0.5", "203.0.113.7"));
        Assert.Equal("203.0.113.7", await LastLoginIpAsync(api));
        // Cadena con valores inventados por el cliente: con ForwardLimit = 1 solo vale el que agregó el proxy.
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, "10.0.0.5", "1.2.3.4, 203.0.113.8"));
        Assert.Equal("203.0.113.8", await LastLoginIpAsync(api));
        // Desde una IP que no es el proxy, la cabecera no se acepta.
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, "198.51.100.9", "203.0.113.7"));
        Assert.Equal("198.51.100.9", await LastLoginIpAsync(api));
    }

    [Fact]
    public async Task RedDeConfianzaEnCidr()
    {
        using var api = (PeerFactory)new PeerFactory().With("ForwardedHeaders:KnownNetworks:0", "10.0.0.0/24");
        using var client = Client(api);
        await LoginAsync(client, "10.0.0.77", "203.0.113.9");
        Assert.Equal("203.0.113.9", await LastLoginIpAsync(api));
        await LoginAsync(client, "10.0.1.77", "203.0.113.9");
        Assert.Equal("10.0.1.77", await LastLoginIpAsync(api));
    }

    [Fact]
    public async Task EsquemaHttpsSoloDesdeElProxy()
    {
        using var api = (PeerFactory)new PeerFactory().With("ForwardedHeaders:KnownProxies:0", "10.0.0.5").With("https_port", "443");
        using var client = Client(api, "http");
        // El proxy terminó TLS: la petición se considera HTTPS y no se redirige.
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, "10.0.0.5", "203.0.113.7", "https"));
        // Un cliente directo no puede declarar HTTPS: se le redirige.
        Assert.Equal(HttpStatusCode.TemporaryRedirect, await LoginAsync(client, "198.51.100.9", "203.0.113.7", "https"));
    }

    [Fact]
    public async Task LimiteDeSolicitudesPorIpRealDetrasDelProxy()
    {
        using var api = (PeerFactory)new PeerFactory().With("ForwardedHeaders:KnownProxies:0", "10.0.0.5").With("RateLimiting:AuthPermitsPerMinute", "2");
        using var client = Client(api);
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, "10.0.0.5", "203.0.113.1"));
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, "10.0.0.5", "203.0.113.1"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(client, "10.0.0.5", "203.0.113.1"));
        // Otro cliente detrás del mismo proxy tiene su propio límite.
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, "10.0.0.5", "203.0.113.2"));
        // Un atacante directo no evade el límite cambiando X-Forwarded-For.
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, "198.51.100.9", "1.1.1.1"));
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(client, "198.51.100.9", "2.2.2.2"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await LoginAsync(client, "198.51.100.9", "3.3.3.3"));
    }

    [Theory]
    [InlineData("ForwardedHeaders:KnownProxies:0", "no-es-una-ip", "KnownProxies")]
    [InlineData("ForwardedHeaders:KnownNetworks:0", "10.0.0.0/99", "KnownNetworks")]
    [InlineData("ForwardedHeaders:KnownNetworks:0", "10.0.0.1", "KnownNetworks")]
    [InlineData("ForwardedHeaders:ForwardLimit", "9", "ForwardLimit")]
    [InlineData("FORWARDEDHEADERS_ENABLED", "true", "cualquier origen")]
    public void ConfiguracionDeProxyInvalidaImpideArrancar(string key, string value, string message)
    {
        using var api = new ApiFactory().With(key, value);
        var ex = Assert.ThrowsAny<Exception>(() => api.CreateClient());
        Assert.Contains(message, ex.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("*")]
    [InlineData("api.test;*")]
    public void ProduccionExigeAllowedHostsExplicito(string? hosts)
    {
        using var api = new ApiFactory().With("environment", "Production").With("AllowedHosts", hosts);
        var ex = Assert.ThrowsAny<Exception>(() => api.CreateClient());
        Assert.Contains("AllowedHosts", ex.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Production", "api.test", "api.test", "otro.test")]
    [InlineData("Development", null, "localhost", "evil.test")]
    public async Task SoloSeAtiendenLosHostsPermitidos(string environment, string? hosts, string allowed, string rejected)
    {
        var api = new ApiFactory().With("environment", environment);
        if (hosts is not null) api.With("AllowedHosts", hosts);
        using (api)
        {
            using var client = Client(api);
            foreach (var (host, expected) in new[] { (allowed, HttpStatusCode.OK), (rejected, HttpStatusCode.BadRequest) })
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, "/health");
                req.Headers.Host = host;
                using var res = await client.SendAsync(req);
                Assert.Equal(expected, res.StatusCode);
            }
        }
    }

    public static TheoryData<string> WeakKeys() => new()
    {
        "una frase de texto bastante larga que no es aleatoria",
        "unafrasedetextobastantelargaquenoesaleatoria",
        " " + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Insert(10, " "),
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)),
        Convert.ToBase64String(new byte[32]),
        Convert.ToBase64String(Enumerable.Repeat((byte)'a', 48).ToArray()),
        "",
    };

    [Theory]
    [MemberData(nameof(WeakKeys))]
    public void ClaveJwtDebilImpideArrancarSinRevelarla(string key)
    {
        using var api = new ApiFactory().With("Jwt:SigningKey", key);
        var ex = Assert.ThrowsAny<Exception>(() => api.CreateClient());
        Assert.Contains("Base64 de al menos 32 bytes", ex.ToString(), StringComparison.Ordinal);
        if (key.Length > 0)
        {
            Assert.DoesNotContain(key, ex.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(api.Logs, l => l.Contains(key, StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task ClaveJwtAleatoriaArranca()
    {
        using var api = new ApiFactory().With("Jwt:SigningKey", Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)));
        using var client = Client(api);
        using var res = await client.GetAsync(new Uri("/health", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
    }
}
