using System.Net;
using CanchaPro.Infrastructure.Persistence;

namespace CanchaPro.Tests.Api;

/// <summary>Controles transversales de la API.</summary>
public class SecurityBaselineTests
{
    private static HttpClient Client(ApiFactory? factory = null) =>
        (factory ?? new ApiFactory()).CreateClient(new() { AllowAutoRedirect = false, BaseAddress = new Uri("https://localhost") });

    [Fact]
    public async Task HealthRespondsWithSecurityHeaders()
    {
        using var res = await Client().GetAsync(new Uri("/health", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        Assert.Equal("nosniff", res.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", res.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", res.Headers.GetValues("Referrer-Policy").Single());
        Assert.Contains("no-store", res.Headers.CacheControl!.ToString(), StringComparison.Ordinal);
        Assert.False(res.Headers.Contains("Server"));
    }

    [Fact]
    public async Task UnknownRouteReturnsProblemDetailsWithoutInternals()
    {
        using var res = await Client().GetAsync(new Uri("/api/v1/no-existe", UriKind.Relative));
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
        Assert.Equal("application/problem+json", res.Content.Headers.ContentType?.MediaType);
        var body = await res.Content.ReadAsStringAsync();
        Assert.Contains("traceId", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", body, StringComparison.Ordinal);
        Assert.DoesNotContain("   at ", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CorsAllowsOnlyConfiguredOrigin()
    {
        var client = Client();
        using var ok = new HttpRequestMessage(HttpMethod.Options, "/api/v1/teams");
        ok.Headers.Add("Origin", ApiFactory.AllowedOrigin);
        ok.Headers.Add("Access-Control-Request-Method", "GET");
        using var okRes = await client.SendAsync(ok);
        Assert.Equal(ApiFactory.AllowedOrigin, okRes.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Equal("true", okRes.Headers.GetValues("Access-Control-Allow-Credentials").Single());

        using var bad = new HttpRequestMessage(HttpMethod.Options, "/api/v1/teams");
        bad.Headers.Add("Origin", "https://atacante.example");
        bad.Headers.Add("Access-Control-Request-Method", "GET");
        using var badRes = await client.SendAsync(bad);
        Assert.False(badRes.Headers.Contains("Access-Control-Allow-Origin"));
    }

    [Fact]
    public void StartupRejectsWildcardCorsOrigin()
    {
        using var factory = new ApiFactory().With("Cors:AllowedOrigins:0", "*");
        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        Assert.Contains("CORS", ex.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void StartupFailsWithoutConnectionString()
    {
        using var factory = new ApiFactory().With("ConnectionStrings:CanchaPro", "");
        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());
        Assert.Contains("ConnectionStrings:CanchaPro", ex.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RateLimitReturns429WithRetryAfter()
    {
        using var factory = new ApiFactory().With("RateLimiting:PermitsPerMinute", "3");
        var client = Client(factory);
        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(new Uri("/health", UriKind.Relative))).StatusCode);
        using var res = await client.GetAsync(new Uri("/health", UriKind.Relative));
        Assert.Equal(HttpStatusCode.TooManyRequests, res.StatusCode);
        Assert.True(res.Headers.Contains("Retry-After"));
        Assert.Equal("application/problem+json", res.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public void EnumsAreStoredAsContractValues()
    {
        Assert.Equal("en-curso", KebabCase.From(nameof(CanchaPro.Domain.TournamentStatus.EnCurso)));
        Assert.Equal("en-vivo", KebabCase.From(nameof(CanchaPro.Domain.MatchStatus.EnVivo)));
        Assert.Equal("admin", KebabCase.From(nameof(CanchaPro.Domain.Role.Admin)));
    }
}
