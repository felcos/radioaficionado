'use strict';

/**
 * Panel del invitado de una estacion compartida (PRP estacion-compartida-roles).
 * La web identifica y reenvia: la estacion de casa decide. Aqui solo se muestra el estado y se envian ordenes; el servidor
 * pone la identidad (el navegador no puede hacerse pasar por otra persona) y la estacion rechaza lo que no corresponda.
 */
const EstacionInvitado = (function () {
    // Valores numericos de TipoComandoRig (un test los fija: no se renumera nada, solo se anade al final).
    const TIPO = {
        cambiarFrecuencia: 0,
        cambiarModo: 1,
        cambiarPtt: 3,
        cambiarPotencia: 8,
        latidoPtt: 18,
        pedirTurno: 23,
        liberarTurno: 24
    };
    // La estacion suelta el PTT si deja de recibir latidos durante 2 s: se envia uno cada 500 ms.
    const LATIDO_MS = 500;

    // Claves de textos por codigo estable (el diccionario las sirve en el idioma activo).
    const CLAVES_CONEXION = {
        conectado: 'js.estacion.conexion.conectado',
        desconectado: 'js.estacion.conexion.desconectado',
        reconectando: 'js.estacion.conexion.reconectando',
        sinAcceso: 'js.estacion.conexion.sinAcceso',
        expulsado: 'js.estacion.conexion.expulsado',
        desconocido: 'js.estacion.conexion.desconocido'
    };
    const CLAVES_AVISO = {
        turno_concedido: 'js.estacion.aviso.turno_concedido',
        turno_terminado: 'js.estacion.aviso.turno_terminado',
        propietario_toma_radio: 'js.estacion.aviso.propietario_toma_radio',
        cuota_80: 'js.estacion.aviso.cuota_80',
        cuota_agotada: 'js.estacion.aviso.cuota_agotada',
        proteccion_swr: 'js.estacion.aviso.proteccion_swr',
        recordar_identificacion: 'js.estacion.aviso.recordar_identificacion',
        oyentes_maximos: 'js.estacion.aviso.oyentes_maximos',
        webrtc_no_disponible: 'js.estacion.aviso.webrtc_no_disponible'
    };
    const CLAVES_MOTIVO = {
        no_autorizado: 'js.estacion.motivo.no_autorizado',
        solo_propietario: 'js.estacion.motivo.solo_propietario',
        sin_permiso: 'js.estacion.motivo.sin_permiso',
        aprobacion_pendiente: 'js.estacion.motivo.aprobacion_pendiente',
        corte_activo: 'js.estacion.motivo.corte_activo',
        propietario_ausente: 'js.estacion.motivo.propietario_ausente',
        estacion_no_compartida: 'js.estacion.motivo.estacion_no_compartida',
        no_es_titular: 'js.estacion.motivo.no_es_titular',
        demasiados_comandos: 'js.estacion.motivo.demasiados_comandos',
        fuera_de_banda: 'js.estacion.motivo.fuera_de_banda',
        modo_no_permitido: 'js.estacion.motivo.modo_no_permitido',
        potencia_excedida: 'js.estacion.motivo.potencia_excedida',
        licencia_insuficiente: 'js.estacion.motivo.licencia_insuficiente',
        licencia_caducada: 'js.estacion.motivo.licencia_caducada',
        licencia_no_comprobada: 'js.estacion.motivo.licencia_no_comprobada',
        sin_licencia: 'js.estacion.motivo.sin_licencia',
        fuera_de_franja: 'js.estacion.motivo.fuera_de_franja',
        cuota_agotada: 'js.estacion.motivo.cuota_agotada',
        aviso_legal_pendiente: 'js.estacion.motivo.aviso_legal_pendiente',
        radio_no_disponible: 'js.estacion.motivo.radio_no_disponible',
        en_cola: 'js.estacion.motivo.en_cola'
    };
    const CLAVES_EXPULSION = {
        revocado: 'js.estacion.expulsion.revocado',
        suspendido: 'js.estacion.expulsion.suspendido',
        corte: 'js.estacion.expulsion.corte',
        licencia_caducada: 'js.estacion.expulsion.licencia_caducada',
        acceso_caducado: 'js.estacion.expulsion.acceso_caducado'
    };
    const CLAVE_MOTIVO_GENERICO = 'js.estacion.motivo.error';
    const CLAVE_AVISO_GENERICO = 'js.estacion.aviso.generico';
    const CLAVE_EXPULSION_GENERICA = 'js.estacion.expulsion.generica';

    let conexion = null;
    let restanteId = null;
    let raiz = null;
    let propietario = '';
    let permisos = [];
    let tieneTurno = false;
    let pttActivo = false;
    let latidoId = null;
    let caducaEn = null;
    let usuario = '';

    function el(id) {
        return document.getElementById(id);
    }

    function puede(permiso) {
        return permisos.indexOf(permiso) >= 0;
    }

    function mostrarAviso(clave, datos, clase) {
        const caja = el('est-avisos');
        if (!caja) { return; }
        const div = document.createElement('div');
        div.className = 'alert ' + (clase || 'alert-info');
        // Seguridad: los textos salen del diccionario, nunca se inserta contenido del servidor como HTML.
        div.textContent = RA.i18n.t(clave, datos || {});
        caja.prepend(div);
        while (caja.children.length > 5) { caja.removeChild(caja.lastChild); }
    }

    function ponerConexion(estado) {
        const pastilla = el('est-conexion');
        if (!pastilla) { return; }
        pastilla.dataset.estado = estado;
        pastilla.textContent = RA.i18n.t(CLAVES_CONEXION[estado] || CLAVES_CONEXION.desconocido);
    }

    function formatearFrecuencia(hz) {
        if (!hz || hz <= 0) { return '---'; }
        return (hz / 1000).toLocaleString(undefined, { minimumFractionDigits: 3, maximumFractionDigits: 3 }) + ' kHz';
    }

    function enviar(tipo, valor) {
        if (!conexion || conexion.state !== signalR.HubConnectionState.Connected) {
            mostrarAviso('js.estacion.sinConexion', null, 'alert-danger');
            return Promise.resolve();
        }
        const comando = {
            id: crypto.randomUUID(),
            tipo: tipo,
            usuarioId: propietario,
            payload: (valor === null || valor === undefined) ? {} : { valor: String(valor) },
            fechaCreacion: new Date().toISOString()
        };
        return conexion.invoke('EnviarComandoEstacion', propietario, comando).catch(function () {
            mostrarAviso('js.estacion.ordenRechazada', null, 'alert-danger');
        });
    }

    function actualizarBotones() {
        const ptt = el('est-ptt');
        if (ptt) { ptt.disabled = !tieneTurno; }
        ['est-set-frecuencia', 'est-set-modo', 'est-set-potencia'].forEach(function (id) {
            const b = el(id);
            if (b) { b.disabled = !tieneTurno; }
        });
    }

    function pintarEstadoRig(estado) {
        const vacio = el('est-radio-vacio');
        if (vacio) { vacio.hidden = true; }
        el('est-frecuencia').textContent = formatearFrecuencia(estado.frecuenciaHz);
        el('est-modo').textContent = estado.modo || '---';
        el('est-banda').textContent = estado.banda || '---';
        el('est-potencia').textContent = estado.potenciaVatios > 0 ? estado.potenciaVatios + ' W' : '---';
        el('est-swr').textContent = estado.swr > 0 ? 'SWR ' + estado.swr.toFixed(1) : '---';
        const tx = el('est-tx');
        tx.dataset.activo = estado.transmitiendo ? 'true' : 'false';
        tx.textContent = RA.i18n.t(estado.transmitiendo ? 'js.estacion.tx' : 'js.estacion.rx');
        tx.className = 'est-pastilla ' + (estado.transmitiendo ? 'est-estado-error' : '');
    }

    function pintarEspectro(linea) {
        const canvas = el('est-espectro');
        if (!canvas || !linea || !linea.magnitudesComprimidas) { return; }
        const datos = Uint8Array.from(atob(linea.magnitudesComprimidas), function (c) { return c.charCodeAt(0); });
        const ctx = canvas.getContext('2d');
        const estilo = getComputedStyle(document.documentElement);
        ctx.fillStyle = estilo.getPropertyValue('--tema-fondo-hundido') || 'transparent';
        ctx.fillRect(0, 0, canvas.width, canvas.height);
        ctx.strokeStyle = estilo.getPropertyValue('--tema-acento') || 'currentColor';
        ctx.beginPath();
        for (let i = 0; i < datos.length; i++) {
            const x = (i / datos.length) * canvas.width;
            const y = canvas.height - (datos[i] / 255) * canvas.height;
            if (i === 0) { ctx.moveTo(x, y); } else { ctx.lineTo(x, y); }
        }
        ctx.stroke();
    }

    function anadirDecodificacion(mensaje) {
        const caja = el('est-decod');
        if (!caja) { return; }
        const vacio = el('est-decod-vacio');
        if (vacio) { vacio.hidden = true; }
        const fila = document.createElement('div');
        fila.className = 'est-decod-fila';
        const hora = new Date(mensaje.marcaDeTiempo).toLocaleTimeString();
        fila.textContent = hora + ' ' + (mensaje.modo || '') + ' ' + mensaje.snr + ' ' + (mensaje.texto || '');
        caja.prepend(fila);
        while (caja.children.length > 60) { caja.removeChild(caja.lastChild); }
    }

    function pintarEstadoEstacion(estado) {
        el('est-titular').textContent = estado.titular
            ? (estado.titular === usuario ? RA.i18n.t('js.estacion.titularTu') : RA.i18n.t('js.estacion.titularOtro'))
            : RA.i18n.t('js.estacion.libre');
        el('est-cola').textContent = String((estado.cola || []).length);
        const posicion = (estado.cola || []).indexOf(usuario);
        const etiqueta = el('est-posicion');
        etiqueta.hidden = posicion < 0;
        if (posicion >= 0) { etiqueta.textContent = RA.i18n.t('js.estacion.posicion', { n: posicion + 1 }); }
        el('est-suspendido').hidden = !estado.suspendido;
        const antes = tieneTurno;
        tieneTurno = estado.titular === usuario && !estado.suspendido;
        caducaEn = estado.turnoCaducaEn ? new Date(estado.turnoCaducaEn) : null;
        if (antes && !tieneTurno) { soltarPtt(false); }
        actualizarBotones();
    }

    function repintarRestante() {
        const campo = el('est-restante');
        if (!campo) { return; }
        if (!tieneTurno || !caducaEn) { campo.textContent = '---'; return; }
        const s = Math.max(0, Math.round((caducaEn.getTime() - Date.now()) / 1000));
        campo.textContent = Math.floor(s / 60) + ':' + String(s % 60).padStart(2, '0');
    }

    function pulsarPtt() {
        if (!tieneTurno || pttActivo) { return; }
        pttActivo = true;
        el('est-ptt').setAttribute('aria-pressed', 'true');
        enviar(TIPO.cambiarPtt, 'true');
        latidoId = setInterval(function () { enviar(TIPO.latidoPtt, null); }, LATIDO_MS);
    }

    function soltarPtt(enviarOrden) {
        if (latidoId) { clearInterval(latidoId); latidoId = null; }
        if (!pttActivo) { return; }
        pttActivo = false;
        const b = el('est-ptt');
        if (b) { b.setAttribute('aria-pressed', 'false'); }
        if (enviarOrden !== false) { enviar(TIPO.cambiarPtt, 'false'); }
    }

    function unirse() {
        conexion.invoke('UnirseEstacion', propietario)
            .then(function (r) {
                permisos = r.permisos || permisos;
                ponerConexion('conectado');
                actualizarBotones();
            })
            .catch(function () {
                ponerConexion('sinAcceso');
                mostrarAviso('js.estacion.sinAcceso', null, 'alert-danger');
            });
    }

    function enlazarBotones() {
        const pedir = el('est-pedir');
        if (pedir) { pedir.addEventListener('click', function () { enviar(TIPO.pedirTurno, null); }); }
        const liberar = el('est-liberar');
        if (liberar) { liberar.addEventListener('click', function () { soltarPtt(true); enviar(TIPO.liberarTurno, null); }); }
        const f = el('est-set-frecuencia');
        if (f) {
            f.addEventListener('click', function () {
                const khz = parseFloat(el('est-in-frecuencia').value);
                if (!isFinite(khz) || khz <= 0) { mostrarAviso('js.estacion.valorNoValido', null, 'alert-warning'); return; }
                enviar(TIPO.cambiarFrecuencia, Math.round(khz * 1000));
            });
        }
        const m = el('est-set-modo');
        if (m) { m.addEventListener('click', function () { enviar(TIPO.cambiarModo, el('est-in-modo').value); }); }
        const p = el('est-set-potencia');
        if (p) {
            p.addEventListener('click', function () {
                const w = parseFloat(el('est-in-potencia').value);
                if (!isFinite(w) || w <= 0) { mostrarAviso('js.estacion.valorNoValido', null, 'alert-warning'); return; }
                enviar(TIPO.cambiarPotencia, w);
            });
        }
        const ptt = el('est-ptt');
        if (ptt) {
            ptt.addEventListener('pointerdown', function (e) { e.preventDefault(); pulsarPtt(); });
            ['pointerup', 'pointerleave', 'pointercancel', 'blur'].forEach(function (nombre) {
                ptt.addEventListener(nombre, function () { soltarPtt(true); });
            });
            ptt.addEventListener('keydown', function (e) { if (e.key === ' ' || e.key === 'Enter') { e.preventDefault(); pulsarPtt(); } });
            ptt.addEventListener('keyup', function (e) { if (e.key === ' ' || e.key === 'Enter') { soltarPtt(true); } });
        }
        document.addEventListener('visibilitychange', function () { if (document.hidden) { soltarPtt(true); } });
        window.addEventListener('pagehide', function () { soltarPtt(true); });
    }

    function iniciar() {
        raiz = el('est-operar');
        if (!raiz) { return; }
        propietario = raiz.dataset.propietario;
        usuario = raiz.dataset.usuario || '';
        permisos = (raiz.dataset.permisos || '').split(',').filter(Boolean);
        conexion = new signalR.HubConnectionBuilder()
            .withUrl('/hubs/relay-rig')
            .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
            .configureLogging(signalR.LogLevel.Warning)
            .build();

        conexion.on('RecibirEstadoRig', pintarEstadoRig);
        conexion.on('RecibirLineaEspectro', pintarEspectro);
        conexion.on('RecibirMensajeDecodificado', anadirDecodificacion);
        conexion.on('RecibirEstadoEstacion', pintarEstadoEstacion);
        conexion.on('RecibirAvisoEstacion', function (aviso) {
            const clase = /cuota|swr|expulsion|perdido|toma/.test(aviso.codigo) ? 'alert-warning' : 'alert-info';
            mostrarAviso(CLAVES_AVISO[aviso.codigo] || CLAVE_AVISO_GENERICO, aviso.datos || {}, clase);
        });
        conexion.on('RecibirRespuestaComando', function (r) {
            if (r && r.exitoso === false) {
                mostrarAviso(CLAVES_MOTIVO[r.codigoMensaje] || CLAVE_MOTIVO_GENERICO, null, 'alert-warning');
            }
        });
        conexion.on('RecibirExpulsion', function (codigo) {
            soltarPtt(false);
            tieneTurno = false;
            actualizarBotones();
            ponerConexion('expulsado');
            mostrarAviso(CLAVES_EXPULSION[codigo] || CLAVE_EXPULSION_GENERICA, null, 'alert-danger');
        });
        conexion.onreconnecting(function () { soltarPtt(false); ponerConexion('reconectando'); });
        conexion.onreconnected(function () { unirse(); });
        conexion.onclose(function () { soltarPtt(false); ponerConexion('desconectado'); });

        enlazarBotones();
        actualizarBotones();
        restanteId = setInterval(repintarRestante, 1000);
        conexion.start().then(unirse).catch(function () { ponerConexion('desconectado'); });
        window.addEventListener('beforeunload', function () {
            if (restanteId) { clearInterval(restanteId); }
        });
    }

    return { iniciar: iniciar };
})();

document.addEventListener('DOMContentLoaded', EstacionInvitado.iniciar);
