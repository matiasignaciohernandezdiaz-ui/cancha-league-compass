using CanchaPro.Application.Auth;
using CanchaPro.Domain;
using CanchaPro.Infrastructure.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CanchaPro.Tests.Api;

/// <summary>Primer administrador (comando crear-admin) y política de contraseñas.</summary>
public sealed class AdminBootstrapTests : IDisposable
{
    private const string Pass = "Una-Frase-Larga-Segura-2026";
    private readonly ApiFactory _api = new();

    public void Dispose() => _api.Dispose();

    private async Task<BootstrapResult> Create(string name, string email, string password)
    {
        _ = _api.Server; // inicia la app y crea el esquema
        using var scope = _api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AdminBootstrapper>()
            .CreateFirstAdminAsync(name, email, password, CancellationToken.None);
    }

    [Fact]
    public async Task CreatesFirstAdminWithHashedPasswordAndAudit()
    {
        var r = await Create("Matías", "Admin@Ejemplo.cl", Pass);
        Assert.Equal(BootstrapOutcome.Created, r.Outcome);
        var (hash, email, role, audited) = await _api.WithDbAsync(async db =>
        {
            var u = await db.Users.Include(x => x.Roles).SingleAsync();
            return (u.PasswordHash, u.Email, u.Roles.Single().Role, await db.AuditLogs.AnyAsync(a => a.Action == "admin.bootstrap"));
        });
        Assert.NotEqual(Pass, hash);
        Assert.StartsWith("AQAAAA", hash, StringComparison.Ordinal); // formato v3 de Identity (PBKDF2)
        Assert.Equal("admin@ejemplo.cl", email);
        Assert.Equal(Role.Admin, role);
        Assert.True(audited);
    }

    [Fact]
    public async Task RefusesSecondAdmin()
    {
        Assert.Equal(BootstrapOutcome.Created, (await Create("Primero", "uno@ejemplo.cl", Pass)).Outcome);
        Assert.Equal(BootstrapOutcome.AdminAlreadyExists, (await Create("Segundo", "dos@ejemplo.cl", Pass)).Outcome);
        Assert.Equal(1, await _api.WithDbAsync(db => db.Users.CountAsync()));
    }

    [Theory]
    [InlineData("A", "ok@ejemplo.cl", Pass, BootstrapOutcome.InvalidName)]
    [InlineData("Nombre", "no-es-correo", Pass, BootstrapOutcome.InvalidEmail)]
    [InlineData("Nombre", "ok@ejemplo.cl", "corta", BootstrapOutcome.WeakPassword)]
    [InlineData("Nombre", "ok@ejemplo.cl", "123456789012", BootstrapOutcome.WeakPassword)]
    [InlineData("Nombre", "maria.perez@ejemplo.cl", "maria.perez-2026-xyz", BootstrapOutcome.WeakPassword)]
    public async Task RejectsInvalidInput(string name, string email, string password, BootstrapOutcome expected)
    {
        Assert.Equal(expected, (await Create(name, email, password)).Outcome);
        Assert.Equal(0, await _api.WithDbAsync(db => db.Users.CountAsync()));
    }

    [Theory]
    [InlineData("frase de paso con espacios", true)]
    [InlineData("ñandú-cancha-💪-2026", true)]
    [InlineData("aaaaaaaaaaaaaa", false)]
    [InlineData("", false)]
    public void PasswordPolicyAcceptsPassphrasesAndRejectsWeak(string password, bool valid) =>
        Assert.Equal(valid, PasswordPolicy.Validate(password) is null);
}
