# Resultados de las pruebas con hardware real

Aqui deja `ra-pruebas` una carpeta por ejecucion (`AAAAMMDD-HHMMSS-<escenario>`) con un JSON por prueba, `informe.json` (con sello SHA-256), `informe.md`, `pendientes-bloque.md` y, tras las pruebas de radio, `ficha-<modelo>.md`. Tambien el historial de latencias y las capturas IQ si usas `--grabar`.

- **No se versiona** (esta carpeta esta ignorada por git, salvo este fichero): los informes pueden contener datos tuyos aunque pasan por un filtro de secretos.
- No contiene contrasenas, claves, tokens ni direcciones IP: se sustituyen por una marca y se te avisa.
- Para compartir un resultado: `ra-pruebas exportar` crea un `.zip` sin registros de la aplicacion. Lo copias tu a mano; la herramienta no envia nada.
- Guia: `docs/guias/pruebas-hardware.md`.
