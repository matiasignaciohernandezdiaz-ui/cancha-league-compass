namespace CanchaPro.Application.Auth;

/// <summary>
/// Política de contraseñas (ASVS 5 V6): longitud mínima 12, máxima 128, se aceptan frases y
/// cualquier carácter Unicode; sin reglas de composición obligatorias (desaconsejadas por ASVS/NIST),
/// pero se rechazan contraseñas muy comunes o que contienen el correo/nombre.
/// </summary>
public static class PasswordPolicy
{
    public const int MinLength = 12;
    public const int MaxLength = 128;

    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "123456789012", "contraseña123", "password1234", "qwertyuiop12", "administrador",
        "canchapro123", "canchapro2026", "futbol123456", "123456123456", "abcdefghijkl",
    };

    /// <summary>Devuelve el motivo de rechazo, o null si es aceptable.</summary>
    public static string? Validate(string? password, string? email = null, string? name = null)
    {
        if (string.IsNullOrEmpty(password)) return "La contraseña es obligatoria.";
        var length = password.EnumerateRunes().Count();
        if (length < MinLength) return $"La contraseña debe tener al menos {MinLength} caracteres.";
        if (length > MaxLength) return $"La contraseña no puede superar {MaxLength} caracteres.";
        if (Common.Contains(password)) return "La contraseña es demasiado común.";
        if (password.Distinct().Count() < 4) return "La contraseña es demasiado repetitiva.";
        var local = email?.Split('@')[0];
        if (local is { Length: >= 3 } && password.Contains(local, StringComparison.OrdinalIgnoreCase))
            return "La contraseña no puede contener el correo.";
        if (name is { Length: >= 3 } && password.Contains(name.Trim(), StringComparison.OrdinalIgnoreCase))
            return "La contraseña no puede contener el nombre.";
        return null;
    }
}
