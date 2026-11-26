# ADR-034 — Extensiones solo de datos y de proceso externo con permisos, y paquetes de configuracion con secretos cifrados y reversion

**Fecha:** 2026-11-26
**Estado:** Aceptada
**PRP:** `prp-plataforma-accesibilidad` (Fases 1, 4 y 7)
**Relacionadas:** ADR-032 (credenciales locales), ADR-022 (cifrado en reposo con clave local), ADR-029 (atajos y accesibilidad se exportan con el paquete)

> Numero: el siguiente libre de `docs/adr` justo antes de crear el fichero (el 033 era el ultimo). El PRP preveia el provisional ADR-017.

## Contexto

Ampliar la aplicacion sin tocar su codigo y llevar la configuracion a otro equipo son dos riesgos de seguridad: una extension con codigo en proceso lo ve todo, y un paquete de configuracion que filtra secretos o que corrompe a medias la configuracion destruye confianza.

## Decision

### Extensiones
1. **Nunca se carga codigo de una extension en la aplicacion.** Solo extensiones de **datos** (temas, idiomas, plantillas y tablas, con ficheros listados en el manifiesto) y de **proceso externo** (un programa que el usuario lanza y que usa una credencial local). Las extensiones con codigo en proceso y aislamiento son el futuro `prp-extensiones-codigo`.
2. **Manifiesto `extension.json` validado** (`ManifiestoExtension.Validar`): id, version, tipo, permisos conocidos, contribuciones con rutas relativas seguras (sin `..`, raiz ni unidad) que deben existir. Un manifiesto invalido no se instala y explica cada motivo con codigos estables.
3. **Permisos concedidos por el usuario, uno a uno y revocables**, guardados **fuera** de la carpeta de la extension (`extensiones-estado.json`): ni la extension ni un paquete importado pueden concederse permisos a si mismos, y los permisos efectivos son los concedidos que ademas pide el manifiesto vigente. Una extension de proceso recibe una credencial local con solo esos permisos (propietario `extension:<id>`); cambiar permisos revoca la anterior y crea otra; desinstalar quita ficheros, estado y credenciales. El rechazo de una operacion sin permiso (`Comprobar`) se anota en el registro de cambios.
4. **Solo desde una carpeta local** (sin tienda en linea); la copia no sigue enlaces simbolicos y tiene limites (500 ficheros, 50 MB).

### Paquetes de configuracion
5. **Zip con `manifiesto.json`** (esquema, version de la aplicacion, areas y SHA-256 de cada fichero) y lista cerrada de ficheros reconocidos por area (configuracion, accesibilidad y atajos, perfiles, herramientas, alertas, servicios, plataforma, extensiones). **No incluye el libro de contactos (se exporta como ADIF) ni secretos por defecto.**
6. **Secretos fuera salvo peticion expresa:** sin ella se quitan de los JSON los campos con nombre secreto (`SaneadorDiagnostico.EsCampoSecreto`, lista centralizada y probada); al importar un paquete sin secretos se **conservan** los valores secretos del equipo destino. Con frase de paso (minimo 8) los secretos (clave local via `IProtectorDatosLocales.ExportarClave` y los secretos de webhooks) viajan en `secretos.cifrado` (PBKDF2-SHA256 600000 + AES-GCM, `CifradorFrasePaso`); una frase incorrecta no cambia nada.
7. **Importacion segura:** tope de 200 MB y de descompresion, rutas relativas sin salir de la carpeta, sumas verificadas, areas desconocidas ignoradas con aviso, **esquema posterior: se importa solo lo reconocible y se avisa**, vista previa (nuevo, modificado, sin cambios), copia previa de lo que se va a tocar y **reversion completa si algo falla a medias** (ficheros nuevos retirados, antiguos restaurados). Un solo importador a la vez (409).
8. **Copias verificables:** cada copia lleva `manifiesto-copia.json` con sumas; `VerificarAsync`, `RestaurarAsync` (total o parcial; las bases de datos solo con confirmacion; **siempre tras una copia del estado actual**, y esperando a que su nombre no coincida con el de la copia restaurada, porque la copia previa la habria sobrescrito) y retencion por antiguedad (`PoliticaRetencionCopias`: la mas reciente de cada dia, semana y mes; la mas reciente nunca se borra; si la copia nueva falla se conserva la anterior y no se aplica la retencion). `ServicioBackup` y `IServicioBackup` no pierden ningun metodo (clase parcial e interfaz nueva `IRestauradorBackup`).
9. **Carpeta de datos configurable** (`ResolutorCarpetaDatos`: entorno, puntero fuera de la carpeta movida, modo portable con `portable.flag`) y **bloqueo** (`BloqueoCarpetaDatos`) para carpetas compartidas entre equipos. La resolucion existe y esta probada; **los servicios existentes aun calculan su propia ruta** (`DEUDA.md`).

## Consecuencias

- Una extension de proceso externo con permiso `control` puede transmitir: la pantalla lo avisa al pedir permisos y todo queda en el registro de cambios.
- Los paquetes son portables entre equipos del mismo usuario; las credenciales de servicios externos (LoTW, QRZ...) se vuelven a introducir porque su cifrado depende del equipo (la clave local si viaja, con frase de paso).
