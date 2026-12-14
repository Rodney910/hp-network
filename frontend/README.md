# HaroNavi

Portal de Hello! Project con noticias, agenda, lanzamientos, perfiles y publicaciones de blogs. React y Vite sirven la interfaz en desarrollo. ASP.NET Core sirve la API y, en producción, también los archivos de la interfaz.

## Navegación

Usa `ExternalLink` de `src/components/ExternalLink.jsx` para todos los enlaces a sitios externos. Se abren en otra pestaña independientemente de lo que indique la fuente. Para rutas de HaroNavi usa `Link` de React Router y para descargas conserva el enlace directo. Las tarjetas que combinan destinos internos y externos usan `ArchiveItemLink`.

## Desarrollo local

Usa el SDK de .NET 10, Node.js 22.14 y npm. Ejecuta los comandos en PowerShell desde la raíz del repositorio, en dos terminales distintas.

En la primera, inicia la API en `http://localhost:5241`.

```powershell
dotnet run --project backend/HpNetwork.Api/HpNetwork.Api/HpNetwork.Api.csproj --launch-profile http
```

En la segunda, instala las dependencias e inicia Vite.

```powershell
Set-Location frontend
npm ci
$env:VITE_API_URL = 'http://localhost:5241/api'
npm run dev
```

Abre la URL que muestra Vite, normalmente `http://localhost:5173`. Si usas el perfil `https` de la API con el certificado de desarrollo de confianza, Vite usa por defecto `https://localhost:7289/api`. Swagger está disponible en `/swagger` en desarrollo.

## Publicación bajo un mismo dominio

Desde la raíz, genera la interfaz antes de publicar la API. El proyecto de .NET incluye el contenido de `frontend/dist` en `wwwroot` al publicar.

```powershell
$env:VITE_API_URL = '/api'
npm --prefix frontend ci
npm --prefix frontend run build
dotnet publish backend/HpNetwork.Api/HpNetwork.Api/HpNetwork.Api.csproj -c Release -o ./backend/HpNetwork.Api/HpNetwork.Api/bin/site
```

Copia el contenido de `backend/HpNetwork.Api/HpNetwork.Api/bin/site` al servidor con el runtime de ASP.NET Core 10. Desde el directorio publicado, inicia el servicio con `ASPNETCORE_ENVIRONMENT=Production` y `dotnet HpNetwork.Api.dll`. Configura HTTPS en el servidor o en el proxy que recibe las peticiones del dominio. Envía tanto las rutas de la interfaz como `/api` a la aplicación.

Vite incorpora `VITE_API_URL` al compilar. En producción, el valor predeterminado es `/api`. Las rutas de navegación como `/profiles` y `/news/123` cargan `index.html` al abrirse directamente. Las rutas desconocidas de la API devuelven HTTP 404. El endpoint `/api/health` indica que la API responde.

## Límites de la API

Noticias y lanzamientos aceptan páginas de 1 a 1000 y tamaños de 1 a 100. Un valor fuera del intervalo devuelve HTTP 400. Una página válida sin resultados devuelve una lista de elementos vacía.

Las descargas del feed, la galería y los perfiles comparten un máximo de 8 solicitudes simultáneas por instancia y 30 solicitudes por minuto por IP. Al superar un límite, la API devuelve HTTP 429. La IP es la que recibe ASP.NET Core en `RemoteIpAddress`. Si un proxy oculta la dirección del visitante, sus usuarios compartirán el cupo del proxy.

Cada transferencia admite hasta 20 MiB y 20 segundos. Si el origen supera el límite antes de enviar datos al visitante, la API devuelve HTTP 502. Si la transferencia ya empezó, la API interrumpe la conexión.

## Datos y configuración del servidor

| Variable | Uso |
| --- | --- |
| `Profiles__Directory` | Directorio persistente y escribible para los perfiles, las listas de integrantes y las imágenes originales. Por defecto usa `HaroNavi/profiles` en los datos locales del usuario del servicio. |
| `BlogFeed__File` | Ruta persistente y escribible para el archivo de Ameblo. Por defecto usa `HaroNavi/ameblo.json` en los datos locales del usuario del servicio. |
| `Instagram__File` | Ruta del archivo de Instagram. Por defecto usa `HaroNavi/instagram.json` en el mismo directorio. |
| `Instagram__UserId` y `Instagram__AccessToken` | Activan juntas la sincronización automática de Meta, pendiente de validación. Para la v1 deja ambas sin definir. |

La API sincroniza en segundo plano las listas de integrantes cada hora, los perfiles y fotos cada seis horas y los logos cada 24 horas. Si la fuente falla, sirve la última copia guardada. En la primera sincronización, la interfaz puede mostrar las imágenes grupales incluidas en el sitio.

La selección editorial de Instagram se configura en `Instagram.Accounts[].Posts` de `appsettings.json`. Cada entrada contiene una URL de publicación y puede incluir `Published` con fecha y zona horaria.

La agenda usa la fecha de Japón. La portada identifica en `unavailable` las secciones que fallaron. El feed diferencia una sincronización en curso de una fuente indisponible. Durante la sincronización, la interfaz vuelve a consultar la primera página hasta cuatro veces a intervalos de 15 segundos. Si sigue sin datos, ofrece un reintento manual.
