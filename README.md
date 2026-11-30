# CANCHAPRO AI

Plataforma web para administrar ligas de fútbol amateur: equipos, jugadores, temporadas, torneos,
partidos, clasificación y estadísticas. Este repositorio contiene el **frontend** (raíz) y el
**backend** (`backend/`).

La primera versión visual de la interfaz se creó con [Lovable](https://lovable.dev), que sincroniza la
raíz del repositorio; por eso el frontend se mantiene ahí.

## Estructura

```
├── src/                      Frontend
│   ├── api/                  Cliente HTTP, sesión, contratos, lecturas y escrituras
│   ├── components/           Interfaz compartida
│   ├── features/             Módulos: equipos, jugadores, torneos, partidos, estadísticas…
│   └── routes/               Páginas
├── docs/api/                 Contrato de la API
├── backend/
│   ├── src/CanchaPro.Domain          Entidades y matriz de autorización
│   ├── src/CanchaPro.Application     DTO, reglas e interfaces de servicio
│   ├── src/CanchaPro.Infrastructure  EF Core, migraciones, servicios, autenticación, imágenes
│   ├── src/CanchaPro.Api             Endpoints y seguridad
│   ├── tests/CanchaPro.Tests         Pruebas unitarias, de API y de SQL Server
│   └── docs/sql/CanchaPro.sql        Esquema de la base de datos
└── .env.example              Variables del frontend (sin secretos)
```

## Tecnologías

- **Frontend:** React 19, TypeScript, Vite, TanStack Start, Router y Query, Tailwind CSS, Vitest.
- **Backend:** .NET 10, ASP.NET Core Minimal API, Entity Framework Core 10, SQL Server, xUnit.
- **Sesión:** JWT de vida corta en memoria y refresh token rotativo en cookie HttpOnly, con protección CSRF.

## Requisitos

Node.js 22 o posterior, SDK de .NET 10 y SQL Server Express. LocalDB es opcional, para las pruebas de SQL Server.

Los comandos son para PowerShell.

## Frontend en modo demostración

No necesita backend: usa datos ficticios guardados en el navegador.

```powershell
npm install
npm run dev
```

Abre la dirección que muestra la terminal (por defecto, `http://localhost:8080`).

## Aplicación completa

**1. Backend.** Crea una base vacía llamada `CanchaPro` en `.\SQLEXPRESS` y configura los secretos locales:

```powershell
cd backend
dotnet tool restore
.\tools\configurar-secretos.ps1
```

Crea el esquema con `docs/sql/CanchaPro.sql` (SSMS) o con las migraciones, y el primer administrador; la
contraseña se pide por consola:

```powershell
dotnet run --project src/CanchaPro.Api -- crear-admin
dotnet run --project src/CanchaPro.Api --launch-profile https
```

La API queda en `https://localhost:7158`. Más detalles en [backend/README.md](backend/README.md).

**2. Frontend.** En otra terminal, desde la raíz:

```powershell
npm install
$env:VITE_DATA_SOURCE = "api"
$env:CANCHAPRO_API_PROXY = "https://localhost:7158"
npm run dev
```

El servidor de desarrollo reenvía `/api/v1` al backend, así la sesión usa cookies del mismo origen.

En este modo están operativos equipos, jugadores, temporadas, torneos, partidos, clasificación,
estadísticas y sesión. Disciplina, usuarios, perfil y notificaciones se gestionan solo en el modo demostración.

## Pruebas

```powershell
npm test
npx tsc --noEmit
npm run lint
npm run build
dotnet test backend/CanchaPro.slnx
```

Las pruebas de SQL Server crean y eliminan bases temporales en LocalDB; nunca usan la base `CanchaPro`.

## Secretos

El repositorio no contiene contraseñas, claves ni cadenas de conexión de servidores. El backend usa
`dotnet user-secrets` en desarrollo y variables de entorno en servidores; `appsettings.Example.json` y
`.env.example` muestran qué configurar.
