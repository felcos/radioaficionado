# ADR-037: CSP con nonce y cabeceras de seguridad en Servicio y Web

- Estado: Aceptada
- Fecha: 2026-11-27
- Relacionada con: ADR-007 (separacion Web y Servicio), ADR-029 (accesibilidad), auditoria de seguridad 2026-11-26 (M7, C1)

## Contexto
La auditoria de seguridad del 2026-11-26 encontro que ni el Servicio local (origen privilegiado: `localhost:5200`, con acceso a `/api/*`, PTT y credenciales) ni la Web publica enviaban cabeceras de seguridad. Cualquier XSS (por ejemplo texto de un DX Cluster escrito con `innerHTML`) se convertia en control total. Las vistas usaban scripts en linea y manejadores `on*=`, lo que impedia una politica de contenido estricta.

## Decision
1. **Un solo constructor de politica** en `Compartido/Seguridad/PoliticaCabecerasSeguridad` (usado por Servicio y Web): `default-src 'self'`, `script-src 'self' 'nonce-{n}'` (sin `unsafe-inline` en scripts), `style-src 'self' 'unsafe-inline'`, `img-src 'self' data: blob:` mas las teselas de mapa, `font-src 'self' data:`, `connect-src 'self' ws: wss:`, `object-src 'none'`, `frame-ancestors 'none'`, `base-uri 'self'`, `form-action 'self'`.
2. **Nonce por peticion** (16 bytes aleatorios en Base64 URL-safe sin relleno), guardado en `HttpContext.Items`; cada `<script>` en linea de las vistas lo lleva. Los manejadores `on*=` se sustituyen por `data-*` y `addEventListener` (en la Web, `data-confirmar`).
3. **Cabeceras fijas:** `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: strict-origin-when-cross-origin` (las teselas de OpenStreetMap exigen Referer), `Permissions-Policy` restrictiva y `Cross-Origin-Opener-Policy: same-origin`.
4. **Middleware** `CabecerasSeguridadMiddleware` en Servicio y en Web. Origenes de imagen ampliados: CARTO (Servicio) y OpenStreetMap (Web); se extienden en `OrigenesImagen`.
5. **Origen de los hubs:** `HubRelayRig` valida `Origin` con `ComprobadorOrigenHub`.
6. **Pagina de invitado del SDR:** sin script en linea (no necesita nonce), `Cache-Control: no-store` y `Referrer-Policy: no-referrer` propios.
7. Tests: `Servicio.Tests/Seguridad/CabecerasSeguridadMiddlewareTests`, comprobacion en la Web de registro (`SeguridadMediumAuditoriaTests`) y escaneres de vistas sin `on*=` ni scripts sin nonce.

## Alternativas descartadas
- `unsafe-inline` en scripts: anula el objetivo de la CSP.
- Hash de cada script en lugar de nonce: obliga a recalcular al editar cualquier vista y no sirve para scripts con datos serializados.
- Quitar tambien `unsafe-inline` de estilos ahora: las vistas tienen unos 100 atributos `style=`; queda como deuda.

## Consecuencias
- Positivas: un XSS ya no puede ejecutar script inyectado ni cargar recursos ajenos; clickjacking bloqueado; misma politica en las dos aplicaciones.
- Negativas: todo script en linea nuevo debe llevar nonce (un test lo vigila); los mapas dependen de la lista de origenes de imagen; los estilos siguen permitiendo `unsafe-inline`.
- Pendiente (`DEUDA.md`): quitar `unsafe-inline` de `style-src`, `Cross-Origin-Resource-Policy`, informe de violaciones (`report-to`). Comprobar en produccion que no hay "Refused to execute inline script" en ninguna pantalla (`PENDIENTES.md`).
