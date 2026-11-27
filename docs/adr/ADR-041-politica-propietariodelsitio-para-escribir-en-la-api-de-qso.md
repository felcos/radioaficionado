# ADR-041: Politica PropietarioDelSitio para escribir en la API de QSO

- Estado: Aceptada
- Fecha: 2026-11-27
- Relacionada con: ADR-007, ADR-039, auditoria de seguridad 2026-11-26 (H1)

## Contexto
`QsoApiController` aceptaba crear, sincronizar y eliminar contactos de la tabla global `qsos` a cualquier usuario autenticado (cookie o clave de API) y devolvia las `Notas` a cualquier visitante anonimo. Cualquier cuenta registrada podia borrar o falsear el log global.

## Decision
1. **Politica `PropietarioDelSitio`** (`Web/Autenticacion/PoliticaPropietarioDelSitio.cs`): requiere usuario autenticado (esquemas `ApiKey` e Identity) y que su Id o nombre de usuario figure en `Sitio:Propietarios` (lista de indicativos o Id, sin distinguir mayusculas).
2. **Por defecto la lista esta vacia: nadie** puede crear, sincronizar ni borrar por la API. La lista se define en `appsettings.Production.json` del servidor, que ningun cambio de codigo ni publish sobreescribe.
3. La lectura anonima (`GET /api/qsos`) sigue publica pero **sin `Notas`**.
4. Tope de 500 QSO por lote y `[RequestSizeLimit]` en el lote de sincronizacion.
5. Tests: `Web.Tests/Api/QsoApiAutorizacionTests`.

## Alternativas descartadas
- Restringir por rol de Identity: no hay roles en el modelo y anadirlos exige migracion.
- Cerrar tambien la lectura anonima: se deja como decision del usuario (quitar `[AllowAnonymous]`).

## Consecuencias
- Positivas: el log global no se puede alterar desde una cuenta cualquiera.
- Negativas: hasta rellenar `Sitio:Propietarios` en el servidor, la sincronizacion del Servicio hacia la Web falla con 403. Ademas el cliente de sincronizacion del Servicio usa `Bearer` y no `X-Api-Key` (contrato roto ya registrado en `DEUDA.md`); al alinearlo, la clave de API debe pertenecer a un propietario.
- Pendiente de comprobar en produccion: anadir el usuario a `Sitio:Propietarios` y probar `POST /api/qsos` (`PENDIENTES.md`).

## Actualizacion 2026-11-27

Revision 2026-11-27, H1: el nombre de usuario es editable y se registra sin verificar, por lo que **no** se usa para autorizar. La politica compara SOLO el Id de usuario (`NameIdentifier`) con `Sitio:Propietarios`. Lo anterior que menciona "nombre o indicativo" queda sustituido por esto.
