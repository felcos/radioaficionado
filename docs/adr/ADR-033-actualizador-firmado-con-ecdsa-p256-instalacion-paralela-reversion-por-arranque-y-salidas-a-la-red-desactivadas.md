# ADR-033 — Actualizador firmado con ECDSA P-256, instalacion paralela, reversion por arranque y salidas a la red desactivadas

**Fecha:** 2026-11-26
**Estado:** Aceptada. **Construido y comprobado con dobles locales:** no se envio ni se descargo nada de ningun servidor real; la clave de firma, el servidor y la integracion del Lanzador estan en `PENDIENTES.md`
**PRP:** `prp-plataforma-accesibilidad` (Fases 8 y 9 y webhooks)
**Relacionadas:** ADR-032 (credenciales locales), ADR-024 (modo demo: ninguna salida real), ADR-027 (puerta unica de salida de los servicios en linea)

> Numero: el siguiente libre de `docs/adr` justo antes de crear el fichero (el 032 era el ultimo). El PRP preveia el provisional ADR-016.

## Contexto

Una aplicacion que se actualiza sola es una puerta de entrada: si el servidor o el canal se comprometen, el atacante instala codigo. Ademas, una actualizacion que no arranca deja al usuario sin radio. El PRP exige firma y suma verificadas antes de instalar, consentimiento, instalacion en carpeta paralela y reversion automatica, y una telemetria de fallos opcional, anonima y bajo control.

## Decision

1. **Manifiesto firmado con ECDSA P-256 / SHA-256** (`FirmadorManifiesto`, `VerificadorFirmaActualizacion`, en `Compartido` para que la CLI del mantenedor lo use sin referenciar la infraestructura). Se firma el **texto JSON exacto** (`SobreManifiestoFirmado.Carga`), sin canonicalizacion, y se verifica antes de interpretarlo. La clave publica se configura (ajuste `ClavePublica`); **sin clave publica se rechaza todo**. Ed25519 no se usa: soporte nativo de .NET 10 no verificado y no se quiere un paquete.
2. **Sin retrocesos ni cruces de canal:** un manifiesto autentico de la misma version o anterior nunca se ofrece (repeticion de manifiestos viejos) y el `canal` del manifiesto debe ser el elegido (estable o beta).
3. **Suma SHA-256 por componente y limite de tamano:** la descarga se corta si supera el tamano declarado; nombre de componente y de version se validan para que no salgan de `versiones/` (zip: `ExtractToDirectory` rechaza rutas que escapan).
4. **Consentimiento y modos:** `desactivado` (por defecto, y sin servidor ni clave no hay trafico), `avisar` y `descargar`; **nunca se instala sin consentimiento** (`PrepararAsync` lo exige y la API vuelve a verificar la firma en el servidor, sin fiarse del manifiesto del cliente).
5. **Instalacion paralela y cambio atomico:** `versiones/<v>/` y el puntero `actual.json` (escritura atomica) con `Anterior`, `Confirmada` e `Intentos`. `ResolverVersionAArrancarAsync` (lo llamara el Lanzador) cuenta los arranques sin confirmar y **vuelve a la anterior al tercer intento**; la version nueva llama a `ConfirmarArranqueAsync`. `RevertirAsync` es manual. La version anterior no se borra hasta confirmar.
6. **Fuente (`IFuenteActualizaciones`):** una carpeta local (espejo, memoria USB y doble de pruebas) o HTTPS (nunca redirecciones; HTTP solo a loopback). Sin direccion no hace nada. En demo no comprueba (`ServicioActualizaciones` consulta `IServicioModoDemo`).
7. **Herramienta del mantenedor** en la CLI (`mantenedor generar-claves|sumas|firmar`): la clave privada nunca viaja con la aplicacion; `sumas` publica `SHA256SUMS.txt` por version para que cualquiera verifique la descarga.
8. **Telemetria (`ServicioTelemetria`):** desactivada por defecto; solo tipo de excepcion, traza reducida a metodos (sin rutas, argumentos ni mensajes), version, SO e identificador aleatorio regenerable; **cero escrituras y cero bytes con la telemetria apagada o sin destino** (probado con un destino contador); vista previa del contenido exacto y envio solo de lo aprobado; desactivar borra pendientes e identificador; "borrar todo" tambien. Destino HTTPS propio (`DestinoTelemetriaHttp`) y sin redirecciones; no hay servidor por defecto.
9. **Webhooks (`EmisorWebhooks`):** direcciones **locales o de la red del usuario** (bucle local, 10/8, 172.16/12, 192.168/16, fc00::/7, fe80::/10); se rechazan las publicas y la de metadatos de la nube (169.254/16); se **revalida antes de cada envio** (contra reasignacion de DNS); sin redirecciones; firma HMAC-SHA256 de `marca.cuerpo` con cabecera de marca de tiempo; reintentos 1, 2 y 4 s; pausa de 15 min tras 5 fallos seguidos; secreto cifrado con `IProtectorDatosLocales` (viaja en el paquete solo con frase de paso). En demo no envia nada.

## Consecuencias

- Falta publicar: generar el par de claves, subir manifiesto y paquetes a un servidor y que el Lanzador use `actual.json` (todo diferido por la Regla 4).
- La reversion se basa en que la version nueva llame a `ConfirmarArranqueAsync`: **el Escritorio y el Servicio aun no lo llaman** (anotado en `DEUDA.md`); mientras no lo hagan el Lanzador no debe gestionar versiones.
- El destino de telemetria y el servidor de actualizaciones son del propio usuario o proyecto; no se contrata a terceros.
