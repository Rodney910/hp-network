# HaroNavi en Azure y Netlify

El repositorio incluye la configuración de compilación. No crea recursos ni inicia despliegues.

## API en Azure App Service

- Contenedor Linux x64. Desde la raíz se construye con `docker build --platform linux/amd64 -t haronavi-api:local ./backend`. Escucha en el puerto `8080`. Usa `/api/health` para comprobar que la API responde.
- Activa **HTTPS Only** en App Service. En el contenedor principal configura el puerto de destino `8080`. En el modelo clásico se usa `WEBSITES_PORT`.
- Usa [la plantilla de variables](backend/azure-appsettings.example.json) y sustituye el origen de ejemplo por el dominio HTTPS exacto de Netlify, sin rutas. Para otro dominio añade `Cors__AllowedOrigins__1`. Deja el CORS de Azure sin configurar porque lo gestiona la API. Habilita las cabeceras reenviadas únicamente detrás del proxy de App Service.
- Mantén `WEBSITES_ENABLE_APP_SERVICE_STORAGE=true`. El contenedor escribe en `/home/haronavi/ameblo.json` y `/home/haronavi/profiles`. Comienza con una instancia para evitar escrituras simultáneas. [Instagram](backend/Instagram.md) usa memoria.

## Web en Netlify

[netlify.toml](netlify.toml) configura la carpeta `frontend`, Node 22, la compilación y las rutas de React. Define `VITE_API_URL` antes de compilar, por ejemplo `https://mi-api.azurewebsites.net/api`. Usa el dominio real que asigne Azure. Esta variable es pública.

## Comprobaciones al tener los servicios

Verifica los enlaces HTTPS desde Netlify, la recarga de una ruta interna, el acceso a Instagram desde Azure y que los datos de Ameblo y perfiles sobrevivan a un reinicio.
