# ADR-022 — Winlink: pasarela externa, buzon propio como fuente de verdad, contexto solo SQLite y cifrado en reposo

**Fecha:** 2026-11-25
**Estado:** Aceptada (la prueba real con Pat, una cuenta de Winlink, un TNC y un modem ARDOP esta en `PENDIENTES.md`)
**PRP:** `prp-winlink`
**Relacionadas:** ADR-007 (Web publica sin hardware ni datos del usuario), ADR-008 (nombres de BD), ADR-015 (coordinador de PTT), ADR-017 (motor externo como proceso aparte), ADR-018 (reserva de transmision)

> Numero: el PRP pedia "el siguiente libre" y el 020 y el 021 los tomaron la herramienta de pruebas con hardware real y las herramientas extra; este es el 022.

## Contexto

Un radioaficionado que usa Winlink necesita otro programa aparte para el correo. El protocolo de sesion de Winlink (negociacion de propuestas, compresion, acceso seguro por desafio) es grande y arriesgado; existe una pasarela de codigo abierto (Pat, MIT) que ya lo hace por Internet, packet y ARDOP. El buzon puede contener datos personales de emergencias, y las contrasenas de Winlink quedan, en otros programas, en ficheros de configuracion legibles.

## Decision

1. **Pasarela externa, elegida por el usuario.** Pat se lanza como proceso aparte (`PasarelaPat`, detras de `IPasarelaCorreo`): no se incluye ni se descarga. Sustituible por otra pasarela o por el protocolo propio futuro (`prp-winlink-protocolo-propio`). VARA y PACTOR descartados (propietarios).
2. **Integracion por carpeta de trabajo privada por sesion** (decision de la Fase 0, hecha **sin Pat instalado**, con la documentacion publica y la memoria del formato; no verificada con el programa real): `mbox/INDICATIVO/{in,out,sent,archive}` con ficheros `.b2f`; la cola se vuelca en `out`, se lanza `pat --config ... --mbox ... connect ...`, se importa `in` y `sent` confirma lo entregado, y la carpeta se borra siempre. Si la verificacion real demuestra que la API local de Pat es estable y no usa ficheros, se prefiere y se anota aqui.
3. **El buzon propio es la fuente de verdad.** Pat solo ve una copia durante la sesion. Un mensaje solo pasa a "enviado" cuando la pasarela confirma la entrega; si la sesion falla, sigue en cola (no se pierde).
4. **Contexto de base de datos propio, solo SQLite** (`ContextoCorreoRadio`, fichero `correo/correo.db`, historial de migraciones `__historial_correo`): no se registra en la Web y no puede llegar a PostgreSQL (ADR-007). WAL y `synchronous=FULL` en cada conexion para que un corte brusco no pierda mensajes confirmados. Duplicados por indice unico filtrado sobre `Mid`.
5. **Cifrado en reposo del cuerpo y de los adjuntos**, activado por defecto, con un componente compartido `IProtectorDatosLocales` (Dominio) implementado por `ProtectorDatosLocales`: una clave maestra de 256 bits (AES-GCM, el proposito del modulo va como dato asociado autenticado) protegida con Data Protection (DPAPI en Windows) y exportable con frase de paso (PBKDF2-SHA256, 600000 iteraciones). Asunto y metadatos en claro para poder buscar. Si el fichero de clave existe pero no se puede leer, **no se crea una clave nueva** (dejaria ilegible lo guardado sin avisar). El cifrado es solo local: lo transmitido por radio no se cifra (restriccion legal de la radioaficion) y la ayuda y el aviso legal lo dicen.
6. **Credenciales.** La contrasena va al almacen cifrado (`IAlmacenCredenciales`, `ServicioExterno.Winlink`) o no se guarda (se pide en cada sesion y no se persiste). El fichero de configuracion de la pasarela, con la contrasena, existe solo durante la sesion, en una carpeta con ACL del usuario (o 0700/0600), nunca en la linea de comandos; la salida de la pasarela se limpia de la contrasena antes de mostrarla; se borra siempre (sobrescribiendo) y las carpetas de una ejecucion anterior y su proceso se limpian al arrancar.
7. **Verificacion del ejecutable.** Solo `pat` o `pat.exe`; huella SHA-256 registrada al primer uso con version y confirmacion expresa; si cambia, hay que confirmar de nuevo antes de usarlo.
8. **Un proceso por sesion, con terminacion garantizada.** `EjecutorProcesoExterno` (`IEjecutorProceso`, generaliza el gestor de procesos para herramientas externas): `ArgumentList`, sin shell, tiempo maximo, arbol de procesos terminado al agotarse, cancelar o desechar (cierre de la app), y una unica sesion a la vez (409). Un objeto de trabajo de Windows para el caso de muerte abrupta del padre queda en `DEUDA.md`; mientras tanto, la limpieza al arrancar mata el PID registrado.
9. **Acceso solo local.** API `/api/correo/*` y pagina `/{cultura}/Correo` rechazan todo lo que no venga de loopback o lleve cabeceras de reenvio, y la API exige ademas la cabecera del panel. El acceso por PIN de la red local del modo emergencia NO incluye estas rutas. El hub `/hubs/correo` solo emite y aborta conexiones no locales. En la Web publica no existe ni ruta, ni hub, ni servicio, ni contexto (probado).
10. **Transmision de radio.** Packet y ARDOP exigen: aviso legal aceptado, transmision activada en el modulo de Packet, enlace con el TNC conectado (packet) o modem accesible (ARDOP) y la reserva de transmision (`IReservaTransmision`, pausa baliza y digipeater). Las sesiones programadas son solo por Internet. El modo de demostracion usa un servidor simulado en proceso y nada sale a Internet ni a la radio.
11. **Cola para otros modulos:** `IEncoladorCorreo` (Dominio) con origen indicado; el canal de Winlink de emergencias traducira EnCola a Pendiente, Enviado a Entregado, Error a Fallido.
12. **Copia de seguridad:** punto de extension `IFuenteBackup` en `ServicioBackup` (parametro opcional del constructor, comportamiento original intacto); el buzon entra solo si el usuario lo activa (`VACUUM INTO` consistente) y nunca la contrasena ni la clave; se avisa de que la clave se guarda aparte.
13. **Recursos i18n propios.** Los textos van en `RecursoCorreo.es.resx` y `RecursoCorreo.en.resx` (claves `Cor_*`), no en el recurso compartido: el resto de idiomas cae al espanol. Solo se anadio `Conf_Servicio_Winlink` al compartido, que exige el test de cobertura del enumerado `ServicioExterno`.

## Consecuencias

- Hay que instalar Pat para enviar y recibir de verdad; sin el, se puede redactar, encolar, leer y buscar (modo sin pasarela).
- Los nombres de opciones, las direcciones de conexion, el formato de configuracion, los mensajes de error y los codigos de salida de Pat estan sin verificar: la clasificacion de causas es tolerante y todo esta en `PENDIENTES.md`.
- `ServicioExterno.Winlink` se excluye de la restriccion CHECK de `RegistroConfirmacion` (como `RelayWeb` y `AprsIs`) para no cambiar el modelo ya migrado.
- Un tercer contexto de base de datos aparece en `SCHEMA.md`; nombres PascalCase como en SQLite; sin migracion de PostgreSQL.
- Quedan para PRP futuros: protocolo de sesion propio, par a par, pasarela propia, formularios de Winlink Express, lista de pasarelas cercanas y correo a Internet con listas.
