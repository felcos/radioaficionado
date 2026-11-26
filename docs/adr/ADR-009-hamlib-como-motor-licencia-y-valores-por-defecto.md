# ADR-009: Hamlib como motor de control de radio, licencia y regla de valores por defecto

**Fecha:** 2026-11-24
**Estado:** ACEPTADO (decision adoptada por la Regla 1/4 del proyecto; la version definitiva y las huellas quedan por rellenar, ver "Pendiente")
**PRP:** `control-rig-hamlib` (Fases 1, 2, 3 y 8)

## Contexto

El control directo por puerto serie (`ClienteCatSerial`) cubria 41 modelos escritos a mano (Yaesu, Icom CI-V, Kenwood y Elecraft). Faltaban radios muy comunes y cada modelo nuevo exigia programar y publicar una version. La alternativa estandar es [Hamlib](https://github.com/Hamlib/Hamlib), que soporta mas de 300 modelos (304 en 4.6.1) y crece con cada release.

Requisitos que condicionan la decision: cualquier radioaficionado debe poder conectar su radio sin editar archivos ni lanzar herramientas, el Servicio debe arrancar y vigilar el motor por si mismo, el motor no debe quedar expuesto a la red, y hay que cumplir las licencias de Hamlib.

## Decision

1. **Motor: Hamlib, usado a traves de `rigctld` como proceso hijo** del Servicio (`GestorProcesoRigctld`), hablando su protocolo de texto por TCP (`ClienteRigctld`, que ya existia). No se enlaza la biblioteca, no hay wrapper .NET.
2. **Version:** una release 4.6.x estable y oficial. La capturada y validada durante el desarrollo es la 4.6.1 (la que trae WSJT-X): el parser del catalogo, la tabla de equivalencias de los 41 modelos y las pruebas con el motor real se verifican contra ella. La version exacta que se distribuye y las huellas SHA-256 de cada archivo se fijan en `empaquetado/hamlib/hamlib-manifiesto.json` (**por rellenar por una persona**: no se inventan; ver `PENDIENTES.md`).
3. **Procedencia:** solo releases **oficiales** del repositorio de Hamlib. Nunca snapshots ni builds de terceros.
4. **Verificacion en el publish (Art. 22):** la herramienta `RadioAficionado.Herramientas.Hamlib` comprueba version y SHA-256 de cada archivo contra el manifiesto y solo copia al publish lo verificado (la version se pide al ejecutable unicamente cuando su huella ya coincide). Los binarios no se versionan en git.
5. **Plataformas:** Windows, con binarios oficiales empaquetados junto al Servicio (`hamlib\bin`). Linux y macOS: Hamlib no publica binarios oficiales, asi que se detecta el instalado en el sistema (`LocalizadorHamlib`: variable `RADIOAFICIONADO_HAMLIB_DIR`, carpeta `hamlib`, PATH, rutas habituales) y se guia al usuario (`docs/referencia/hamlib-plataformas-y-empaquetado.md`).
6. **Respaldo:** el CAT nativo (41 modelos) se mantiene sin modelos nuevos para cuando el motor no este disponible (circuit breaker de 5 fallos en 60 s, "Modo respaldo" visible).

### Seguridad del motor

- `rigctld` escucha en todas las interfaces por defecto y no autentica (verificado con 4.6.1): el gestor pasa **siempre** `-T 127.0.0.1` y hay una prueba con el motor real que comprueba que no acepta conexiones desde otras direcciones del equipo.
- Los argumentos se pasan con `ProcessStartInfo.ArgumentList` (sin shell); el ejecutable sale de una lista fija, nunca de datos de un cliente; el modelo solo si esta en el catalogo, el puerto solo si esta enumerado (perfiles de fuera) y baudios y demas parametros con lista blanca.
- El hijo muere con el padre (objeto de trabajo de Windows) y un archivo de PID permite limpiar huerfanos al arrancar (solo procesos cuyo nombre empieza por `rigctld`).

### Regla de valores por defecto por modelo

`rigctl -m N -u` da **rangos**, no un valor. Los valores propuestos al elegir un modelo son:

| Parametro | Regla |
|---|---|
| Baudios | el mayor de la lista blanca (`300 ... 230400`) que quede dentro del rango anunciado por el modelo |
| Bits de datos, paridad, bits de parada, control de flujo | los del volcado de capacidades del modelo (ojo: p. ej. FT-891 anuncia 2 bits de parada; el CAT nativo usaba 1) |
| Metodo de PTT | CAT si el modelo lo soporta; si no, RTS |

No se cura a mano un archivo de 300 modelos: solo excepciones documentadas. Los valores no se han probado con radio real (`PENDIENTES.md`).

### Licencia (resumen; texto de los avisos en `NOTICES.md`)

- Biblioteca `libhamlib`: **LGPL-2.1**. Utilidades (`rigctld`, `rigctl`, `rotctld`): **GPL-2.0**.
- Se distribuyen **sin modificar**, ejecutadas como **proceso separado** que se comunica por TCP en loopback: comunicacion entre programas independientes, sin enlazado, de modo que la GPL de las utilidades no se extiende a RadioAficionado.
- Obligaciones que se cumplen: textos de licencia dentro del paquete (`hamlib\licencias`), aviso en `NOTICES.md` y **oferta de codigo fuente** (repositorio oficial en la etiqueta de la version distribuida y oferta escrita de tres anos). Pendiente: contacto de la oferta y revision legal.

## Alternativas descartadas

| Alternativa | Por que no |
|---|---|
| Enlazar `libhamlib` por P/Invoke | Mete la LGPL en el proceso, un fallo nativo tumba el Servicio entero y no hay supervision ni reinicio. El proceso aparte da aislamiento y circuit breaker |
| Seguir ampliando los protocolos CAT propios | No escala: cada modelo es codigo nuevo y una release |
| Exigir que el usuario lance `rigctld` | Es el problema que se quiere resolver (parametros a mano, puertos peleados, sin vigilancia) |
| Usar los binarios de WSJT-X | Version y procedencia no controladas; solo trae `rigctld-wsjtx.exe` (sin `rotctld`) |
| Empaquetar Hamlib en Linux y macOS | No hay binarios oficiales; construirlos nosotros seria una distribucion no oficial |

## Consecuencias

- (+) Catalogo de 300+ modelos que crece al actualizar el motor, sin cambiar el programa.
- (+) El Servicio es dueno del motor: arranque, vigilancia, parada limpia y respaldo.
- (+) Cadena de suministro comprobada en el publish (version y huella por archivo).
- (-) Hay que mantener el manifiesto al subir de version de Hamlib (el parser de `rigctl -l` y la tabla de equivalencias tienen pruebas que fallan si cambia el formato).
- (-) En Linux y macOS la version la decide el usuario (puede ir por detras).
- (-) Tres equivalencias de modelo son aproximadas (FT-1200, FT-3000, FT-5000) y IC-7400 y TH-D75 solo existen en el respaldo (`DEUDA.md`).

## Pendiente (no decidible sin una persona)

- Fijar la version definitiva y rellenar las huellas del manifiesto desde la release oficial.
- Comprobar el contenido real del zip oficial: lista de DLL y si incluye `rotctld.exe` (lo necesita `prp-satelites-doppler-rotor`).
- Contacto de la oferta de codigo fuente y revision legal de `NOTICES.md`.
