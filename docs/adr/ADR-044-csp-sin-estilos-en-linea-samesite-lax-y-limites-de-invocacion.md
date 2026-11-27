# ADR-044: CSP sin estilos en linea, cookie SameSite=Lax y limites de invocacion

- Estado: Aceptada
- Fecha: 2026-11-27
- Relacionada con: auditoria de seguridad 2026-11-26 (M3, M4, M7, M8, M13, M14)

## Contexto
La CSP conservaba `style-src 'unsafe-inline'` por los atributos `style=` de las vistas; la cookie de sesion no fijaba `SameSite` de forma explicita; los hubs no limitaban invocaciones por conexion y el login solo tenia el bloqueo de cuenta de Identity.

## Decision
1. **`style-src 'self'`** en Web y Servicio. Los atributos `style=` de vistas y los generados con `innerHTML` pasan a clases (`paginas.css`, `paridad.css`, `diseno.css`, `operacion.css`, `paneles.css`). Los estilos dinamicos se asignan por CSSOM (`element.style.x = ...`), que la CSP permite; los anchos de barras de progreso del servidor usan clases `ra-par-w-0..100`; el tamano de texto del usuario usa `data-tamano-texto` con reglas `html[data-tamano-texto="101".."200"]`. Los tests recorren vistas y scripts y fallan si reaparece un atributo `style`.
2. **Cookie de sesion `SameSite=Lax` (explicito), no Strict.** Con Strict, el enlace de verificacion de correo o de restablecimiento (que se abre desde el cliente de correo, navegacion de nivel superior entre sitios) llegaria sin sesion y el usuario veria la pagina como anonimo. La proteccion CSRF la dan el token antiforgery de todos los POST y la comprobacion de `Origin` de los hubs.
3. **`FiltroLimiteInvocacionesHub`** (`IHubFilter`, Web): ventana deslizante por conexion (120 invocaciones en 10 s por defecto; `Hubs:LimiteInvocaciones:Maximo` y `VentanaSegundos`). Al superarse lanza `HubException` y la conexion sigue viva.
4. **Limite estricto por IP** en `RateLimitingMiddleware`: POST a `Cuenta/IniciarSesion`, `Registrar`, `OlvideContrasena`, `RestablecerContrasena` y `ConfirmarEmail`, 15 por minuto y IP (ventana deslizante, `RateLimiting:CuentaMaximoPorMinuto`), con 429 y `Retry-After: 60`.
5. **Servicio, entorno al arrancar** (`VerificadorEntornoServicio`): si Kestrel escucha fuera de loopback con el acceso por red desactivado, se aborta el arranque (salvo `Servicio:PermitirEscuchaFueraDeLoopback=true`, que solo avisa); si la carpeta de datos esta en OneDrive, Dropbox, Google Drive, iCloud, MEGA o pCloud se avisa en el log.
6. **Estacion compartida**: el panel del propietario marca "Sin verificar" (texto y estilo de aviso, no solo color) a los miembros cuyo claim `ra:indicativo_verificado` no es `si` (sin claim cuenta como no verificado, igual que `ClaimsCuenta.EsIndicativoVerificado`).

## Consecuencias
- Positivas: una inyeccion HTML ya no puede aplicar estilos (ocultar o suplantar interfaz); menos superficie de fuerza bruta y de inundacion de hubs; configuracion de red incoherente detectada al arrancar.
- Negativas: los estilos dinamicos nuevos deben ir por clases o CSSOM; el limite por IP puede afectar a varios usuarios tras la misma IP si el proxy no reenvia la IP real (se usa `UseForwardedHeaders`).
- Pendiente: el Servicio no tiene filtro de hub propio (solo loopback); la Web limita el ritmo, no el tamano de los mensajes de hub.
