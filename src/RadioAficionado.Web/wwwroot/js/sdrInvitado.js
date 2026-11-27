'use strict';

/**
 * Pagina de invitado del SDR compartido. Se une a /hubs/relay-sdr con la invitacion del propietario y SOLO ESCUCHA: no existe ningun
 * comando de transmision en esta pagina y la estacion de casa rechaza todo lo que no sea del receptor virtual del invitado.
 *
 * Seguridad: el token se lee solo de #token= (un ?token= se ignora), se guarda solo en sessionStorage (esta pestana) y se retira de la barra de
 * direcciones; no se escribe en el HTML ni en los registros. Los textos salen del bloque JSON de la pagina (SdrPanadapter.t) y nunca se
 * inserta contenido del servidor como HTML. Audio: G.711 mu-law a 8 kHz por el relay (respaldo); WebRTC/Opus por oyente esta en DEUDA.md.
 */
const SdrInvitado = (function () {
    const MODOS = ['Am', 'FmEstrecha', 'FmAncha', 'Usb', 'Lsb', 'Cw'];
    // El hub admite 20 comandos por segundo; se envia como mucho uno cada 70 ms (unos 14 por segundo) y solo el ultimo valor de cada comando.
    const INTERVALO_COMANDOS_MS = 70;
    // Audio: colchon inicial y tope de latencia acumulada.
    const COLCHON_S = 0.12;
    const LATENCIA_MAXIMA_S = 0.8;

    const t = SdrPanadapter.t;
    const local = { frecuenciaHz: 0, modo: 3, anchoHz: 0, modoElegido: false };
    let raiz = null;
    let conexion = null;
    let panadapter = null;
    let propietario = '';
    let token = '';
    let idSesion = null;
    let unido = false;
    let cerrada = false;
    let primeraLinea = false;
    let colaComandos = new Map();
    let temporizador = null;
    let contexto = null;
    let ganancia = null;
    let silenciado = false;
    let proximoAudio = 0;
    let tablaMulaw = null;
    let codecAvisado = false;

    function el(id) { return document.getElementById(id); }

    // ------------------------------------------------------------------ estado en pantalla

    function estado(clave, tipo) {
        const nodo = el('sdrinv-estado');
        nodo.textContent = t(clave);
        nodo.className = 'ra-estado ra-estado--' + tipo;
    }

    /** Muestra un bloque de estado (vacio, error, caducada, revocada...) con titulo, texto y, si procede, el boton de reintentar. */
    function bloque(prefijo, reintentar) {
        el('sdrinv-bloque-titulo').textContent = t('SdrWeb_' + prefijo + '_Titulo');
        el('sdrinv-bloque-texto').textContent = t('SdrWeb_' + prefijo + '_Texto');
        el('sdrinv-reintentar').hidden = !reintentar;
        el('sdrinv-bloque').hidden = false;
    }

    function ocultarBloque() { el('sdrinv-bloque').hidden = true; }

    function mostrarPanel(si) { el('sdrinv-panel').hidden = !si; }

    // ------------------------------------------------------------------ token

    function claveAlmacen() { return 'sdrinv.token.' + propietario; }

    /**
     * Lee el token SOLO del fragmento (#token=...), que el navegador no envia al servidor y por tanto no queda en el registro de acceso de nginx
     * (L10, revision 2026-11-27). Un ?token= en la consulta se ignora y se retira de la barra de direcciones: ya habria pasado por el servidor.
     * El token se guarda en sessionStorage y se quita de la barra de direcciones.
     */
    function leerToken() {
        let encontrado = '';
        try {
            const consulta = new URLSearchParams(window.location.search);
            if (consulta.has('token')) {
                consulta.delete('token');
                const resto = consulta.toString();
                window.history.replaceState(null, '', window.location.pathname + (resto ? '?' + resto : '') + window.location.hash);
            }

            const fragmento = new URLSearchParams(window.location.hash.replace(/^#/, ''));
            encontrado = fragmento.get('token') || '';
            if (encontrado) {
                window.history.replaceState(null, '', window.location.pathname + window.location.search);
                try { window.sessionStorage.setItem(claveAlmacen(), encontrado); } catch (e) { /* sin almacenamiento: no se podra recargar la pagina sin el enlace */ }
            } else {
                try { encontrado = window.sessionStorage.getItem(claveAlmacen()) || ''; } catch (e) { encontrado = ''; }
            }
        } catch (e) {
            encontrado = '';
        }
        return encontrado.trim();
    }

    function olvidarToken() {
        try { window.sessionStorage.removeItem(claveAlmacen()); } catch (e) { /* sin almacenamiento */ }
        token = '';
    }

    // ------------------------------------------------------------------ audio (G.711 mu-law por el relay)

    function construirTabla() {
        tablaMulaw = new Float32Array(256);
        for (let i = 0; i < 256; i++) {
            const b = ~i & 0xFF;
            const signo = b & 0x80;
            const exponente = (b >> 4) & 0x07;
            const mantisa = b & 0x0F;
            const muestra = (((mantisa << 3) + 0x84) << exponente) - 0x84;
            tablaMulaw[i] = (signo ? -muestra : muestra) / 32768;
        }
    }

    function aBytes(datos) {
        if (typeof datos === 'string') {
            const bin = atob(datos);
            const bytes = new Uint8Array(bin.length);
            for (let i = 0; i < bin.length; i++) { bytes[i] = bin.charCodeAt(i); }
            return bytes;
        }
        return Uint8Array.from(datos || []);
    }

    /** Crea o reanuda el contexto de audio. Debe llamarse desde un gesto del usuario (clic). */
    function activarAudio() {
        const Contexto = window.AudioContext || window.webkitAudioContext;
        if (!Contexto) {
            el('sdrinv-audio-estado').textContent = t('SdrWeb_AudioNoDisponible');
            return;
        }
        if (!contexto) {
            contexto = new Contexto();
            ganancia = contexto.createGain();
            ganancia.gain.value = silenciado ? 0 : 1;
            ganancia.connect(contexto.destination);
        }
        if (contexto.state === 'suspended') { contexto.resume(); }
        el('sdrinv-audio').hidden = true;
        el('sdrinv-silenciar').hidden = false;
        el('sdrinv-audio-estado').textContent = t('SdrWeb_AudioActivo');
    }

    function alternarSilencio() {
        silenciado = !silenciado;
        if (ganancia) { ganancia.gain.value = silenciado ? 0 : 1; }
        el('sdrinv-silenciar').textContent = t(silenciado ? 'SdrWeb_AudioQuitarSilencio' : 'SdrWeb_AudioSilenciar');
    }

    function detenerAudio() {
        if (contexto) {
            try { contexto.close(); } catch (e) { /* ya cerrado */ }
        }
        contexto = null;
        ganancia = null;
        proximoAudio = 0;
        el('sdrinv-audio').hidden = false;
        el('sdrinv-silenciar').hidden = true;
        el('sdrinv-audio-estado').textContent = t('SdrWeb_AudioPendiente');
    }

    function reproducir(audio) {
        if (!contexto || contexto.state !== 'running') { return; }
        if (audio.codec !== 'pcmu') {
            if (!codecAvisado) { codecAvisado = true; el('sdrinv-audio-estado').textContent = t('SdrWeb_AudioNoDisponible'); }
            return;
        }
        if (!tablaMulaw) { construirTabla(); }
        const bytes = aBytes(audio.datos);
        if (bytes.length === 0) { return; }
        const tasa = audio.tasaHz > 0 ? audio.tasaHz : 8000;
        const buffer = contexto.createBuffer(1, bytes.length, tasa);
        const salida = buffer.getChannelData(0);
        for (let i = 0; i < bytes.length; i++) { salida[i] = tablaMulaw[bytes[i]]; }
        const fuente = contexto.createBufferSource();
        fuente.buffer = buffer;
        fuente.connect(ganancia);
        const ahora = contexto.currentTime;
        if (proximoAudio < ahora + 0.02) { proximoAudio = ahora + COLCHON_S; }
        if (proximoAudio > ahora + LATENCIA_MAXIMA_S) { return; }
        fuente.start(proximoAudio);
        proximoAudio += buffer.duration;
    }

    // ------------------------------------------------------------------ comandos (solo receptor virtual)

    function enviarSiguiente() {
        temporizador = null;
        if (!conexion || !idSesion || colaComandos.size === 0) { return; }
        const primero = colaComandos.keys().next().value;
        const args = colaComandos.get(primero);
        colaComandos.delete(primero);
        conexion.invoke('EnviarComando', idSesion, primero, args.numero, args.texto, args.activo).catch(function () { /* el hub avisa por Resultado; si se cae, se muestra el estado */ });
        if (colaComandos.size > 0) { temporizador = setTimeout(enviarSiguiente, INTERVALO_COMANDOS_MS); }
    }

    /** Encola un comando; si ya habia uno igual pendiente, se queda solo el ultimo valor. */
    function programar(comando, numero, texto, activo) {
        colaComandos.delete(comando);
        colaComandos.set(comando, { numero: numero === undefined ? null : numero, texto: texto === undefined ? null : texto, activo: activo === undefined ? null : activo });
        if (!temporizador) { temporizador = setTimeout(enviarSiguiente, 0); }
    }

    function modoSugerido(f) {
        if (f >= 87.5e6 && f <= 108e6) { return 2; }
        if (f >= 118e6 && f <= 137e6) { return 0; }
        if (f >= 144e6) { return 1; }
        return f < 10e6 ? 4 : 3;
    }

    function pintarReceptor() {
        if (!panadapter) { return; }
        panadapter.establecerCanales(local.frecuenciaHz > 0 ? [{
            id: 1,
            frecuenciaHz: local.frecuenciaHz,
            anchoHz: local.anchoHz,
            modo: local.modo,
            activo: true,
            etiqueta: MODOS[local.modo]
        }] : []);
        el('sdrinv-sin-sintonia').hidden = local.frecuenciaHz > 0 || !primeraLinea;
    }

    function sintonizar(frecuenciaHz) {
        if (!(frecuenciaHz > 0) || !idSesion) { return; }
        const f = Math.round(frecuenciaHz);
        if (local.frecuenciaHz === 0 && !local.modoElegido) {
            local.modo = modoSugerido(f);
            el('sdrinv-modo').value = MODOS[local.modo];
            programar('modo', undefined, MODOS[local.modo]);
        }
        local.frecuenciaHz = f;
        el('sdrinv-frecuencia').value = (f / 1000).toFixed(3);
        programar('sintonizar', f);
        pintarReceptor();
        el('sdrpan-anuncio').textContent = t('SdrPan_Sintonizado', (f / 1e6).toFixed(4));
    }

    function cambiarAncho(ancho) {
        local.anchoHz = Math.max(0, Math.round(ancho));
        el('sdrinv-ancho').value = String(local.anchoHz);
        programar('ancho', local.anchoHz);
        pintarReceptor();
    }

    // ------------------------------------------------------------------ hub

    function sesionTerminada(prefijo, reintentar) {
        cerrada = true;
        unido = false;
        idSesion = null;
        colaComandos = new Map();
        detenerAudio();
        mostrarPanel(false);
        estado('SdrWeb_Estado_Desconectado', 'aviso');
        bloque(prefijo, reintentar);
        el('sdrinv-union').hidden = !reintentar;
    }

    /** Traduce el motivo de cierre que manda la estacion a un estado de la pagina. */
    function motivoACierre(motivo) {
        const m = String(motivo || '').toLowerCase();
        if (m.indexOf('caduc') >= 0) { sesionTerminada('Expirada', false); olvidarToken(); return; }
        if (m.indexOf('revoc') >= 0) { sesionTerminada('Revocada', false); olvidarToken(); return; }
        if (m.indexOf('expuls') >= 0) { sesionTerminada('Expulsado', false); olvidarToken(); return; }
        if (m.indexOf('cuota') >= 0) { sesionTerminada('Cuota', true); return; }
        if (m.indexOf('no disponible') >= 0) { sesionTerminada('NoDisponible', true); return; }
        sesionTerminada('Cerrada', true);
    }

    function alResultado(r) {
        if (!unido) {
            if (r.codigo === 200 && r.idSesion) {
                idSesion = r.idSesion;
                unido = true;
                cerrada = false;
                ocultarBloque();
                el('sdrinv-union').hidden = true;
                mostrarPanel(true);
                estado('SdrWeb_Estado_Conectado', 'correcto');
                if (r.aviso) { el('sdrinv-info').textContent = t('SdrWeb_Aviso', r.aviso); }
                if (local.frecuenciaHz > 0) {
                    // Tras una reconexion la sesion es nueva: se repite la sintonia local.
                    programar('modo', undefined, MODOS[local.modo]);
                    programar('sintonizar', local.frecuenciaHz);
                    if (local.anchoHz > 0) { programar('ancho', local.anchoHz); }
                }
                return;
            }
            if (r.codigo === 401) { olvidarToken(); bloque('Invalida', false); el('sdrinv-union').hidden = true; }
            else if (r.codigo === 503) { bloque('NoDisponible', true); }
            else if (r.codigo === 409) { bloque('Limite', true); }
            else if (r.codigo === 429) { bloque('Limite', true); }
            else { bloque('Error', true); }
            estado('SdrWeb_Estado_Desconectado', 'error');
            return;
        }
        if (r.codigo === 429) { el('sdrinv-info').textContent = t('SdrWeb_Limitado'); return; }
        if (r.codigo === 401) { motivoACierre('revocada'); return; }
        if (r.codigo === 503) { sesionTerminada('NoDisponible', true); return; }
        if (r.codigo >= 400) { el('sdrinv-info').textContent = t('SdrWeb_Rechazado', r.mensaje || r.codigo); return; }
        if (r.aviso) { el('sdrinv-info').textContent = t('SdrWeb_Aviso', r.aviso); }
    }

    function alEspectro(linea) {
        if (!panadapter) { return; }
        if (!primeraLinea) {
            primeraLinea = true;
            el('sdrinv-espera').hidden = true;
            pintarReceptor();
        }
        panadapter.linea(linea);
    }

    function unirseAlHub() {
        const baja = !!el('sdrinv-baja-tasa').checked;
        el('sdrinv-baja-tasa-vivo').checked = baja;
        return conexion.invoke('Unirse', propietario, token, baja);
    }

    async function conectar() {
        ocultarBloque();
        estado('SdrWeb_Estado_Cargando', 'info');
        cerrada = false;
        unido = false;
        idSesion = null;
        primeraLinea = false;
        el('sdrinv-espera').hidden = false;
        el('sdrinv-union').hidden = true;
        // El clic de "Unirse" es el gesto que el navegador pide para el audio.
        activarAudio();
        if (typeof signalR === 'undefined') { bloque('Error', true); estado('SdrWeb_Estado_Desconectado', 'error'); return; }
        if (conexion) { try { await conexion.stop(); } catch (e) { /* ya parada */ } }
        conexion = new signalR.HubConnectionBuilder().withUrl(raiz.dataset.hub).withAutomaticReconnect().build();
        conexion.on('Resultado', alResultado);
        conexion.on('Espectro', alEspectro);
        conexion.on('Audio', reproducir);
        conexion.on('SesionCerrada', function (cierre) { motivoACierre(cierre && cierre.motivo); });
        conexion.onreconnecting(function () { unido = false; idSesion = null; estado('SdrWeb_Estado_Reconectando', 'aviso'); });
        conexion.onreconnected(function () {
            // La conexion nueva tiene otro identificador: se vuelve a presentar la invitacion.
            if (token && !cerrada) { unirseAlHub().catch(function () { bloque('Error', true); }); }
        });
        conexion.onclose(function () {
            if (!cerrada) { unido = false; idSesion = null; estado('SdrWeb_Estado_Desconectado', 'error'); mostrarPanel(false); bloque('Error', true); }
        });
        try {
            await conexion.start();
            await unirseAlHub();
        } catch (e) {
            estado('SdrWeb_Estado_Desconectado', 'error');
            bloque('Error', true);
        }
    }

    async function salir() {
        cerrada = true;
        unido = false;
        try { if (conexion) { await conexion.invoke('Salir'); await conexion.stop(); } } catch (e) { /* ya desconectado */ }
        idSesion = null;
        colaComandos = new Map();
        detenerAudio();
        olvidarToken();
        mostrarPanel(false);
        estado('SdrWeb_Estado_Desconectado', 'info');
    }

    // ------------------------------------------------------------------ controles

    function numero(id, defecto) {
        const v = parseFloat(el(id).value);
        return Number.isFinite(v) ? v : defecto;
    }

    function enlazarControles() {
        el('sdrinv-unirse').addEventListener('click', conectar);
        el('sdrinv-reintentar').addEventListener('click', function () { if (token) { conectar(); } else { window.location.reload(); } });
        el('sdrinv-salir').addEventListener('click', salir);
        el('sdrinv-audio').addEventListener('click', activarAudio);
        el('sdrinv-silenciar').addEventListener('click', alternarSilencio);
        el('sdrinv-sintonizar').addEventListener('click', function () { sintonizar(numero('sdrinv-frecuencia', 0) * 1000); });
        el('sdrinv-frecuencia').addEventListener('keydown', function (e) { if (e.key === 'Enter') { sintonizar(numero('sdrinv-frecuencia', 0) * 1000); } });
        el('sdrinv-modo').addEventListener('change', function () {
            local.modo = Math.max(0, MODOS.indexOf(el('sdrinv-modo').value));
            local.modoElegido = true;
            local.anchoHz = 0;
            el('sdrinv-ancho').value = '0';
            programar('modo', undefined, MODOS[local.modo]);
            pintarReceptor();
        });
        el('sdrinv-ancho').addEventListener('change', function () { cambiarAncho(numero('sdrinv-ancho', 0)); });
        el('sdrinv-volumen').addEventListener('input', function () { programar('volumen', numero('sdrinv-volumen', 0)); });
        el('sdrinv-notch').addEventListener('change', function () { programar('notch', numero('sdrinv-notch', 0)); });
        el('sdrinv-silenciador').addEventListener('change', function () { programar('silenciador', undefined, undefined, el('sdrinv-silenciador').checked); });
        el('sdrinv-agc').addEventListener('change', function () { programar('agc', undefined, undefined, el('sdrinv-agc').checked); });
        el('sdrinv-nr').addEventListener('change', function () { programar('reductor_ruido', undefined, undefined, el('sdrinv-nr').checked); });
        el('sdrinv-nb').addEventListener('change', function () { programar('supresor_impulsos', undefined, undefined, el('sdrinv-nb').checked); });
        el('sdrinv-baja-tasa-vivo').addEventListener('change', function () { programar('baja_tasa', undefined, undefined, el('sdrinv-baja-tasa-vivo').checked); });

        el('sdrpan-acercar').addEventListener('click', function () { panadapter.acercar(); });
        el('sdrpan-alejar').addEventListener('click', function () { panadapter.alejar(); });
        el('sdrpan-reiniciar').addEventListener('click', function () { panadapter.reiniciarZoom(); });
        el('sdrpan-centrar').addEventListener('click', function () { panadapter.centrarEnCanal(); });
        el('sdrpan-paso').addEventListener('change', function () { panadapter.establecerPaso(parseInt(el('sdrpan-paso').value, 10)); });
        el('sdrpan-picos').addEventListener('change', function () { panadapter.mostrarPicos(el('sdrpan-picos').checked); });
        const contraste = function () { panadapter.establecerContraste(parseInt(el('sdrpan-piso').value, 10), parseInt(el('sdrpan-techo').value, 10)); };
        el('sdrpan-piso').addEventListener('input', contraste);
        el('sdrpan-techo').addEventListener('input', contraste);
    }

    function iniciarPanadapter() {
        panadapter = SdrPanadapter.crear({
            espectro: el('sdrinv-espectro'),
            waterfall: el('sdrinv-waterfall'),
            // El invitado solo tiene un receptor: Ctrl+clic y clic derecho tambien sintonizan ese.
            alSintonizar: function (f) { sintonizar(f); },
            alAjustarFrecuencia: function (delta) { if (local.frecuenciaHz > 0) { sintonizar(local.frecuenciaHz + delta); } },
            alFiltro: function (id, ancho) { cambiarAncho(ancho); },
            alActivar: function (centro) { sintonizar(centro); },
            alAnunciar: function (texto) { el('sdrpan-anuncio').textContent = texto; },
            alCursor: function (f) {
                el('sdrpan-cursor').textContent = f === null ? t('SdrPan_SinCursor') : t('SdrPan_Cursor', (f / 1e6).toFixed(4));
            }
        });
    }

    function iniciar() {
        raiz = el('sdrinv-raiz');
        if (!raiz) { return; }
        propietario = raiz.dataset.propietario || '';
        iniciarPanadapter();
        enlazarControles();
        el('sdrinv-baja-tasa').checked = raiz.dataset.bajaTasa === 'true' || !!(navigator.connection && navigator.connection.saveData);
        mostrarPanel(false);
        token = propietario ? leerToken() : '';
        if (!propietario || !token) {
            estado('SdrWeb_Estado_Desconectado', 'aviso');
            bloque('Vacio', false);
            return;
        }
        estado('SdrWeb_Estado_Desconectado', 'info');
        el('sdrinv-union').hidden = false;
    }

    if (document.readyState === 'loading') { document.addEventListener('DOMContentLoaded', iniciar); } else { iniciar(); }
    return { iniciar: iniciar };
})();
