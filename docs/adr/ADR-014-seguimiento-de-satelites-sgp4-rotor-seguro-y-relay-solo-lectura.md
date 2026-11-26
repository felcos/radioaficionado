# ADR-014: Seguimiento de satelites: SGP4 completo, rotor seguro y relay de solo lectura

**Fecha:** 2026-11-25
**Estado:** ACEPTADO
**Relacionado:** ADR-006 (proyectos nativos aislados), ADR-007 (Web publica sin hardware), ADR-009 (Hamlib como motor), ADR-010 (Servicio unico dueno del hardware). PRP `prp-satelites-doppler-rotor`. (El PRP decia "ADR-011 o siguiente libre": el siguiente libre era el 014.)

## Contexto

El proyecto solo predecia pasos con un modelo kepleriano con J2 sin velocidad radial, con Madrid fijo, TLE solo en memoria y un cliente de `rotctld` sin uso. El PRP pide Doppler automatico (error menor de 100 Hz a 435 MHz), apuntado del rotor y garantias de seguridad: un rotor mal gobernado puede danar la antena y una transmision descontrolada interferir.

## Decision

1. **Calculo orbital: SGP4 completo propio** (`PropagadorSgp4`, WGS-72, sin dependencias, Art. 22), validado con los vectores publicos de Vallado y la STR3 (casos 00005 y 88888; 1e-4 km en la epoca). Medida previa (PRP: "medir primero"): el modelo simplificado difiere de SGP4 hasta 149 Hz de Doppler a 435 MHz, 0,5 grados y 19 km en la ISS en el primer dia, asi que no cumple el criterio y se sustituye. Se conserva como `CalcularPosicionSimplificada` (respaldo de espacio profundo y referencia). **SDP4 (periodo de 225 min o mas) no se implementa**: lanza una excepcion de dominio y se usa el modelo antiguo con aviso (DEUDA).
2. **Velocidad radial analitica** (marco TEME, velocidad del observador por rotacion terrestre) en lugar de la derivada numerica del PRP: coincide con ella dentro de 1 Hz y no amplifica errores. La derivada numerica se usa solo como respaldo de espacio profundo y como referencia del test.
3. **El seguimiento vive en el Servicio** (unico dueno del hardware, ADR-010). Escritorio es un cliente HTTP y la Web publica solo recibe estado.
4. **Un solo seguimiento a la vez**, con maquina de estados y un bucle de intervalo fijo en el que cada orden lleva un tiempo maximo y solo importa la ultima posicion ("ultima gana", sin cola). Un vigilante independiente detiene el rotor si el bucle deja de dar latido.
5. **Rotor opcional y siempre con limites confirmados.** `rotctld` como proceso hijo (`GestorProcesoRotctld`, `ArgumentList`, sin shell), escuchando solo en `127.0.0.1` con `-T` fijo que el perfil no puede cambiar (el modelo 0 significa "usar un rotctld externo ya en marcha", tambien solo en loopback). Si falta el ejecutable, degradacion elegante: el Doppler sigue funcionando. El recorrido extendido (azimut hasta 450 y elevacion hasta 180 con flip) se anade como `IControlRotadorExtendido`/`ObjetivoRotor` sin cambiar `PosicionRotador` ni `IControlRotador` (Art. 5).
6. **Parada de emergencia en menos de un segundo**: rotor (parada confirmada leyendo la posicion dos veces) y transmision en paralelo, cada uno con su tiempo maximo; la liberacion pasa por el `ICoordinadorPtt` unico (forzada, con registro) y, si no responde, se desactiva el PTT directamente en el radio.
7. **Seguridad de las ordenes**: toda orden de la API local exige la cabecera `X-Panel-Rig` y origen loopback (mismo filtro que el control de radio); la web publica y el movil no tienen ninguna orden de seguimiento salvo `DetenerSeguimiento` (valor 22 al final de `TipoComandoRig`, sin renumerar), solo del propietario autenticado, porque detener nunca aumenta el riesgo. Mientras el seguimiento controla el radio, `ServicioComandosRemotosRig` rechaza con 409 `seguimiento_activo` las ordenes remotas de frecuencia, banda, modo, VFO y split. El estado que sube a la web (`EstadoSeguimientoRemotoDto`) no lleva la ubicacion de la estacion ni la configuracion del rotor.
8. **Persistencia sin base de datos**: ajustes (`seguimiento-satelites.json`), resumenes (`pasos-seguidos.json`) y copia de TLE (`tle-cache.txt`, con fecha y escritura atomica) en la carpeta de datos del Servicio. `SCHEMA.md` no cambia. Los TLE se validan con su suma de verificacion antes de sustituir la copia; la descarga solo usa la fuente ya usada (CelesTrak, HTTPS, 4 MB y 20 s como maximo) y se puede desactivar.
9. **Comprobador de hora compartido** `IComprobadorRelojSistema` (SNTP sobre UDP, servidor configurable y vacio por defecto, sin datos de la estacion), pensado para que lo reutilicen otros modulos con su propio umbral.
10. **Simulacion** con reloj acelerado sobre un radio y un rotor internos en memoria: no depende del PRP de modo demo y no toca equipos reales.

## Consecuencias

- (+) Doppler dentro de tolerancia demostrado con el modelo real; el rotor nunca sale de los limites (0 incumplimientos medidos en 8 pasos) y el error de apuntado es menor de 3 grados en pasos no cenitales.
- (+) Ninguna orden de movimiento cruza el relay; el unico riesgo remoto (parar) se reduce.
- (-) Sin SDP4 los satelites de espacio profundo (QO-100 geoestacionario) no tienen Doppler fiable.
- (-) La deriva de la bajada entre dos ordenes de 1 s llega a unos 200 Hz en un paso cenital a 437 MHz; con SSB en UHF conviene un intervalo de 0,2 a 0,5 s.
- (-) Los datos del catalogo (frecuencias, anchos de banda, tonos) no estan verificados con AMSAT: se anotan como no verificados.
- (-) Dos radios, receptor SDR como bajada y modo satelite dedicado de radio (`satmode`) quedan para un PRP futuro.

## Alternativas descartadas

- **Derivada numerica de la distancia** (decision original del PRP): menos precisa y mas cara que la analitica.
- **Paquete NuGet de SGP4**: sin dependencias nuevas (Art. 22) y el algoritmo es publico y pequeno.
- **Ordenes del seguimiento por el relay para el operador remoto**: aumentarian el riesgo fisico (rotor y transmision) sin un control humano presente.
- **Base de datos para ajustes y resumenes**: obligaria a una migracion de la configuracion compartida SQLite/Postgres (ADR-008) sin necesidad.
