# HaroNavi · Registro del refactor

## Estado al 7 de diciembre de 2026

| Objetivo | Estado | Verificación |
| --- | --- | --- |
| Identidad y navegación | Completado | Marca y eslogan, barra lateral anclada, seis destinos accesibles en móvil, ruta de Perfiles vacía y colores de grupo. En Edge, la isla se retrae al bajar, se abre al tocar Inicio sin navegar y vuelve al subir. |
| Portada y Actualidad | Completado | News, Events y Releases cargan desde la API. En escritorio de 1352 × 700, la barra siguió a 22 px del borde superior y el final del radar quedó a 18 px del inferior al continuar el scroll. En móvil se verificó el selector de vista. |
| Ameblo | Piloto operativo | RSS oficial de Morning Musume 15ki. Al recorrer todas las páginas se obtuvieron 30 entradas únicas. Se verificaron imágenes, autoría, filtros y recuperación después de reiniciar la API. |
| Pantallas interiores | Completado | Tailwind y su configuración retirados. News y Releases permiten buscar, abrir detalles y volver. Se verificaron agenda, eventos y diálogo de filtros en escritorio y móvil. |
| Instagram seleccionado | Operativo | Meta devolvió el embed del post oficial DM5Kl01J_x-. La página de Instagram identificó la cuenta morningmusume_official. La tarjeta es accesible seleccionando Instagram en el filtro de fuente. Al desconocerse su fecha exacta, aparece después de los posts fechados. |
| Instagram automático | Implementado, pendiente de validación con Meta | El sincronizador usa Business Discovery y conserva el último resultado por URL. Esta instalación carece de credenciales de Meta para probar la descarga automática desde la cuenta piloto. |

## Puntos de entrada

- Frontend local en http://localhost:5173/ y API en http://localhost:5241/api.
- Navegación en `frontend/src/layout/Layout.jsx`. Portada en `frontend/src/pages/Home.jsx` y tarjetas en `frontend/src/components/BlogFeed.jsx`.
- El endpoint `GET /api/feed` admite `after`, `source`, `groupId` y `author`. El cursor devuelto permite continuar la lectura de la misma selección.
- El RSS de Ameblo se actualiza cada 15 minutos. La API guarda los archivos de publicaciones en la carpeta HaroNavi de los datos locales del usuario que ejecuta el backend. Se pueden configurar las rutas con `BlogFeed:File` e `Instagram:File`.
- Fuentes de Instagram en `backend/HpNetwork.Api/HpNetwork.Api/appsettings.json`. La lista de posts seleccionados funciona independientemente de la sincronización automática.
- Las compilaciones de Vite y .NET finalizaron correctamente. .NET reportó la advertencia previa NU1903 para Microsoft.OpenApi 2.4.1.

## Próximo objetivo

Validar Business Discovery con una cuenta profesional y un token de Meta autorizados. El backend lee `Instagram__UserId` e `Instagram__AccessToken` del entorno. Comprobar que una publicación obtenida de Meta aparece una sola vez en el filtro Instagram y mantiene el enlace original tras reiniciar el servicio. Registrar aquí el resultado antes de ampliar la cobertura a otro grupo.
