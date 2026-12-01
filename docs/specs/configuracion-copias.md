# Especificacion: Configuracion de la aplicacion y copias de seguridad

> **Linea base (PRP `saneamiento-tecnico`).** Describe el comportamiento ACTUAL, incluidas sus carencias conocidas, ANTES de cualquier cambio. Se actualiza al archivar el PRP.

**Area:** Configuracion persistente (`configuracion.json`) y copias de seguridad
**Ultima actualizacion:** 2026-11-24 (PRP: saneamiento-tecnico, linea base)

---

## Requisito: Estructura y valores por defecto de la configuracion

El sistema DEBE agrupar la configuracion en `ConfiguracionCompleta` (estacion, rig, rotador, audio, DX Cluster, general, confirmaciones e interoperabilidad), todas con valores por defecto no nulos.

### Escenario: Secciones presentes
- **CUANDO** se crea una configuracion nueva
- **ENTONCES** todas las secciones existen con valores por defecto (por ejemplo rig en localhost:4532 y rotador en localhost:4533)
- **Test:** tests/RadioAficionado.Dominio.Tests/Configuracion/ConfiguracionGeneralCaracterizacionTests.cs (ConfiguracionCompleta_General_NoEsNulaPorDefecto)

### Escenario: Valores por defecto de la seccion general
- **CUANDO** se crea la seccion general
- **ENTONCES** el formato de fecha es dd/MM/yyyy, el backup automatico esta activado, se retienen 10 copias y el tema de partida es azul-claro
- **Test:** tests/RadioAficionado.Dominio.Tests/Configuracion/ConfiguracionGeneralCaracterizacionTests.cs (ConfiguracionGeneral_ValoresPorDefecto_ConservanLosCamposHistoricos)

### Escenario: Apariencia de partida
- **CUANDO** se crea la seccion general
- **ENTONCES** la apariencia por defecto (tema, tamano de texto, densidad y movimiento) existe en el catalogo de temas y el tema no figura como elegido por el usuario
- **Test:** tests/RadioAficionado.Dominio.Tests/Configuracion/ConfiguracionGeneralAparienciaTests.cs (ConfiguracionGeneral_ValoresPorDefecto_AparienciaDePartida)

### Escenario: Notas de estacion
- **CUANDO** se crea la seccion de estacion
- **ENTONCES** las notas de la estacion estan vacias y admiten texto
- **Test:** tests/RadioAficionado.Dominio.Tests/Configuracion/ConfiguracionGeneralTests.cs (ConfiguracionEstacion_ValoresPorDefecto_NotasEstacionVacias)

---

## Requisito: Carga de la configuracion desde configuracion.json

El sistema DEBE cargar la configuracion de `%APPDATA%/RadioAficionado/configuracion.json` (o de la ruta indicada) y DEBE devolver valores por defecto, sin lanzar excepcion, si el archivo falta, esta vacio o es invalido.

### Escenario: Archivo inexistente
- **CUANDO** el archivo no existe
- **ENTONCES** se devuelve una configuracion con valores por defecto
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Configuracion/ServicioConfiguracionJsonTests.cs (CargarAsync_ArchivoNoExiste_DevuelveValoresPorDefecto)

### Escenario: Archivo vacio
- **CUANDO** el archivo existe pero esta vacio
- **ENTONCES** se devuelven valores por defecto
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Configuracion/ServicioConfiguracionJsonTests.cs (CargarAsync_ArchivoVacio_DevuelveValoresPorDefecto)

### Escenario: JSON invalido
- **CUANDO** el contenido no es JSON valido
- **ENTONCES** se registra el error y se devuelven valores por defecto; el archivo danado no se repara ni se mueve (carencia conocida)
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Configuracion/ServicioConfiguracionJsonTests.cs (CargarAsync_JsonInvalido_DevuelveValoresPorDefecto)

### Escenario: JSON parcial o antiguo
- **CUANDO** al JSON le faltan campos (por ejemplo un archivo anterior a los campos de apariencia)
- **ENTONCES** los campos ausentes toman su valor por defecto
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Configuracion/ServicioConfiguracionJsonTests.cs (CargarAsync_JsonParcial_RellenaCamposFaltantesConDefecto)

### Escenario: Enumeraciones como texto
- **CUANDO** el JSON contiene enumeraciones escritas como texto en camelCase
- **ENTONCES** se deserializan correctamente
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Configuracion/ServicioConfiguracionJsonTests.cs (CargarAsync_EnumsSerializadosComoTexto_SeDeserializanCorrectamente)

### Escenario: Constructor con argumentos invalidos
- **CUANDO** se construye con ruta vacia o logger nulo
- **ENTONCES** se lanza excepcion
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Configuracion/ServicioConfiguracionJsonTests.cs (Constructor_RutaVacia_LanzaExcepcion)

---

## Requisito: Guardado de la configuracion

El sistema DEBE guardar la configuracion completa como JSON con sangrado, nombres en camelCase, enumeraciones como texto y sin valores nulos, creando el directorio si no existe.

### Escenario: Ida y vuelta
- **CUANDO** se guarda y se vuelve a cargar una configuracion completa
- **ENTONCES** todos los valores se conservan
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Configuracion/ServicioConfiguracionJsonTests.cs (GuardarAsync_YCargarAsync_PersistenConfiguracionCompleta)

### Escenario: Directorio inexistente
- **CUANDO** el directorio de destino no existe
- **ENTONCES** se crea antes de escribir
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Configuracion/ServicioConfiguracionJsonTests.cs (GuardarAsync_CreaDirectorioSiNoExiste)

### Escenario: Sobrescritura
- **CUANDO** el archivo ya existe
- **ENTONCES** se sobrescribe por completo con la nueva configuracion; la escritura no es atomica (se escribe directamente sobre el archivo, carencia conocida)
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Configuracion/ServicioConfiguracionJsonTests.cs (GuardarAsync_SobreescribeArchivoExistente)

### Escenario: Configuracion nula
- **CUANDO** se guarda una configuracion nula
- **ENTONCES** se lanza `ArgumentNullException`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Configuracion/ServicioConfiguracionJsonTests.cs (GuardarAsync_ConfiguracionNula_LanzaExcepcion)

### Escenario: JSON legible
- **CUANDO** se guarda la configuracion
- **ENTONCES** el archivo resultante tiene indentacion
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Configuracion/ServicioConfiguracionJsonTests.cs (GuardarAsync_GeneraJsonLegibleConIndentacion)

---

## Requisito: Preferencias de usuario del servicio local

El sistema DEBE exponer en el servicio local un endpoint de preferencias que lee y guarda formato de fecha, notas de estacion, backup automatico y apariencia, validando todo antes de guardar y cambiando solo los campos presentes.

### Escenario: Lectura por defecto
- **CUANDO** se consultan las preferencias con la configuracion por defecto
- **ENTONCES** se devuelven los campos historicos (formato de fecha, notas, backup automatico y maximo de copias) y la apariencia de partida sin tema elegido
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/ConfiguracionApiControllerCaracterizacionTests.cs (ObtenerPreferencias_ConfiguracionPorDefecto_DevuelveLosCuatroCamposActuales)

### Escenario: Cuerpo nulo
- **CUANDO** se guardan preferencias con cuerpo nulo
- **ENTONCES** se devuelve 400
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/ConfiguracionApiControllerCaracterizacionTests.cs (GuardarPreferencias_CuerpoNulo_DevuelveBadRequest)

### Escenario: Formato de fecha
- **CUANDO** se guarda un formato de fecha
- **ENTONCES** solo se aceptan dd/MM/yyyy, MM/dd/yyyy y yyyy-MM-dd; otro valor devuelve 400 sin guardar
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/ConfiguracionApiControllerCaracterizacionTests.cs (GuardarPreferencias_FormatoFechaInvalido_DevuelveBadRequestYNoGuarda)

### Escenario: Notas y backup automatico
- **CUANDO** se guardan notas de estacion y el indicador de backup automatico
- **ENTONCES** las notas se guardan recortadas y el indicador se actualiza
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/ConfiguracionApiControllerCaracterizacionTests.cs (GuardarPreferencias_NotasYBackup_SeGuardanRecortandoLasNotas)

### Escenario: Sin campos
- **CUANDO** el cuerpo solo contiene campos nulos
- **ENTONCES** no cambia nada
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/ConfiguracionApiControllerCaracterizacionTests.cs (GuardarPreferencias_SoloCamposNulos_NoCambiaNada)

### Escenario: Apariencia invalida
- **CUANDO** un valor de apariencia no es valido
- **ENTONCES** se devuelve 400 con el campo y el motivo y no se guarda nada
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/ConfiguracionApiControllerAparienciaTests.cs (GuardarPreferencias_ValorInvalido_DevuelveBadRequestConCampoYNoGuarda)

---

## Requisito: Creacion de copias de seguridad

El sistema DEBE crear una carpeta `backup_<fecha UTC>` dentro de `%APPDATA%/RadioAficionado/backups` con una copia de `configuracion.json` y de todos los archivos `.db` de la carpeta de datos.

### Escenario: Copia con configuracion y base de datos
- **CUANDO** existen `configuracion.json` y archivos `.db`
- **ENTONCES** se copian a la carpeta de la copia y el resultado es exitoso con su ruta
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Backup/ServicioBackupTests.cs (CrearBackupAsync_ConArchivos_CopiaCorrectamente)

### Escenario: Solo configuracion
- **CUANDO** solo existe `configuracion.json`
- **ENTONCES** se copia solo ese archivo
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Backup/ServicioBackupTests.cs (CrearBackupAsync_SoloConfiguracion_CopiaCorrectamente)

### Escenario: Nada que copiar
- **CUANDO** no hay ningun archivo que respaldar
- **ENTONCES** el resultado es no exitoso con el mensaje "No se encontraron archivos para respaldar." y se elimina la carpeta vacia
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Backup/ServicioBackupTests.cs (CrearBackupAsync_SinArchivos_RetornaFallo)

### Escenario: Constructor con carpetas invalidas
- **CUANDO** se construye con carpeta de datos o de copias nula
- **ENTONCES** se lanza excepcion
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Backup/ServicioBackupTests.cs (Constructor_CarpetaDatosNula_LanzaExcepcion)

### Escenario: Endpoint de copia
- **CUANDO** se invoca `POST backup` en el servicio local y la copia es exitosa
- **ENTONCES** se limpian las copias antiguas segun el maximo configurado y se devuelve el resultado
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/ConfiguracionApiControllerCaracterizacionTests.cs (CrearBackup_Exitoso_LimpiaLasCopiasAntiguasSegunElMaximoConfigurado, CrearBackup_Fallido_NoLimpiaNada)

---

## Requisito: Retencion y listado de copias

El sistema DEBE conservar solo las N copias mas recientes (por nombre de carpeta) y DEBE listar las copias disponibles de la mas reciente a la mas antigua.

### Escenario: Limpieza por antiguedad
- **CUANDO** se limpian las copias con un maximo de N
- **ENTONCES** se eliminan las mas antiguas hasta quedar N y se devuelve el numero eliminado
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Backup/ServicioBackupTests.cs (LimpiarBackupsAntiguosAsync_MantieneSoloNRecientes)

### Escenario: Maximo invalido
- **CUANDO** el maximo a retener es menor que 1
- **ENTONCES** se lanza `ArgumentOutOfRangeException`
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Backup/ServicioBackupTests.cs (LimpiarBackupsAntiguosAsync_MaxRetenerMenorA1_LanzaExcepcion)

### Escenario: Listado sin carpeta
- **CUANDO** la carpeta de copias no existe
- **ENTONCES** se devuelve una lista vacia
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Backup/ServicioBackupTests.cs (ObtenerBackupsDisponibles_SinCarpeta_RetornaVacio)

### Escenario: Listado ordenado
- **CUANDO** hay copias
- **ENTONCES** se devuelven ordenadas de la mas reciente a la mas antigua
- **Test:** tests/RadioAficionado.Infraestructura.Tests/Backup/ServicioBackupTests.cs (ObtenerBackupsDisponibles_ConBackups_RetornaOrdenado)

---

## Requisito: Restauracion y copia automatica (carencia conocida)

El sistema DEBE conservar el indicador `BackupAutomatico` y el maximo de copias en la configuracion, pero hoy NO restaura copias ni programa copias automaticas.

### Escenario: Sin restauracion
- **CUANDO** se busca una operacion para restaurar una copia
- **ENTONCES** no existe en `IServicioBackup` ni en el servicio local (solo crear, limpiar y listar)
- **Test:** tests/RadioAficionado.Servicio.Tests/Controllers/ConfiguracionApiControllerCaracterizacionTests.cs (IServicioBackup_SoloOfreceCrearLimpiarYListar_SinRestaurar)

### Escenario: Indicador sin efecto
- **CUANDO** `BackupAutomatico` esta activado
- **ENTONCES** ningun componente lo lee para lanzar copias periodicas; solo se expone y se guarda, y la copia se hace unicamente al invocar `POST backup`
- **Test:** (sin test)
