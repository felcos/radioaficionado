# Especificacion: Foro de la Web

> **Linea base (PRP `saneamiento-tecnico`).** Describe el comportamiento ACTUAL, incluidas sus carencias conocidas, ANTES de cualquier cambio. Se actualiza al archivar el PRP.

**Area:** Foro de la Web publica (hilos, respuestas, hilos cerrados, paginacion y autor)
**Ultima actualizacion:** 2026-11-24 (PRP: saneamiento-tecnico, linea base)

---

## Requisito: Listado de hilos con paginacion y filtro

El sistema DEBE listar los hilos del foro de forma publica, con 20 hilos por pagina, fijados primero y despues por fecha de ultima respuesta descendente, con filtro opcional por categoria.

### Escenario: Foro sin hilos
- **CUANDO** no hay ningun hilo
- **ENTONCES** se devuelve la vista con una lista vacia
- **Test:** tests/RadioAficionado.Web.Tests/Controllers/ForoControllerTests.cs (Index_SinHilos_RetornaVistaConListaVacia)

### Escenario: Paginacion
- **CUANDO** se pide una pagina concreta, o una pagina menor que 1
- **ENTONCES** se devuelve la pagina pedida con 20 hilos por pagina y las paginas menores que 1 se tratan como la 1
- **Test:** tests/RadioAficionado.Web.Tests/Controllers/ForoControllerTests.cs (Index_ConPaginacion_RetornaVistaConPaginaCorrecta)

### Escenario: Filtro por categoria
- **CUANDO** se indica una categoria
- **ENTONCES** solo se cuentan y listan los hilos de esa categoria
- **Test:** (sin test)

### Escenario: Autor desconocido
- **CUANDO** el autor de un hilo ya no existe
- **ENTONCES** se muestra "Desconocido" como indicativo y nombre
- **Test:** (sin test)

---

## Requisito: Detalle de un hilo con sus respuestas

El sistema DEBE mostrar un hilo con sus respuestas ordenadas por fecha de creacion ascendente, 20 por pagina, e indicar si esta cerrado.

### Escenario: Hilo existente
- **CUANDO** se abre un hilo que existe
- **ENTONCES** se devuelve la vista con titulo, contenido, autor, categoria, estado de cerrado, respuestas de la pagina y total de respuestas
- **Test:** tests/RadioAficionado.Web.Tests/Controllers/ForoControllerTests.cs (Detalle_HiloExiste_RetornaVistaConDetalle)

### Escenario: Hilo inexistente
- **CUANDO** se abre un identificador que no existe
- **ENTONCES** se devuelve 404
- **Test:** tests/RadioAficionado.Web.Tests/Controllers/ForoControllerTests.cs (Detalle_IdInexistente_RetornaNotFound)

---

## Requisito: Creacion de hilos

El sistema DEBE permitir crear hilos solo a usuarios autenticados, con titulo de 5 a 200 caracteres, categoria y contenido obligatorios, registrando como autor al usuario actual.

### Escenario: Formulario de creacion
- **CUANDO** un usuario autenticado abre el formulario
- **ENTONCES** se devuelve la vista con un modelo vacio
- **Test:** tests/RadioAficionado.Web.Tests/Controllers/ForoControllerTests.cs (CrearHilo_Get_RetornaVistaConModeloVacio)

### Escenario: Modelo invalido
- **CUANDO** se envia un hilo con el modelo invalido
- **ENTONCES** se vuelve a mostrar el formulario sin guardar
- **Test:** tests/RadioAficionado.Web.Tests/Controllers/ForoControllerTests.cs (CrearHilo_Post_ModeloInvalido_RetornaVista)

### Escenario: Hilo valido
- **CUANDO** se envia un hilo valido
- **ENTONCES** se guarda con titulo y contenido recortados, autor el usuario actual, sin fijar y sin cerrar, con la fecha de ultima respuesta igual a la de creacion, y se redirige al detalle
- **Test:** tests/RadioAficionado.Web.Tests/Controllers/ForoControllerTests.cs (CrearHilo_Post_ModeloValido_Redirige)

### Escenario: Usuario sin identificador
- **CUANDO** el usuario autenticado no tiene identificador en sus claims
- **ENTONCES** se devuelve Forbid
- **Test:** (sin test)

---

## Requisito: Respuestas e hilos cerrados

El sistema DEBE permitir responder solo a usuarios autenticados y DEBE rechazar las respuestas a hilos cerrados.

### Escenario: Hilo inexistente al responder
- **CUANDO** se responde a un hilo que no existe
- **ENTONCES** se devuelve 404
- **Test:** tests/RadioAficionado.Web.Tests/Controllers/ForoControllerTests.cs (Responder_HiloNoExiste_RetornaNotFound)

### Escenario: Hilo cerrado
- **CUANDO** se responde a un hilo cerrado
- **ENTONCES** no se guarda la respuesta, se muestra "Este hilo está cerrado y no acepta nuevas respuestas." y se redirige al detalle
- **Test:** (sin test)

### Escenario: Respuesta valida
- **CUANDO** se responde a un hilo abierto con un contenido valido
- **ENTONCES** se guarda la respuesta con el contenido recortado, se actualiza la fecha de ultima respuesta del hilo (ambos cambios en una transaccion) y se redirige a la ultima pagina de respuestas
- **Test:** (sin test)

### Escenario: Respuesta vacia
- **CUANDO** el contenido de la respuesta esta vacio
- **ENTONCES** no se guarda y se redirige al detalle del hilo
- **Test:** (sin test)

### Escenario: Cierre y fijado de hilos (carencia conocida)
- **CUANDO** se busca como cerrar, fijar o editar un hilo, o editar o borrar una respuesta
- **ENTONCES** no existe ninguna accion para ello: los campos de cerrado y fijado solo se leen y la fecha de edicion de la respuesta solo se muestra
- **Test:** (sin test)
