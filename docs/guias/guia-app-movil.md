# Guia de la app movil

> Para operadores que usan la app movil (Android e iOS) como mando a distancia de su estacion o de una estacion compartida. Formato pensado para lector de pantalla.

## 1. Iniciar sesion

1. Abre la app e introduce la direccion del sitio, tu correo y tu contrasena.
2. La app obtiene una **credencial propia del dispositivo**; la contrasena no se guarda nunca en el telefono. La credencial vive en el almacen seguro del sistema (Keychain en iOS, Keystore en Android).
3. La sesion dura hasta 30 dias sin uso (90 como maximo) y la credencial se renueva sola.
4. Para cerrar un telefono perdido: desde la web, **Dispositivos moviles**, **Revocar**.

## 2. Unirse a una estacion

1. Pide al propietario una **invitacion** (enlace o codigo).
2. En la app, **Unirse a una estacion** y pega el codigo. Veras el rol (solo escucha, invitado, operador), los limites y su caducidad.
3. Si la invitacion esta caducada, agotada o revocada la app lo dice con el motivo. Un codigo incorrecto da un mensaje generico.
4. Si el propietario exige aprobacion local, quedaras **pendiente** (solo escucha) hasta que apruebe en el PC de su casa.
5. La primera vez puede pedirte aceptar el **aviso legal** de la estacion.

## 3. Turnos de transmision

- Pulsa **Pedir turno**. Si nadie transmite, lo obtienes; si no, entras en la **cola** y ves tu posicion.
- Con el turno puedes cambiar frecuencia y modo (dentro de tus limites) y transmitir con el boton de PTT.
- **PTT con latido**: mientras mantienes el PTT la app envia un latido continuo; si el telefono pierde la conexion, la app se pone en segundo plano o pierdes el turno, la estacion **suelta el PTT sola**. Hay ademas un limite de transmision continua.
- El turno termina por tiempo maximo (600 s por defecto), por inactividad (60 s) o porque el propietario toma la radio. Tambien puedes **liberarlo** o **cederlo**.
- Fuera de los limites de tu licencia (banda, modo, potencia) la orden se rechaza con el motivo.

## 4. Emergencias sin conexion

- Desde **Emergencias** redactas un mensaje (formularios normalizados, texto libre) aunque no haya cobertura.
- El mensaje entra en una **cola local cifrada** del telefono y se reenvia solo cuando hay conexion. El estado se ve siempre con texto: pendiente, enviando, entregado, fallido.
- Se envia al **buzon de emergencias de la web**, que lo reenvia a la estacion de casa del propietario. La web no controla la radio ni interpreta el mensaje. Detalle en `guia-emergencias.md`.
- Si la tabla del buzon no existe en el servidor, la web responde 503 y la app **conserva** el mensaje en su cola.
- Si la cola no se puede descifrar (por ejemplo tras restaurar el telefono) la app conserva una copia `cola-emergencias.ilegible` y no sobreescribe nada. El aviso en pantalla de este caso esta pendiente de comprobar (PENDIENTES.md).

## 5. Cola cifrada y datos en el telefono

- La cola de emergencias se cifra con una clave que guarda el almacen seguro del sistema.
- Si el sistema no devuelve la clave, la app **no genera una nueva** encima de una cola existente (para no perder los mensajes).
- Cerrar sesion no borra los mensajes pendientes de emergencia.

## 6. Temas e idioma

La app ofrece los temas del proyecto (azul claro por defecto, oscuro, suaves, alto contraste, daltonismo), cambiables en caliente; los graficos y el waterfall tambien los siguen. Idiomas: espanol e ingles.

## 7. Accesibilidad

- Objetivos tactiles de al menos 44 puntos.
- Compatible con lector de pantalla (VoiceOver y TalkBack): botones con nombre, estados con texto.
- El estado nunca depende solo del color.
- Se respetan las preferencias del sistema de texto grande y menos movimiento.
- Modo de **bajo consumo**: reduce la frecuencia de espectro y decodificaciones.

## 8. Problemas frecuentes

| Sintoma | Que hacer |
|---|---|
| "Estacion no disponible" | La estacion de casa esta apagada, sin compartir o en modo demo. |
| No puedo transmitir | Rol solo escucha, aprobacion pendiente, licencia caducada o sin turno. |
| Se me cierra la sesion | Credencial revocada desde la web o inactividad de mas de 30 dias. |
| Mensaje de emergencia pendiente | Sigue en cola; se enviara con conexion. Puedes reintentar o cancelar. |
