# ADR-039: Web: anonimo ve demostracion, con sesion ve datos propios, nunca se mezclan

- Estado: Aceptada
- Fecha: 2026-11-27
- Relacionada con: ADR-007 (Web publica y Servicio local), ADR-024 (modo demo), `docs/analisis/paridad-web-app.md`

## Contexto
El objetivo del usuario es que en la Web (https://ham.felcos.es) se vea lo mismo que en la aplicacion. Hasta entonces el logbook publico, las estadisticas y el mapa mostraban los contactos de todos los usuarios, y `/Logbook/Detalle/{id}` abria cualquier contacto por su identificador. Ademas un visitante sin cuenta no veia ninguna pantalla de operacion.

## Decision
1. **Regla unica en `ServicioDatosWeb`:** sin sesion = demostracion; con sesion e indicativo = solo los contactos propios (`IndicativoPropio` igual al del usuario); con sesion sin indicativo = estado vacio con enlace al perfil (no se sustituye por demo). Con sesion y `?demo=true` en Operacion, demostracion explicita con texto "no son tuyos".
2. **La demostracion es de la Web, no de la BD:** `ProveedorDatosDemoWeb` es determinista, vive en memoria, reutiliza solo `MotorEscenarioDemo` de Aplicacion (la Web no referencia nada de `Infraestructura/Demo` ni del Servicio) y nunca se escribe. Un visitante anonimo no provoca ninguna consulta a la base de datos (prueba de integracion con cadena de conexion a un puerto cerrado). Fechas relativas al dia actual para que los graficos de 12 meses no queden vacios.
3. **Nunca se mezclan** datos demo y reales y toda pagina que muestre demo lleva el banner `_BannerDemo` (etiqueta DEMO, texto y enlaces a iniciar sesion y crear cuenta).
4. **Aislamiento del detalle:** `Logbook/Detalle` solo abre contactos del visitante (demo o propios).
5. **Alcance:** `/Operacion` (solo lectura, 7 escenarios, la Web no controla radio ni transmite), `/Logbook`, `/Estadisticas`, mapa, `/Dxcc`, `/Satelites`, `/Contest`, `/Activaciones` y `/Roster`. El control real sigue solo con sesion por `/ControlRemoto` y `/EstacionCompartida` (ADR-005, ADR-025).
6. Tests: `Web.Tests/Demo/*` y `Web.Tests/Paridad/ParidadWebTests`.

## Alternativas descartadas
- Mantener el logbook comunitario global: expone contactos de otros usuarios sin su consentimiento. Si se desea una vista comunitaria opt-in se abrira un PRP con un origen `Comunidad` en `ServicioDatosWeb`.
- Mezclar demo con datos reales cuando el usuario tiene pocos contactos: confunde y falsea estadisticas.

## Consecuencias
- Positivas: privacidad por defecto, la Web muestra algo util sin cuenta y la paridad con la app es visible; la demo no cuesta consultas.
- Negativas: el "Logbook publico" deja de existir como tal (cambio de comportamiento comunicado en `PENDIENTES.md`); la demo se regenera una vez al dia por proceso (420 QSO).
- Pendiente: DX Cluster y waterfall reales del propietario en `/Operacion` (relay del Servicio, solo lectura; futuro `prp-web-dxcluster-waterfall-real`).
