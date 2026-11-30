using System.Net.Mail;
using CanchaPro.Application;
using CanchaPro.Application.Auth;
using CanchaPro.Domain;
using CanchaPro.Domain.Entities;
using CanchaPro.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CanchaPro.Infrastructure.Auth;

public enum BootstrapOutcome { Created, AdminAlreadyExists, InvalidName, InvalidEmail, EmailInUse, WeakPassword }

public sealed record BootstrapResult(BootstrapOutcome Outcome, string? Message = null);

/// <summary>
/// Crea el PRIMER administrador. Se niega si ya existe cualquier usuario con rol Admin
/// (activo o no), para impedir crear administradores adicionales por accidente.
/// La contraseña solo se guarda como hash; nunca se registra ni se muestra.
/// </summary>
public sealed class AdminBootstrapper(CanchaProDbContext db, IPasswordHasher<User> hasher, IClock clock)
{
    public Task<bool> AdminExistsAsync(CancellationToken ct) =>
        db.UserRoles.AnyAsync(r => r.Role == Role.Admin, ct);

    public async Task<BootstrapResult> CreateFirstAdminAsync(string name, string email, string password, CancellationToken ct)
    {
        if (await AdminExistsAsync(ct))
            return new(BootstrapOutcome.AdminAlreadyExists, "Ya existe un administrador. Los demás usuarios se gestionan desde la API.");

        name = (name ?? "").Trim();
        if (name.Length is < 2 or > 60) return new(BootstrapOutcome.InvalidName, "El nombre debe tener entre 2 y 60 caracteres.");

        email = (email ?? "").Trim().ToLowerInvariant();
        if (email.Length > 120 || !MailAddress.TryCreate(email, out var parsed) || parsed.Address != email)
            return new(BootstrapOutcome.InvalidEmail, "Correo no válido.");
        if (await db.Users.AnyAsync(u => u.Email == email, ct))
            return new(BootstrapOutcome.EmailInUse, "Ya existe un usuario con ese correo.");

        var weak = PasswordPolicy.Validate(password, email, name);
        if (weak is not null) return new(BootstrapOutcome.WeakPassword, weak);

        var user = new User { Name = name, Email = email, Active = true };
        user.PasswordHash = hasher.HashPassword(user, password);
        user.Roles.Add(new UserRole { Role = Role.Admin });
        db.Users.Add(user);
        db.AuditLogs.Add(new AuditLog
        {
            OccurredAt = clock.UtcNow,
            UserId = user.Id,
            Action = "admin.bootstrap",
            Outcome = "ok",
            Details = "primer administrador (consola)",
        });
        await db.SaveChangesAsync(ct);
        return new(BootstrapOutcome.Created);
    }
}
