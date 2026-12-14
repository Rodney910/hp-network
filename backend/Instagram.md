# Instagram en el BE

Al arrancar, el BE precarga metadatos de las últimas 24 horas y amplía la ventana a 72 horas en segundo plano. El feed conjunto espera a que ambas fuentes cubran la primera página de 12 entradas y consulta fechas anteriores si hace falta para completarla. Prioriza los perfiles filtrados y conserva resultados anteriores durante la renovación. La galería y los archivos multimedia se consultan bajo demanda. Sin Python queda disponible el extractor nativo de perfiles recientes. No se guarda historial de Instagram en disco.

## Despliegue

El paquete de .NET incluye `requirements.txt` y `Scraping/instaloader_worker.py`. Instala Python 3.12, crea un entorno con `python3.12 -m venv .venv` y ejecuta `.venv/bin/python -m pip install -r requirements.txt`. Define `Instagram__Instaloader__Python` con la ruta absoluta del intérprete del entorno. En Windows usa `py -3.12` y `.venv/Scripts/python.exe`. En desarrollo se detecta `backend/.venv`.

| Variable | Valor en producción |
| --- | --- |
| `Instagram__Instaloader__Enabled` | `true` |
| `Instagram__CacheMinutes` | 10 minutos en RAM |
| `Instagram__MediaCacheMB` | 128 MiB para multimedia, más transferencias en curso |
| `Instagram__ParallelAccounts` / `Instagram__ParallelVideos` | 4 consultas / 1 video |
| `Instagram__Instaloader__RecentPosts` / `Instagram__MaxNewPages` | 12 entradas por página / 12 páginas nuevas por cuenta y consulta |
| `Instagram__Instaloader__TimeoutSeconds` | 60 segundos por operación de Python |

El primer acceso a un video descarga hasta 128 MiB antes de servir rangos. Al reiniciar se vacía la caché. Las pausas de Instagram y el límite de páginas pueden dejar resultados parciales. Verifica el acceso a Instagram desde la IP del servidor.

El medidor `HaroNavi.Backend` expone `haronavi.instagram.duration` (ms), `.media` (resultados de caché y descarga), `.bytes` y `.pauses`. Los registros de consultas incompletas indican cuántas cuentas fallaron.
