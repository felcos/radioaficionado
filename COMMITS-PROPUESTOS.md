# Mensajes de commit propuestos (NO ejecutados)

> Redactados 2026-11-26. Nada se ha commiteado ni subido. Orden sugerido: commits pequenos por area, en rama `feature/plataforma-completa` desde `main` (GitFlow, Art. 31).
> Antes de commitear: revisar `PENDIENTES-RESUMEN.md` seccion 1, borrar `.snapshots_tmp_baseline.sql`, `git rm --cached logs/*.log`, y correr `dotnet test` (la puerta `hooks/puerta_git.py` lo exige).
> Cada mensaje termina con la linea: `Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>`

1. `feat(hamlib): control de radio con rigctld empaquetado, catalogo de radios y proxy rigctl con dump_state`
2. `feat(temas): sistema de 10 temas con tokens, contraste WCAG, temas propios y programacion horaria`
3. `feat(i18n): textos es/en completos de Escritorio y nombres de radio, con pruebas de paridad`
4. `feat(sdr): DSP, motor de receptores, fuentes IQ, grabacion y comparticion (ADR-019)`
5. `feat(herramientas): 14 calculadoras, memorias de radio, integracion SatDump y NEC (ADR-021)`
6. `feat(winlink): correo por pasarela Pat con codec B2F y proteccion de datos locales (ADR-022)`
7. `feat(emergencias): formularios, cola con reenvio, acceso por PIN y middleware (ADR-023)`
8. `feat(demo): grabacion y reproduccion de sesiones .rasesion y modo demo aislado (ADR-024)`
9. `feat(estacion): roles, invitaciones, pares WebRTC y arbitro de turnos (ADR-025/026)`
10. `feat(postgres): migracion de estacion compartida preparada, sin aplicar`
11. `feat(servicios): QRZ, HamQTH, calendario, POTA/SOTA, premios y push simulado (ADR-027/028)`
12. `feat(confirmaciones): sincronizador y pasarela web de confirmaciones (ADR-030)`
13. `feat(plataforma): accesibilidad, paquetes de configuracion, backups, CLI, OpenAPI, actualizador, telemetria y webhooks (ADR-029, 032-034)`
14. `test(hardware): herramienta ra-pruebas con 43 pruebas HW y guias de hardware real (ADR-020)`
15. `fix(seguridad): auditoria global 2026-11-26: XSS en panel local, actualizador, paquetes, proxy rigctl, Direwolf y API de QSO`
    - Cuerpo: escapa texto externo en 4 JS y sanea spots de DX Cluster (C1); clave publica incrustada y exclusion de Actualizaciones del paquete (H2); rutas de ejecutables fuera del paquete y lista cerrada de nombres (H3); el proxy cierra conexiones con aspecto HTTP (H4); AGWPORT 0 y aviso de puertos expuestos en Direwolf (H5); politica PropietarioDelSitio y Notas fuera del GET publico (H1).
16. `fix(tests): estabiliza pruebas de Infraestructura (serie, reloj de sesion, secretos de ejemplo)`
17. `docs: ADR-019 a 035, specs vivas, ARQUITECTURA, ROADMAP, PENDIENTES y auditoria de seguridad`
