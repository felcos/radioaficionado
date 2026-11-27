'use strict';

/**
 * operacionDemo.js
 * Vista de operacion de solo lectura de la Web con una estacion de DEMOSTRACION simulada.
 * No controla ninguna radio ni transmite: solo lee /Operacion/DatosDemo (datos deterministas del motor de escenarios del modo demo),
 * pinta el waterfall con la rampa del tema activo (RaTemas.rampaWaterfall) y rellena decodificaciones y DX Cluster.
 */
const OperacionDemo = (function () {
    const SEGUNDOS_PERIODO = 15;
    const SEGUNDOS_TRANSMISION = 12.6;
    const ANCHO_AUDIO_HZ = 3000;
    const PERIODOS_INICIALES = 12;
    const MAX_FILAS_DECODIFICACION = 120;

    const raiz = document.getElementById('opd-raiz');
    if (!raiz) {
        return {};
    }

    const urlDatos = raiz.dataset.urlDatos;
    const lienzo = document.getElementById('opd-waterfall');
    const contexto = lienzo.getContext('2d');
    const ancho = lienzo.width;
    const alto = lienzo.height;
    const selectorEscenario = document.getElementById('opd-escenario');
    const botonPausa = document.getElementById('opd-pausa');
    const botonReintentar = document.getElementById('opd-reintentar');
    const elementoEstado = document.getElementById('opd-estado');
    const textos = JSON.parse(document.getElementById('opd-textos').textContent);

    const periodos = new Map();
    let rampa = null;
    let escenario = raiz.dataset.escenario;
    let desfaseServidorMs = 0;
    let pausado = false;
    let cargando = false;
    let ultimoIndiceVisto = -1;
    let temporizador = null;

    /** Construye (o reconstruye al cambiar de tema) la rampa de colores del waterfall. */
    function prepararRampa() {
        rampa = RaTemas.rampaWaterfall(256);
    }

    /** Pone un texto en un elemento por su id. */
    function poner(id, valor) {
        const elemento = document.getElementById(id);
        if (elemento) {
            elemento.textContent = valor;
        }
    }

    /** Muestra un estado (cargando, error o vacio); con error ofrece reintentar. */
    function mostrarEstado(texto, error) {
        elementoEstado.textContent = texto;
        elementoEstado.classList.toggle('opd-estado--error', error === true);
        botonReintentar.hidden = error !== true;
    }

    /** Pide los datos simulados al servidor. */
    async function cargar(cantidad) {
        const parametros = new URLSearchParams({ escenario: escenario, periodos: String(cantidad) });
        const respuesta = await fetch(urlDatos + '?' + parametros.toString(), { headers: { accept: 'application/json' } });
        if (!respuesta.ok) {
            throw new Error(String(respuesta.status));
        }
        return respuesta.json();
    }

    /** Pinta el estado de la radio simulada en la barra superior. */
    function pintarRig(datos) {
        poner('opd-frecuencia', (datos.frecuenciaHz / 1000000).toFixed(3) + ' MHz');
        poner('opd-modo', datos.modo);
        poner('opd-banda', datos.banda);
        poner('opd-potencia', datos.potenciaVatios + ' W');
        poner('opd-roe', datos.roe.toFixed(1));
        poner('opd-smeter-texto', datos.textoSMeter);
        const porcentaje = Math.round(datos.nivelSMeter * 100);
        document.getElementById('opd-smeter-nivel').style.width = porcentaje + '%';
        document.getElementById('opd-smeter').setAttribute('aria-valuenow', String(porcentaje));
    }

    /** Hora UTC de un instante ISO como HH:mm:ss. */
    function horaUtc(iso) {
        return new Date(iso).toISOString().substring(11, 19);
    }

    /** Anade una celda de texto a una fila (textContent: nunca HTML). */
    function celda(fila, valor) {
        const td = document.createElement('td');
        td.textContent = valor;
        fila.appendChild(td);
    }

    /** Anade las decodificaciones de un periodo al principio de la tabla. */
    function pintarDecodificaciones(periodo) {
        const cuerpo = document.getElementById('opd-decodificaciones');
        const senales = periodo.senales.slice().sort(function (a, b) { return a.snrDb - b.snrDb; });
        if (senales.length === 0) {
            return;
        }
        const hora = horaUtc(periodo.inicioUtc);
        senales.forEach(function (senal) {
            const fila = document.createElement('tr');
            celda(fila, hora);
            celda(fila, (senal.snrDb > 0 ? '+' : '') + senal.snrDb);
            celda(fila, senal.deltaTiempo.toFixed(1));
            celda(fila, String(senal.frecuenciaAudioHz));
            celda(fila, senal.texto);
            cuerpo.insertBefore(fila, cuerpo.firstChild);
        });
        while (cuerpo.rows.length > MAX_FILAS_DECODIFICACION) {
            cuerpo.deleteRow(cuerpo.rows.length - 1);
        }
    }

    /** Sustituye la tabla del DX Cluster simulado. */
    function pintarSpots(spots) {
        const cuerpo = document.getElementById('opd-spots');
        cuerpo.replaceChildren();
        spots.forEach(function (spot) {
            const fila = document.createElement('tr');
            celda(fila, horaUtc(spot.utc).substring(0, 5));
            celda(fila, spot.dx);
            celda(fila, spot.frecuenciaKhz.toFixed(1));
            celda(fila, spot.modo);
            celda(fila, (spot.snr > 0 ? '+' : '') + spot.snr);
            celda(fila, spot.spotter);
            cuerpo.appendChild(fila);
        });
    }

    /** Calcula el nivel (0 a 1) de cada columna del waterfall para un segundo dentro de un periodo. */
    function calcularFila(periodo, segundo) {
        const fila = new Float32Array(ancho);
        for (let x = 0; x < ancho; x += 1) {
            fila[x] = 0.06 + (Math.random() * 0.08);
        }
        if (periodo && segundo < SEGUNDOS_TRANSMISION) {
            periodo.senales.forEach(function (senal) {
                const centro = (senal.frecuenciaAudioHz / ANCHO_AUDIO_HZ) * ancho;
                const nivel = 0.3 + (0.7 * Math.max(0, Math.min(1, (senal.snrDb + 30) / 60)));
                for (let dx = -7; dx <= 7; dx += 1) {
                    const x = Math.round(centro) + dx;
                    if (x >= 0 && x < ancho) {
                        const caida = 1 - (Math.abs(dx) / 8);
                        fila[x] = Math.max(fila[x], nivel * caida * (0.85 + (Math.random() * 0.15)));
                    }
                }
            });
        }
        if (periodo && periodo.interferencia) {
            const x = Math.abs((periodo.indice * 2654435761) % ancho);
            fila[x] = 1;
            if (x + 1 < ancho) {
                fila[x + 1] = 0.7;
            }
        }
        return fila;
    }

    /** Desplaza el waterfall una fila hacia abajo y pinta la nueva arriba. */
    function empujarFila(fila) {
        contexto.drawImage(lienzo, 0, 1);
        const imagen = contexto.createImageData(ancho, 1);
        for (let x = 0; x < ancho; x += 1) {
            const color = rampa[Math.max(0, Math.min(255, Math.round(fila[x] * 255)))];
            const i = x * 4;
            imagen.data[i] = color[0];
            imagen.data[i + 1] = color[1];
            imagen.data[i + 2] = color[2];
            imagen.data[i + 3] = 255;
        }
        contexto.putImageData(imagen, 0, 0);
    }

    /** Instante actual alineado con el reloj del servidor. */
    function ahoraMs() {
        return Date.now() + desfaseServidorMs;
    }

    /** Actualiza el resumen accesible y el aviso de interferencia con el ultimo periodo. */
    function actualizarResumen(periodo) {
        const cantidad = periodo ? periodo.senales.length : 0;
        poner('opd-waterfall-resumen', textos.Demo_Op_WaterfallResumen.replace('{0}', String(cantidad)));
        document.getElementById('opd-interferencia').hidden = !(periodo && periodo.interferencia);
    }

    /** Guarda los periodos recibidos y devuelve los nuevos. */
    function registrar(datos) {
        const nuevos = [];
        datos.periodos.forEach(function (periodo) {
            if (!periodos.has(periodo.indice)) {
                periodos.set(periodo.indice, periodo);
                nuevos.push(periodo);
            }
        });
        return nuevos;
    }

    /** Un tic por segundo: pinta una fila y pide el periodo nuevo cuando cambia. */
    async function paso() {
        if (pausado) {
            return;
        }
        const ahora = ahoraMs() / 1000;
        const indice = Math.floor(ahora / SEGUNDOS_PERIODO);
        const segundo = ahora - (indice * SEGUNDOS_PERIODO);
        const periodo = periodos.get(indice);
        empujarFila(calcularFila(periodo, segundo));
        poner('opd-utc', new Date(ahora * 1000).toISOString().substring(11, 19));
        if (periodo && indice !== ultimoIndiceVisto) {
            ultimoIndiceVisto = indice;
            actualizarResumen(periodo);
            pintarDecodificaciones(periodo);
        }
        if (!periodo && !cargando) {
            await refrescar();
        }
    }

    /** Pide el periodo en curso (y los spots) sin vaciar lo que ya hay. */
    async function refrescar() {
        cargando = true;
        try {
            const datos = await cargar(1);
            registrar(datos);
            pintarRig(datos);
            pintarSpots(datos.spots);
            mostrarEstado(textos.Demo_Op_Recepcion, false);
        } catch (error) {
            mostrarEstado(textos.Demo_Op_ErrorCarga, true);
        } finally {
            cargando = false;
        }
    }

    /** Carga inicial: historial de periodos para rellenar el waterfall y las tablas. */
    async function iniciar() {
        cargando = true;
        mostrarEstado(textos.Demo_Op_Cargando, false);
        periodos.clear();
        ultimoIndiceVisto = -1;
        document.getElementById('opd-decodificaciones').replaceChildren();
        contexto.clearRect(0, 0, ancho, alto);
        try {
            const datos = await cargar(PERIODOS_INICIALES);
            desfaseServidorMs = new Date(datos.utc).getTime() - Date.now();
            registrar(datos);
            pintarRig(datos);
            pintarSpots(datos.spots);
            // Relleno del historial: un segundo por fila, del mas antiguo al mas reciente.
            const ahora = ahoraMs() / 1000;
            for (let atras = alto - 1; atras >= 0; atras -= 1) {
                const instante = ahora - atras;
                const indice = Math.floor(instante / SEGUNDOS_PERIODO);
                empujarFila(calcularFila(periodos.get(indice), instante - (indice * SEGUNDOS_PERIODO)));
            }
            datos.periodos.forEach(pintarDecodificaciones);
            const ultimo = datos.periodos[datos.periodos.length - 1];
            ultimoIndiceVisto = ultimo.indice;
            actualizarResumen(ultimo);
            mostrarEstado(textos.Demo_Op_Recepcion, false);
        } catch (error) {
            mostrarEstado(textos.Demo_Op_ErrorCarga, true);
        } finally {
            cargando = false;
        }
        if (temporizador === null) {
            temporizador = window.setInterval(paso, 1000);
        }
    }

    selectorEscenario.addEventListener('change', function () {
        escenario = selectorEscenario.value;
        iniciar();
    });

    botonPausa.addEventListener('click', function () {
        pausado = !pausado;
        botonPausa.setAttribute('aria-pressed', String(pausado));
        botonPausa.textContent = pausado ? textos.Demo_Op_Reanudar : textos.Demo_Op_Pausar;
        mostrarEstado(pausado ? textos.Demo_Op_EnPausa : textos.Demo_Op_Recepcion, false);
    });

    botonReintentar.addEventListener('click', iniciar);

    prepararRampa();
    RaTemas.alCambiar(prepararRampa);
    iniciar();

    return { reiniciar: iniciar };
})();
