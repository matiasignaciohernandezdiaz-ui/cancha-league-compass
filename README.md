# Cancha League Compass

Quiero construir una aplicación web llamada CANCHAPRO AI, una plataforma profesional para administrar ligas deportivas amateur, principalmente de fútbol.

IMPORTANTE:

En esta primera etapa debes desarrollar EXCLUSIVAMENTE el FRONTEND. No construyas backend ni conectes bases de datos.

ARQUITECTURA FUTURA:

- Frontend: React + TypeScript + Vite.

- Backend futuro: C# ASP.NET Core Minimal API.

- Base de datos futura: Microsoft SQL Server Express.

- Comunicación futura mediante API REST.

PROHIBICIONES:

- No utilizar Supabase.

- No utilizar Firebase.

- No crear bases de datos.

- No generar backend.

- No integrar servicios externos.

- No incorporar asistentes IA ni chatbots.

- No cambiar la arquitectura tecnológica indicada.

DISEÑO VISUAL:

Crear una interfaz deportiva premium, moderna y profesional.

Colores:

- Fondo principal azul muy oscuro (#0B1220).

- Paneles y tarjetas (#151F30).

- Verde brillante (#35E66B).

- Morado (#7949E8).

- Texto blanco y gris claro.

Diseño responsive para computador, tablet y teléfono.

ESTRUCTURA:

1. PANEL PRINCIPAL:

- Resumen de equipos.

- Jugadores registrados.

- Torneos activos.

- Partidos disputados.

- Próximos encuentros.

- Últimos resultados.

- Gráficos de actividad.

2. EQUIPOS:

- Listado de equipos.

- Escudos o imágenes.

- Nombre del equipo.

- Entrenador.

- Cantidad de jugadores.

- Botones para visualizar, editar y registrar equipos.

3. JUGADORES:

- Fotografía o avatar.

- Nombre completo.

- Equipo.

- Posición.

- Número de camiseta.

- Estadísticas básicas.

- Perfil individual.

4. TORNEOS:

- Crear torneo.

- Nombre y descripción.

- Equipos participantes.

- Fecha de inicio y finalización.

- Estado del torneo.

5. PARTIDOS:

- Calendario de encuentros.

- Equipos participantes.

- Fecha y horario.

- Marcadores.

- Estado del partido.

6. CLASIFICACIÓN:

- Tabla de posiciones.

- Posición.

- Equipo.

- Partidos jugados.

- Victorias.

- Empates.

- Derrotas.

- Goles a favor y en contra.

- Diferencia de goles.

- Puntos.

7. ESTADÍSTICAS:

- Rendimiento de equipos.

- Goleadores.

- Estadísticas individuales.

- Gráficos comparativos.

8. DISCIPLINA:

- Tarjetas amarillas.

- Tarjetas rojas.

- Sanciones.

- Multas.

- Historial disciplinario.

9. USUARIOS:

- Administración de usuarios.

- Roles y permisos visuales.

- Perfil de usuario.

FUNCIONAMIENTO DEL PROTOTIPO:

Utilizar datos ficticios de demostración.

Los botones, formularios, filtros, menús y navegación deben funcionar visualmente.

Permitir abrir perfiles y visualizar detalles.

Permitir agregar y editar registros utilizando datos locales temporales.

No simular conexiones reales ni persistencia en servidor.

ORGANIZACIÓN DEL CÓDIGO:

- Componentes reutilizables.

- Carpetas ordenadas por módulos.

- Código limpio y mantenible.

- Separar navegación, componentes y páginas.

- Evitar duplicación de código.

OBJETIVO:

Construir una interfaz completa, visualmente atractiva y navegable que posteriormente conectaremos a nuestro backend propio en C# y SQL Server Express.

Primero construye la estructura general, el panel principal y la navegación lateral. Mantén el mismo estilo visual en todas las secciones.

No sacrifiques la calidad del diseño por intentar generar todo rápidamente.

This project was built with [Lovable](https://lovable.dev).

## Build with Lovable

Continue developing this project in the [Lovable editor](https://lovable.dev/projects/fd626377-781a-587d-b1ae-8bcb1f87ed10).

- **Ship faster**: describe what you want to build and Lovable handles the code.
- **Stay in sync**: every change made in Lovable is committed straight to this repository.
- **Full ownership**: this code is yours. Push to `main` on GitHub and your changes sync back into Lovable, ready for your next prompt.

## Development

Prefer working locally? You need Node.js and npm — [install with nvm](https://github.com/nvm-sh/nvm#installing-and-updating).

```sh
git clone <this-repository-url>
cd <repository-name>
npm i
npm run dev
```
