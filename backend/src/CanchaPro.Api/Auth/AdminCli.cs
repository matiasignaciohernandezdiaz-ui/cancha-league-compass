using System.Text;
using CanchaPro.Infrastructure.Auth;

namespace CanchaPro.Api.Auth;

/// <summary>
/// Comando interactivo: dotnet run --project src/CanchaPro.Api -- crear-admin
/// Pide nombre, correo y contraseña (oculta, dos veces). La contraseña no se muestra, no se
/// guarda en archivos ni se registra; solo se persiste su hash. Se niega si ya existe un admin.
/// </summary>
public static class AdminCli
{
    public const string Command = "crear-admin";

    public static async Task<int> RunAsync(IServiceProvider services)
    {
        // Solo consola interactiva: evita pasar la contraseña por tuberías, archivos o historial.
        if (Console.IsInputRedirected)
        {
            await Console.Error.WriteLineAsync("Este comando debe ejecutarse en una consola interactiva.");
            return 2;
        }

        await using var scope = services.CreateAsyncScope();
        var bootstrap = scope.ServiceProvider.GetRequiredService<AdminBootstrapper>();
        var ct = CancellationToken.None;

        if (await bootstrap.AdminExistsAsync(ct))
        {
            await Console.Error.WriteLineAsync("Ya existe un administrador. No se crea otro desde la consola.");
            return 1;
        }

        Console.WriteLine("CANCHAPRO — creación del primer administrador");
        Console.Write("Nombre visible: ");
        var name = Console.ReadLine() ?? "";
        Console.Write("Correo: ");
        var email = Console.ReadLine() ?? "";
        var password = ReadHidden("Contraseña (mín. 12 caracteres): ");
        var confirm = ReadHidden("Repite la contraseña: ");
        if (password != confirm)
        {
            await Console.Error.WriteLineAsync("Las contraseñas no coinciden. No se creó el usuario.");
            return 1;
        }

        var result = await bootstrap.CreateFirstAdminAsync(name, email, password, ct);
        if (result.Outcome != BootstrapOutcome.Created)
        {
            await Console.Error.WriteLineAsync($"No se creó el usuario: {result.Message}");
            return 1;
        }
        Console.WriteLine("Administrador creado. Ya puedes iniciar sesión.");
        return 0;
    }

    /// <summary>Lee sin mostrar los caracteres (ni asteriscos, para no revelar la longitud).</summary>
    private static string ReadHidden(string prompt)
    {
        Console.Write(prompt);
        var sb = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) break;
            if (key.Key == ConsoleKey.Backspace) { if (sb.Length > 0) sb.Length--; continue; }
            if (!char.IsControl(key.KeyChar)) sb.Append(key.KeyChar);
        }
        Console.WriteLine();
        return sb.ToString();
    }
}
