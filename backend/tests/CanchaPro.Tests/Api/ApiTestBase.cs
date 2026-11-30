using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CanchaPro.Domain;

namespace CanchaPro.Tests.Api;

/// <summary>Utilidades comunes: usuarios por rol con token real (login HTTP) y peticiones autenticadas.</summary>
public abstract class ApiTestBase : IDisposable
{
    protected const string Pass = "Fútbol-Seguro-2026!";
    protected ApiFactory Api { get; } = new();
    protected HttpClient Client { get; }
    private int _seq;

    protected ApiTestBase() =>
        Client = Api.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = false });

    public void Dispose()
    {
        Client.Dispose();
        Api.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>Crea un usuario y devuelve su access token. Usuarios inactivos: el token se obtiene antes de desactivarlo.</summary>
    protected async Task<string> TokenAsync(Role[] roles, Guid? teamId = null)
    {
        var email = $"u{Interlocked.Increment(ref _seq)}@test.cl";
        await Api.SeedUserAsync(email, Pass, roles, teamId: teamId);
        using var res = await Client.PostAsJsonAsync(new Uri("/api/v1/auth/login", UriKind.Relative), new { email, password = Pass });
        res.EnsureSuccessStatusCode();
        return (await Json(res)).GetProperty("accessToken").GetString()!;
    }

    protected Task<string> TokenAsync(Role role, Guid? teamId = null) => TokenAsync([role], teamId);

    protected async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, string? token = null, object? body = null, string? ifMatch = null)
    {
        using var req = new HttpRequestMessage(method, path);
        if (token is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is string raw) req.Content = new StringContent(raw, System.Text.Encoding.UTF8, "application/json");
        else if (body is not null) req.Content = JsonContent.Create(body);
        if (ifMatch is not null) req.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        return await Client.SendAsync(req);
    }

    protected static async Task<JsonElement> Json(HttpResponseMessage res) =>
        JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;
}
