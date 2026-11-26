'use strict';

/**
 * Modulo de Control Remoto del Rig.
 * Gestiona la conexion SignalR y la interfaz de control del rig via web.
 */
const ControlRemoto = (function () {
    const MAX_LOG_ENTRADAS = 20;
    const PTT_TIMEOUT_SEGUNDOS = 180;

    let conexion = null;
    let pttActivo = false;
    let pttIntervalId = null;
    let pttLatidoId = null;
    let pttInicioMs = 0;
    let ultimoComandoPtt = null;
    let pttSegundosRestantes = 0;

    // El servicio de casa suelta el PTT si deja de recibir latidos durante 2 s (conexion perdida): se envia uno cada 500 ms.
    const PTT_LATIDO_MS = 500;
    // Margen tras pulsar PTT durante el cual un estado antiguo (sin transmitir) no apaga el boton.
    const PTT_MARGEN_ESTADO_MS = 2000;

    // --- Elementos del DOM ---
    function el(id) {
        return document.getElementById(id);
    }

    // --- Formateo ---
    function formatearFrecuencia(hz) {
        if (!hz || hz <= 0) return '---.---.--- Hz';
        const texto = hz.toString();
        const partes = [];
        let i = texto.length;
        while (i > 0) {
            const inicio = Math.max(0, i - 3);
            partes.unshift(texto.substring(inicio, i));
            i = inicio;
        }
        return partes.join('.') + ' Hz';
    }

    function horaActual() {
        const ahora = new Date();
        const hh = String(ahora.getHours()).padStart(2, '0');
        const mm = String(ahora.getMinutes()).padStart(2, '0');
        const ss = String(ahora.getSeconds()).padStart(2, '0');
        return hh + ':' + mm + ':' + ss;
    }

    // --- Log de comandos ---
    function agregarLog(mensaje, clase) {
        const logDiv = el('logComandos');
        if (!logDiv) return;

        const entrada = document.createElement('div');
        entrada.className = 'log-entrada ' + (clase || 'log-info');
        // Seguridad: el mensaje puede incluir texto del equipo de casa o del propio usuario (errores, nombres): NUNCA se inserta como HTML.
        const marcaHora = document.createElement('span');
        marcaHora.className = 'log-timestamp';
        marcaHora.textContent = '[' + horaActual() + ']';
        entrada.appendChild(marcaHora);
        entrada.appendChild(document.createTextNode(' ' + String(mensaje)));

        logDiv.appendChild(entrada);

        // Mantener maximo de entradas
        const entradas = logDiv.querySelectorAll('.log-entrada');
        while (entradas.length > MAX_LOG_ENTRADAS) {
            logDiv.removeChild(entradas[0]);
            break;
        }

        logDiv.scrollTop = logDiv.scrollHeight;
    }

    function limpiarLog() {
        const logDiv = el('logComandos');
        if (logDiv) {
            logDiv.textContent = '';
            agregarLog(RA.i18n.t('js.remoto.logLimpiado'), 'log-info');
        }
    }

    // --- Actualizacion de UI ---
    function actualizarIndicadorConexion(conectado) {
        const indicador = el('indicadorConexion');
        const texto = el('textoConexion');
        if (!indicador || !texto) return;

        if (conectado) {
            indicador.className = 'indicador-conexion indicador-conectado';
            texto.textContent = RA.i18n.t('js.remoto.servicioConectado');
        } else {
            indicador.className = 'indicador-conexion indicador-desconectado';
            texto.textContent = RA.i18n.t('js.remoto.servicioDesconectado');
        }
    }

    function actualizarEstadoSeguimiento(estado) {
        const caja = el('estadoSeguimiento');
        const boton = el('btnPararSeguimiento');
        if (!caja || !estado) { return; }
        const nombre = String(estado.estado || 'inactivo').toLowerCase();
        const activo = nombre === 'preparando' || nombre === 'siguiendo' || nombre === 'pausado';
        if (boton) { boton.disabled = !activo; }
        const clavesEstado = {
            inactivo: 'js.remoto.seguimiento.estado.inactivo',
            preparando: 'js.remoto.seguimiento.estado.preparando',
            siguiendo: 'js.remoto.seguimiento.estado.siguiendo',
            pausado: 'js.remoto.seguimiento.estado.pausado',
            emergencia: 'js.remoto.seguimiento.estado.emergencia',
            finalizado: 'js.remoto.seguimiento.estado.finalizado'
        };
        let texto = RA.i18n.t(clavesEstado[nombre] || clavesEstado.inactivo);
        if (nombre === 'siguiendo' || nombre === 'preparando') {
            texto += ' - ' + RA.i18n.t('js.remoto.seguimiento.linea', {
                satelite: estado.satelite,
                azimut: Math.round(estado.azimut),
                elevacion: Math.round(estado.elevacion),
                restante: Math.round(nombre === 'preparando' ? estado.segundosParaInicio : estado.segundosRestantes)
            });
        }
        caja.textContent = texto;
    }

    function pararSeguimiento() {
        enviarComando('DetenerSeguimiento', null, true);
        agregarLog(RA.i18n.t('js.remoto.seguimiento.paradaEnviada'), 'log-info');
    }

    function actualizarEstadoRig(estado) {
        if (!estado) return;

        // Frecuencia
        const displayFreq = el('displayFrecuencia');
        if (displayFreq) {
            displayFreq.textContent = formatearFrecuencia(estado.frecuenciaHz);
        }

        // Modo
        const badgeModo = el('badgeModo');
        if (badgeModo) {
            badgeModo.textContent = estado.modo || '---';
        }

        // Banda
        const badgeBanda = el('badgeBanda');
        if (badgeBanda) {
            badgeBanda.textContent = estado.banda || '---';
        }

        // VFO
        const badgeVfo = el('badgeVfo');
        if (badgeVfo) {
            badgeVfo.textContent = 'VFO ' + (estado.vfoActivo || 'A');
        }

        // Split
        const badgeSplit = el('badgeSplit');
        if (badgeSplit) {
            badgeSplit.textContent = 'Split ' + (estado.splitActivo ? 'ON' : 'OFF');
            badgeSplit.className = 'badge badge-modo ' + (estado.splitActivo ? 'bg-warning' : 'bg-secondary');
        }

        // Si el servicio de casa solto el PTT (limite de 180 s, otro cliente, conexion perdida), el boton lo refleja.
        if (pttActivo && estado.transmitiendo === false && Date.now() - pttInicioMs > PTT_MARGEN_ESTADO_MS) {
            restablecerPttEnPantalla();
            agregarLog(RA.i18n.t('js.remoto.pttLiberado'), 'log-info');
        }

        // TX/RX
        const indicadorTxRx = el('indicadorTxRx');
        if (indicadorTxRx) {
            if (estado.transmitiendo) {
                indicadorTxRx.className = 'indicador-txrx indicador-tx';
                indicadorTxRx.textContent = 'TX';
            } else {
                indicadorTxRx.className = 'indicador-txrx indicador-rx';
                indicadorTxRx.textContent = 'RX';
            }
        }

        // S-Meter
        const smeterBarra = el('smeterBarra');
        const smeterEtiqueta = el('smeterEtiqueta');
        if (smeterBarra && smeterEtiqueta) {
            const porcentaje = Math.min(100, Math.max(0, estado.nivelSenal));
            smeterBarra.style.width = porcentaje + '%';
            smeterEtiqueta.textContent = obtenerEtiquetaSmeter(porcentaje);
        }

        // Potencia display
        const valorPotDisplay = el('valorPotenciaDisplay');
        const barraPot = el('barraPotencia');
        if (valorPotDisplay) {
            valorPotDisplay.textContent = estado.potenciaVatios || 0;
        }
        if (barraPot) {
            const porcPot = Math.min(100, Math.max(0, estado.potenciaVatios));
            barraPot.style.width = porcPot + '%';
        }

        // Input frecuencia
        const inputFreq = el('inputFrecuencia');
        if (inputFreq && !inputFreq.matches(':focus')) {
            inputFreq.value = estado.frecuenciaHz || '';
        }

        // Select modo
        const selectModo = el('selectModo');
        if (selectModo && !selectModo.matches(':focus') && estado.modo) {
            selectModo.value = estado.modo;
        }

        // Slider potencia
        const sliderPot = el('sliderPotencia');
        if (sliderPot && !sliderPot.matches(':active')) {
            sliderPot.value = estado.potenciaVatios || 0;
            const valorSlider = el('valorSliderPotencia');
            if (valorSlider) {
                valorSlider.textContent = estado.potenciaVatios || 0;
            }
        }

        // Conectado
        actualizarBotonesConexion(estado.conectado);
    }

    function obtenerEtiquetaSmeter(porcentaje) {
        if (porcentaje <= 0) return 'S0';
        if (porcentaje <= 6) return 'S1';
        if (porcentaje <= 12) return 'S2';
        if (porcentaje <= 18) return 'S3';
        if (porcentaje <= 25) return 'S4';
        if (porcentaje <= 33) return 'S5';
        if (porcentaje <= 42) return 'S6';
        if (porcentaje <= 50) return 'S7';
        if (porcentaje <= 58) return 'S8';
        if (porcentaje <= 67) return 'S9';
        if (porcentaje <= 78) return 'S9+10';
        if (porcentaje <= 89) return 'S9+20';
        return 'S9+30';
    }

    function actualizarBotonesConexion(conectado) {
        const btnConectar = el('btnConectar');
        const btnDesconectar = el('btnDesconectar');
        if (btnConectar) {
            btnConectar.disabled = conectado;
        }
        if (btnDesconectar) {
            btnDesconectar.disabled = !conectado;
        }
    }

    // --- PTT ---
    function activarPtt() {
        if (pttActivo) {
            desactivarPtt();
            return;
        }

        pttActivo = true;
        pttSegundosRestantes = PTT_TIMEOUT_SEGUNDOS;

        const btnPtt = el('btnPtt');
        if (btnPtt) {
            btnPtt.className = 'btn btn-ptt btn-ptt-activo';
            btnPtt.textContent = 'PTT - TRANSMITIENDO';
        }

        const countdown = el('pttCountdown');
        const timer = el('pttTimer');
        if (countdown) countdown.style.display = 'block';
        if (timer) timer.textContent = pttSegundosRestantes;

        pttInicioMs = Date.now();
        enviarComando('CambiarPtt', 'true');
        agregarLog(RA.i18n.t('js.remoto.pttActivado', { segundos: PTT_TIMEOUT_SEGUNDOS }), 'log-info');

        pttLatidoId = setInterval(function () {
            enviarComando('LatidoPtt', null, true);
        }, PTT_LATIDO_MS);

        pttIntervalId = setInterval(function () {
            pttSegundosRestantes--;
            if (timer) timer.textContent = pttSegundosRestantes;

            if (pttSegundosRestantes <= 0) {
                desactivarPtt();
                agregarLog(RA.i18n.t('js.remoto.pttTimeout'), 'log-error');
            }
        }, 1000);
    }

    /** Deja el boton de PTT como "no transmitiendo" SIN enviar ninguna orden (el servicio ya lo solto o lo rechazo). */
    function restablecerPttEnPantalla() {
        pttActivo = false;

        if (pttIntervalId) {
            clearInterval(pttIntervalId);
            pttIntervalId = null;
        }

        if (pttLatidoId) {
            clearInterval(pttLatidoId);
            pttLatidoId = null;
        }

        const btnPtt = el('btnPtt');
        if (btnPtt) {
            btnPtt.className = 'btn btn-ptt btn-ptt-inactivo';
            btnPtt.textContent = 'PTT - TRANSMITIR';
        }

        const countdown = el('pttCountdown');
        if (countdown) countdown.style.display = 'none';
    }

    function desactivarPtt() {
        restablecerPttEnPantalla();
        enviarComando('CambiarPtt', 'false');
        agregarLog(RA.i18n.t('js.remoto.pttDesactivado'), 'log-info');
    }

    // --- Comandos ---
    function enviarComando(tipoTexto, payload, silencioso) {
        if (!conexion || conexion.state !== signalR.HubConnectionState.Connected) {
            if (!silencioso) { agregarLog(RA.i18n.t('js.remoto.noConectado'), 'log-error'); }
            return;
        }

        const usuarioId = el('usuarioId')?.value || '';
        // Valores numericos de TipoComandoRig (un test los fija: no se renumera nada, solo se anade al final).
        const tipoMap = {
            'CambiarFrecuencia': 0,
            'CambiarModo': 1,
            'CambiarBanda': 2,
            'CambiarPtt': 3,
            'CambiarVfo': 4,
            'Conectar': 5,
            'Desconectar': 6,
            'ObtenerEstado': 7,
            'CambiarPotencia': 8,
            'CambiarSplit': 9,
            'LatidoPtt': 18,
            'DetenerSeguimiento': 22
        };

        // Forma real de ComandoRemotoRig: id, tipo, usuarioId, payload (diccionario clave-valor con "valor") y fechaCreacion.
        // El servidor web pone la identidad del cliente (clienteId) y descarta lo que el navegador intente poner.
        const comando = {
            id: crypto.randomUUID(),
            tipo: tipoMap[tipoTexto] !== undefined ? tipoMap[tipoTexto] : 7,
            usuarioId: usuarioId,
            payload: (payload === null || payload === undefined) ? {} : { valor: String(payload) },
            fechaCreacion: new Date().toISOString()
        };
        if (tipoTexto === 'CambiarPtt') { ultimoComandoPtt = comando.id; }

        conexion.invoke('EnviarComando', comando)
            .then(function () {
                if (!silencioso) {
                    agregarLog(RA.i18n.t('js.remoto.comandoEnviado', { comando: tipoTexto }) + (payload ? ' [' + payload + ']' : ''), 'log-info');
                }
            })
            .catch(function (err) {
                agregarLog(RA.i18n.t('js.remoto.errorEnviando', { error: err.toString() }), 'log-error');
                if (tipoTexto === 'CambiarPtt' && payload === 'true') { restablecerPttEnPantalla(); }
            });
    }

    // --- SignalR ---
    function iniciarConexion() {
        conexion = new signalR.HubConnectionBuilder()
            .withUrl('/hubs/relay-rig')
            .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
            .configureLogging(signalR.LogLevel.Warning)
            .build();

        // Handlers
        conexion.on('RecibirEstadoRig', function (estado) {
            actualizarEstadoRig(estado);
        });

        // Seguimiento de satelites (solo lectura): estado, azimut y elevacion; la unica orden es la parada de emergencia del propietario.
        conexion.on('RecibirEstadoSeguimiento', function (estado) {
            actualizarEstadoSeguimiento(estado);
        });

        conexion.on('RecibirRespuestaComando', function (respuesta) {
            if (respuesta.exitoso) {
                if (respuesta.comandoId !== ultimoComandoPtt || !respuesta.datos) {
                    agregarLog(RA.i18n.t('js.remoto.respuestaOk'), 'log-exito');
                }
            } else {
                agregarLog(RA.i18n.t('js.remoto.respuestaError', { codigo: (respuesta.codigoHttp ? ' (' + respuesta.codigoHttp + ')' : ''), mensaje: (respuesta.mensajeError || RA.i18n.t('js.remoto.errorDesconocido')) }), 'log-error');
                // Si el arbitro del servicio rechazo el PTT (otro cliente transmite, radio no disponible...), el boton vuelve a reposo.
                if (respuesta.comandoId === ultimoComandoPtt && pttActivo) {
                    restablecerPttEnPantalla();
                }
            }
        });

        conexion.on('RecibirConexionServicio', function (conectado) {
            actualizarIndicadorConexion(conectado);
            const mensaje = conectado ? RA.i18n.t('js.remoto.escritorioConectado') : RA.i18n.t('js.remoto.escritorioDesconectado');
            agregarLog(mensaje, conectado ? 'log-exito' : 'log-error');
        });

        conexion.onreconnecting(function () {
            agregarLog(RA.i18n.t('js.remoto.reconectando'), 'log-info');
        });

        conexion.onreconnected(function () {
            agregarLog(RA.i18n.t('js.remoto.reconectado'), 'log-exito');
            enviarComando('ObtenerEstado', null);
        });

        conexion.onclose(function () {
            agregarLog(RA.i18n.t('js.remoto.conexionCerrada'), 'log-error');
            setTimeout(function () {
                iniciarConexionHub();
            }, 5000);
        });

        iniciarConexionHub();
    }

    function iniciarConexionHub() {
        conexion.start()
            .then(function () {
                agregarLog(RA.i18n.t('js.remoto.conectadoSignalR'), 'log-exito');
                enviarComando('ObtenerEstado', null);
            })
            .catch(function (err) {
                agregarLog(RA.i18n.t('js.remoto.errorConexion', { error: err.toString() }), 'log-error');
                setTimeout(function () {
                    iniciarConexionHub();
                }, 5000);
            });
    }

    // --- Eventos de UI ---
    function enlazarEventos() {
        // Cambiar frecuencia
        const btnFreq = el('btnCambiarFrecuencia');
        if (btnFreq) {
            btnFreq.addEventListener('click', function () {
                const valor = el('inputFrecuencia')?.value;
                if (valor && parseInt(valor, 10) > 0) {
                    enviarComando('CambiarFrecuencia', valor);
                }
            });
        }

        // Enter en input frecuencia
        const inputFreq = el('inputFrecuencia');
        if (inputFreq) {
            inputFreq.addEventListener('keydown', function (e) {
                if (e.key === 'Enter') {
                    e.preventDefault();
                    btnFreq?.click();
                }
            });
        }

        // Cambiar modo
        const selectModo = el('selectModo');
        if (selectModo) {
            selectModo.addEventListener('change', function () {
                enviarComando('CambiarModo', selectModo.value);
            });
        }

        // Cambiar banda
        const selectBanda = el('selectBanda');
        if (selectBanda) {
            selectBanda.addEventListener('change', function () {
                enviarComando('CambiarBanda', selectBanda.value);
            });
        }

        // Slider potencia
        const sliderPot = el('sliderPotencia');
        if (sliderPot) {
            sliderPot.addEventListener('input', function () {
                const valorLabel = el('valorSliderPotencia');
                if (valorLabel) valorLabel.textContent = sliderPot.value;
            });
            sliderPot.addEventListener('change', function () {
                enviarComando('CambiarPotencia', sliderPot.value);
            });
        }

        // PTT
        const btnPtt = el('btnPtt');
        if (btnPtt) {
            btnPtt.addEventListener('click', function () {
                activarPtt();
            });
        }

        // Conectar
        const btnConectar = el('btnConectar');
        if (btnConectar) {
            btnConectar.addEventListener('click', function () {
                enviarComando('Conectar', null);
            });
        }

        // Desconectar
        const btnDesconectar = el('btnDesconectar');
        if (btnDesconectar) {
            btnDesconectar.addEventListener('click', function () {
                enviarComando('Desconectar', null);
                if (pttActivo) desactivarPtt();
            });
        }

        // Limpiar log
        const btnParar = el('btnPararSeguimiento');
        if (btnParar) {
            btnParar.addEventListener('click', pararSeguimiento);
        }

        const btnLimpiar = el('btnLimpiarLog');
        if (btnLimpiar) {
            btnLimpiar.addEventListener('click', limpiarLog);
        }
    }

    // --- Inicializacion ---
    function inicializar() {
        enlazarEventos();
        iniciarConexion();
    }

    // Iniciar cuando el DOM este listo
    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', inicializar);
    } else {
        inicializar();
    }

    // API publica
    return {
        enviarComando: enviarComando,
        formatearFrecuencia: formatearFrecuencia
    };
})();
