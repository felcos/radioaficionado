# Guia del usuario de la web de RadioAficionado

> Para operadores que usan la web publica (`https://ham.felcos.es`). Formato pensado para lector de pantalla: encabezados jerarquicos, pasos numerados y tablas con cabecera. El estado se indica siempre con texto, nunca solo con color.

## 1. Registro y verificacion del correo

1. Abre **Registrarse**.
2. Escribe tu **indicativo** (se guarda en mayusculas y es tu nombre de usuario), tu nombre, tu correo y una contrasena que cumpla la politica (longitud y variedad de caracteres).
3. Si el indicativo o el correo ya existen, la web muestra un mensaje unico y generico (no revela cual de los dos esta repetido).
4. Te llega un correo con un enlace de verificacion. Abrelo para **confirmar tu correo**. Mientras no lo confirmes, algunas funciones (recuperar la contrasena, por ejemplo) no estaran disponibles.
5. Si el correo no llega: revisa la carpeta de spam y vuelve a pedirlo desde **Mi cuenta**. Si sigue sin llegar, el administrador puede verificarte a mano (ver `guia-administrador-web.md`).

## 2. Cambiar la contrasena y recuperarla

- **Cambiarla** (sabes la actual): **Mi cuenta**, **Cambiar contrasena**. Pide la actual y la nueva. Tras cambiarla, las demas sesiones abiertas se cierran en como maximo un minuto.
- **Olvide mi contrasena**: en la pantalla de inicio de sesion pulsa **Olvide mi contrasena**, escribe tu correo y abre el enlace que recibas. El mensaje de la web es siempre el mismo exista o no la cuenta (para no revelar quien esta registrado). El enlace caduca.
- Tras varios intentos fallidos la cuenta se bloquea un tiempo. El mensaje de inicio de sesion no distingue "contrasena incorrecta" de "cuenta bloqueada".

## 3. Modo demostracion y datos propios

| Situacion | Que ves |
|---|---|
| Sin iniciar sesion | Datos de **demostracion** generados en memoria. No son de nadie. |
| Con sesion iniciada | **Solo tus contactos**. Nunca se mezclan con la demostracion ni con los de otros usuarios. |

Para tener datos propios importa tu ADIF o conecta tu estacion (secciones 4 y 5). Las paginas de demostracion llevan un aviso visible de que los datos son simulados.

## 4. Paginas

| Pagina | Para que sirve |
|---|---|
| **Operacion** | Vista principal: estado de la radio, frecuencia, modo, decodificaciones y control remoto si tu estacion de casa esta conectada. Sin estacion conectada muestra la demostracion. |
| **Logbook** | Tu libro de contactos: buscar, filtrar, importar y exportar ADIF. |
| **Estadisticas** | Contactos por banda, modo, pais y tiempo. |
| **DXCC** | Paises trabajados y confirmados, y progreso de diplomas. |
| **Satelites** | Pasos de satelites sobre tu localizador. |
| **Contest** | Concursos: actividad y puntuacion. |
| **Activaciones** | Activaciones (parques, cumbres y similares) con sus contactos. |
| **Roster** | Estaciones activas y companeros de red. |
| **Estacion compartida** | Prestar tu radio a otros con roles, cuotas y turnos, o unirte a la de otro (seccion 5). |
| **Dispositivos moviles** | Telefonos autorizados en tu cuenta; permite revocarlos (seccion 6). |
| **Claves de API** | Claves para programas propios (seccion 7). |
| **Operadores y Foro** | Directorio de operadores y foro. El directorio no publica tu log real. |

Cada pantalla trae ayuda y estados claros de **vacio, carga y error**.

## 5. Estacion compartida

- Como **propietario**: activas el uso compartido en la app de casa (la primera vez hay que aceptar un aviso legal), creas **invitaciones** con rol, bandas, potencia y caducidad, y apruebas a quien vaya a transmitir. Puedes revocar una invitacion o expulsar a alguien y deja de funcionar al instante.
- Como **invitado**: abre el enlace de invitacion con tu sesion iniciada. Segun tu rol puedes solo escuchar o pedir **turno** para transmitir, dentro de los limites de tu licencia y de la invitacion. Solo transmite una persona a la vez; el resto espera en cola con su posicion.
- El propietario siempre tiene prioridad sobre la radio.

## 6. Dispositivos moviles

En **Dispositivos moviles** ves cada telefono con su nombre, sistema, fecha de alta y ultimo uso. **Revoca** cualquiera que ya no uses o hayas perdido. Detalles de la app en `guia-app-movil.md`.

## 7. Claves de API

1. Abre **Claves de API** y crea una con un nombre descriptivo.
2. **Copiala en ese momento**: solo se muestra una vez; despues solo se ve su prefijo.
3. Enviala en tus peticiones segun la documentacion de la API (`docs/api/`).
4. Si se filtra, **revocala** y crea otra. Si bloquean tu cuenta, tus claves se rechazan hasta que te desbloqueen.

## 8. Temas e idiomas

- **Temas** (cambio en caliente, se recuerda por usuario): azul claro (por defecto), oscuro, suaves para los ojos, alto contraste (claro y oscuro) y una variante para daltonismo. La web respeta tambien las preferencias del navegador (modo oscuro, mas contraste, menos movimiento).
- **Idioma**: espanol por defecto e ingles; el selector esta en la cabecera.

## 9. Si algo falla

| Sintoma | Que hacer |
|---|---|
| No llega el correo de verificacion o de recuperacion | Revisa spam; pide otro; contacta con el administrador. |
| La cuenta esta bloqueada | Espera o contacta con el administrador. |
| La pagina de administracion "no existe" (404) | Es lo normal si no eres propietario del sitio. |
| La radio aparece "no disponible" | La estacion de casa esta apagada, sin compartir o en modo demo. |
