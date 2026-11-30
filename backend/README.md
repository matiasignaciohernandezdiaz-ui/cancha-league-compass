# CANCHAPRO — Backend

API REST para la gestión de ligas de fútbol amateur (`/api/v1`).

.NET 10 (ASP.NET Core Minimal API) · Entity Framework Core 10 · SQL Server

```
src/
  CanchaPro.Domain          Entidades, enums y matriz de autorización
  CanchaPro.Application     DTO, reglas de validación e interfaces de servicio
  CanchaPro.Infrastructure  EF Core, migraciones, servicios, autenticación, imágenes
  CanchaPro.Api             Endpoints, JSON, ProblemDetails, CORS, seguridad
tests/
  CanchaPro.Tests           xUnit: dominio, API (SQLite en memoria) y SQL Server (LocalDB)
```

## Configuración

Los secretos no se guardan en el repositorio. En desarrollo se usan `dotnet user-secrets`; en servidores,
variables de entorno (`ConnectionStrings__CanchaPro`, `Jwt__SigningKey`).

```powershell
dotnet tool restore
.\tools\configurar-secretos.ps1      # clave JWT de 256 bits y cadena de conexión a .\SQLEXPRESS
```

La API no arranca sin `ConnectionStrings:CanchaPro` ni `Jwt:SigningKey` (≥ 256 bits).
`Cors:AllowedOrigins` define los orígenes permitidos (desarrollo: `http://localhost:8080`).

## Base de datos

La base `CanchaPro` debe existir. Aplicar las migraciones:

```powershell
$env:ConnectionStrings__CanchaPro = "Server=.\SQLEXPRESS;Database=CanchaPro;Trusted_Connection=True;TrustServerCertificate=True"
dotnet tool run dotnet-ef database update --project src/CanchaPro.Infrastructure --startup-project src/CanchaPro.Infrastructure
```

o ejecutar `docs/sql/CanchaPro.sql` en SSMS (idempotente; se detiene si la base no es `CanchaPro`).

Primer administrador (consola interactiva, la contraseña no se muestra):

```powershell
dotnet run --project src/CanchaPro.Api -- crear-admin
```

## Ejecutar y probar

```powershell
dotnet run --project src/CanchaPro.Api          # GET /health
dotnet test                                     # incluye pruebas contra LocalDB si está disponible
```

Las pruebas `Category=SqlServer` usan bases temporales en `(localdb)\MSSQLLocalDB` (o el servidor de
`CANCHAPRO_TEST_SQLSERVER`) y nunca la base `CanchaPro`.
