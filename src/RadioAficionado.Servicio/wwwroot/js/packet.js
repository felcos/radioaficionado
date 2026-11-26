'use strict';

/**
 * Packet y APRS por radio: conexion con el TNC, estaciones por radio y por Internet (lista y mapa local), monitor de tramas,
 * mensajes con confirmacion, transmision con aviso legal, baliza, digipeater, iGate, Direwolf y reproduccion de capturas.
 * Los textos salen del diccionario i18n de la pagina (pkt-textos); los colores, de los tokens del tema (--tema-*) y de RaTemas.paleta().
 * Todas las peticiones llevan la cabecera del panel (X-Panel-Rig) que exige la API local. Ninguna accion de esta pantalla transmite si
 * la transmision esta desactivada (lo decide el servidor).
 */
const Packet = (function () {
    const PREFIJO_ESTADO = { Desconectado: '[ ] ', Conectando: '[...] ', Conectado: '[OK] ', Reconectando: '[...] ', Fallido: '[X] ' };
    let textos = {};
    let configuracion = null;
    let estado = null;
    let mapa = null;
    let capaMarcadores = null;
    let monitorPausado = false;
    let conexionHub = null;
    let temporizador = null;
    const marcadores = {};
    const estaciones = {};

    function el(id) { return document.getElementById(id); }

    function cargarTextos() {
        const nodo = el('pkt-textos');
        if (nodo) {
            try { textos = JSON.parse(nodo.textContent || '{}'); } catch (e) { textos = {}; }
        }
    }

    /** Devuelve el texto de la clave sustituyendo {0}, {1}... por los argumentos. */
    function t(clave) {
        let texto = Object.prototype.hasOwnProperty.call(textos, clave) ? textos[clave] : clave;
        for (let i = 1; i < arguments.length; i++) {
            texto = texto.split('{' + (i - 1) + '}').join(String(arguments[i]));
        }
        return texto;
    }

    function tiene(clave) { return Object.prototype.hasOwnProperty.call(textos, clave); }

    function traducir(prefijo, codigo) {
        if (codigo === null || codigo === undefined || codigo === '') { return ''; }
        return tiene(prefijo + codigo) ? t(prefijo + codigo) : String(codigo);
    }

    function mensaje(texto, tipo) {
        const nodo = el('pkt-mensaje');
        nodo.textContent = texto;
        nodo.dataset.tipo = tipo || 'info';
        nodo.hidden = !texto;
    }

    /** Peticion a la API local con la cabecera del panel. Devuelve { ok, estado, datos }. */
    async function api(metodo, url, cuerpo) {
        const opciones = { method: metodo, headers: { 'X-Panel-Rig': '1' } };
        if (cuerpo !== undefined) {
            opciones.headers['Content-Type'] = 'application/json';
            opciones.body = JSON.stringify(cuerpo);
        }
        try {
            const respuesta = await fetch(url, opciones);
            let datos = null;
            try { datos = await respuesta.json(); } catch (e) { datos = null; }
            return { ok: respuesta.ok, estado: respuesta.status, datos: datos };
        } catch (e) {
            return { ok: false, estado: 0, datos: null };
        }
    }

    /** Texto de un error de la API: usa el codigo traducido y, si no existe, el mensaje del servidor. */
    function textoError(r) {
        if (!r.datos) { return t('Pkt_ErrorCarga'); }
        const codigo = r.datos.codigoMensaje;
        if (codigo === 'configuracion_invalida' && Array.isArray(r.datos.problemas)) {
            return t('Pkt_Err_configuracion_invalida', r.datos.problemas.map(function (p) { return p.campo + ' (' + p.motivo + ')'; }).join('; '));
        }
        if (tiene('Pkt_Motivo_' + codigo)) { return t('Pkt_Motivo_' + codigo); }
        if (tiene('Pkt_Err_' + codigo)) { return t('Pkt_Err_' + codigo); }
        return r.datos.mensaje || codigo || t('Pkt_ErrorCarga');
    }

    function hora(iso) {
        if (!iso) { return ''; }
        const d = new Date(iso);
        return isNaN(d.getTime()) ? String(iso) : d.toISOString().substring(11, 19);
    }

    function celda(fila, texto, clase) {
        const td = document.createElement('td');
        td.textContent = texto;
        if (clase) { td.className = clase; }
        fila.appendChild(td);
        return td;
    }

    // ---------------------------------------------------------------- estado

    function numero(id, valorPorDefecto) {
        const v = parseFloat(el(id).value);
        return isNaN(v) ? valorPorDefecto : v;
    }

    function rellenarConfiguracion(c) {
        configuracion = c;
        el('pkt-tnc-tipo').value = c.tnc.tipo;
        el('pkt-tnc-host').value = c.tnc.host;
        el('pkt-tnc-puerto').value = c.tnc.puerto;
        el('pkt-tnc-serie').value = c.tnc.puertoSerie;
        el('pkt-tnc-baudios').value = String(c.tnc.baudios);
        el('pkt-tnc-kiss').value = c.tnc.puertoKiss;
        el('pkt-tnc-agw').value = c.tnc.puertoAgw;
        el('pkt-tnc-reconectar').checked = !!c.tnc.reconectar;
        el('pkt-tnc-arrancar').checked = !!c.conectarAlArrancar;
        el('pkt-region').value = c.region || '';
        el('pkt-tx-ptt').checked = !!c.transmision.pttPorCoordinador;
        el('pkt-tx-max').value = c.transmision.maximoTramasPorMinuto;
        el('pkt-tx-fuera').checked = !!c.transmision.confirmarFueraDeBanda;
        el('pkt-bal-activa').checked = !!c.baliza.activa;
        el('pkt-bal-intervalo').value = c.baliza.intervaloMinutos;
        el('pkt-bal-minimo').value = c.baliza.intervaloMinimoMinutos;
        el('pkt-bal-comentario').value = c.baliza.comentario;
        el('pkt-bal-simbolo').value = c.baliza.simbolo;
        el('pkt-bal-tabla').value = c.baliza.tabla;
        el('pkt-bal-ruta').value = c.baliza.ruta;
        el('pkt-bal-destino').value = c.baliza.destino;
        el('pkt-bal-ssid').value = c.baliza.ssid;
        el('pkt-bal-ambiguedad').value = String(c.baliza.ambiguedad);
        el('pkt-bal-comprimida').checked = !!c.baliza.comprimida;
        el('pkt-bal-lat').value = c.baliza.latitud === null ? '' : c.baliza.latitud;
        el('pkt-bal-lon').value = c.baliza.longitud === null ? '' : c.baliza.longitud;
        el('pkt-dig-activo').checked = !!c.digipeater.activo;
        el('pkt-dig-alias').value = (c.digipeater.alias || []).join(',');
        el('pkt-dig-ventana').value = c.digipeater.ventanaDeduplicacionSegundos;
        el('pkt-dig-limite').value = c.digipeater.maximoPorMinuto;
        el('pkt-ig-servidor').value = c.igate.servidor;
        el('pkt-ig-puerto').value = c.igate.puerto;
        el('pkt-ig-ssid').value = c.igate.ssid;
        el('pkt-ig-filtro').value = c.igate.filtro;
        el('pkt-ig-radio').checked = !!c.igate.internetARadio;
        el('pkt-ig-ventana').value = c.igate.ventanaEstacionLocalMinutos;
        el('pkt-ig-limite').value = c.igate.maximoPorMinuto;
        el('pkt-dw-ruta').value = c.direwolf.ruta;
        el('pkt-dw-entrada').value = c.direwolf.dispositivoEntrada;
        el('pkt-dw-salida').value = c.direwolf.dispositivoSalida;
        el('pkt-dw-ptt').value = c.direwolf.metodoPtt;
        el('pkt-dw-puerto-ptt').value = c.direwolf.puertoPtt;
        el('pkt-dw-rigctld').value = c.direwolf.direccionRigctld;
        mostrarGrupos();
    }

    /** Muestra solo los campos del tipo de conexion elegido. */
    function mostrarGrupos() {
        const tipo = el('pkt-tnc-tipo').value;
        const visibles = { red: tipo !== 'KissSerie', serie: tipo === 'KissSerie', kiss: tipo !== 'Agw', agw: tipo === 'Agw' };
        document.querySelectorAll('[data-grupo]').forEach(function (nodo) {
            nodo.hidden = !visibles[nodo.dataset.grupo];
        });
    }

    function clon(c) { return JSON.parse(JSON.stringify(c)); }

    async function guardar(cambiar, okTexto) {
        if (!configuracion) { return false; }
        const nueva = clon(configuracion);
        cambiar(nueva);
        const r = await api('PUT', '/api/packet/configuracion', nueva);
        if (!r.ok) { mensaje(textoError(r), 'error'); return false; }
        rellenarConfiguracion(r.datos);
        mensaje(okTexto || t('Pkt_Guardado'), 'ok');
        await cargarEstado();
        return true;
    }

    function cambiosEnlace(c) {
        c.tnc.tipo = el('pkt-tnc-tipo').value;
        c.tnc.host = el('pkt-tnc-host').value.trim();
        c.tnc.puerto = numero('pkt-tnc-puerto', 8001);
        c.tnc.puertoSerie = el('pkt-tnc-serie').value.trim();
        c.tnc.baudios = parseInt(el('pkt-tnc-baudios').value, 10);
        c.tnc.puertoKiss = numero('pkt-tnc-kiss', 0);
        c.tnc.puertoAgw = numero('pkt-tnc-agw', 0);
        c.tnc.reconectar = el('pkt-tnc-reconectar').checked;
        c.conectarAlArrancar = el('pkt-tnc-arrancar').checked;
        c.region = el('pkt-region').value;
    }

    function pintarEstado(e) {
        estado = e;
        const enlace = e.enlace;
        const nodo = el('pkt-enlace-estado');
        nodo.textContent = (PREFIJO_ESTADO[enlace.estado] || '') + traducir('Pkt_Estado_', enlace.estado);
        nodo.className = 'ra-estado ' + (enlace.estado === 'Conectado' ? 'ra-estado--correcto' : (enlace.estado === 'Fallido' ? 'ra-estado--error' : 'ra-estado--aviso'));
        el('pkt-enlace-causa').textContent = enlace.causa !== 'Ninguna' && enlace.estado !== 'Conectado' ? traducir('Pkt_Causa_', enlace.causa) : '';
        const s = enlace.estadisticas;
        el('pkt-enlace-stats').textContent = t('Pkt_Stats', s.recibidas, s.enviadas, s.descartadasTamano, s.descartadasFrecuencia, s.descartadasInvalidas, s.origenInvalido, s.reconexiones);
        el('pkt-sin-indicativo').hidden = e.estacion.tieneIndicativo;

        const tx = e.transmision;
        const txNodo = el('pkt-tx-estado');
        txNodo.textContent = (tx.activada ? '[ON] ' : '[OFF] ') + (tx.activada ? t('Pkt_Tx_Activa') : t('Pkt_Tx_Inactiva')) + (tx.pttActivo ? ' - ' + t('Pkt_Tx_PttActivo') : '');
        txNodo.className = 'ra-estado ' + (tx.activada ? 'ra-estado--aviso' : 'ra-estado--info');
        const reserva = el('pkt-tx-reserva');
        reserva.hidden = !tx.propietarioReserva;
        reserva.textContent = tx.propietarioReserva ? t('Pkt_Tx_Reserva', tx.propietarioReserva) : '';
        el('pkt-tx-tramas').textContent = t('Pkt_Tx_Tramas', tx.tramasUltimoMinuto);
        el('pkt-tx-aviso').textContent = t('Pkt_Tx_Aviso_' + e.estacion.region);

        el('pkt-bal-info').textContent = [
            e.baliza.seAplicoMinimo ? t('Pkt_Bal_MinimoAplicado', configuracion ? configuracion.baliza.intervaloMinimoMinutos : '') : '',
            e.baliza.ultimaUtc ? t('Pkt_Bal_Ultima', hora(e.baliza.ultimaUtc)) : '',
            e.baliza.proximaUtc ? t('Pkt_Bal_Proxima', hora(e.baliza.proximaUtc)) : ''
        ].filter(Boolean).join(' ');
        el('pkt-dig-stats').textContent = t('Pkt_Dig_Stats', e.digipeater.retransmitidas, e.digipeater.ignoradas);
        el('pkt-ig-estado').textContent = t('Pkt_Ig_Estado', e.igate.conectado ? t('Pkt_Ig_Conectado') : t('Pkt_Ig_Desconectado'), e.igate.pasadasARed, e.igate.pasadasARadio);
        el('pkt-ig-codigo').textContent = e.igate.tieneCredenciales ? t('Pkt_Ig_TieneCodigo') : t('Pkt_Ig_SinCodigo');

        const f = e.frecuencia;
        el('pkt-frec-radio').textContent = f.hz ? t('Pkt_Frec_Radio', (f.hz / 1e6).toFixed(3)) : t('Pkt_Frec_Sin');
        el('pkt-frec-preset').textContent = t('Pkt_Frec_Preset', f.presetRegion, (f.presetHz / 1e6).toFixed(3));
        el('pkt-frec-aviso').hidden = f.coincideConRegion;

        const dw = el('pkt-dw-estado');
        dw.textContent = traducir('Pkt_Dw_Estado_', e.direwolf.estado);
        el('pkt-dw-salida-texto').textContent = (e.direwolf.salida || []).join('\n');

        const c = e.captura;
        el('pkt-cap-estado').textContent = c.total > 0 || c.activa ? t('Pkt_Cap_Estado', c.entregadas, c.total, c.invalidas) : '';
        el('pkt-est-cantidad').textContent = t('Pkt_Est_Cantidad', e.estaciones);
    }

    async function cargarEstado() {
        const r = await api('GET', '/api/packet/estado');
        if (r.ok) { pintarEstado(r.datos); } else { el('pkt-enlace-estado').textContent = t('Pkt_ErrorCarga'); }
    }

    async function cargarConfiguracion() {
        const r = await api('GET', '/api/packet/configuracion');
        if (r.ok) { rellenarConfiguracion(r.datos); } else { mensaje(t('Pkt_ErrorCarga'), 'error'); }
    }

    // ---------------------------------------------------------------- estaciones y mapa

    function fuenteTexto(e) {
        if (e.porRadio && e.porInternet) { return t('Pkt_Fuente_Ambas'); }
        return e.porRadio ? t('Pkt_Fuente_Radio') : t('Pkt_Fuente_Internet');
    }

    function datosTexto(e) {
        const partes = [];
        if (e.micE) { partes.push(t('Pkt_MicE')); }
        if (e.velocidadKmh !== null && e.velocidadKmh !== undefined && e.velocidadKmh > 0) { partes.push(e.velocidadKmh + ' km/h'); }
        if (e.rumbo) { partes.push(Math.round(e.rumbo) + ' deg'); }
        if (e.altitudM !== null && e.altitudM !== undefined) { partes.push(Math.round(e.altitudM) + ' m'); }
        if (e.meteo) { partes.push(t('Pkt_Meteo', e.meteo.temperaturaC === null ? '-' : e.meteo.temperaturaC, e.meteo.vientoKmh === null ? '-' : e.meteo.vientoKmh, e.meteo.humedad === null ? '-' : e.meteo.humedad, e.meteo.presionHpa === null ? '-' : e.meteo.presionHpa)); }
        if (e.estado) { partes.push(e.estado); }
        if (e.comentario) { partes.push(e.comentario); }
        if (partes.length === 0) { partes.push(e.contenido); }
        return partes.join(' | ');
    }

    function posicionTexto(e) {
        if (e.latitud === null || e.latitud === undefined) { return e.posicionInvalida ? t('Pkt_Pos_Invalida') : t('Pkt_Sin_Posicion'); }
        return e.latitud.toFixed(4) + ', ' + e.longitud.toFixed(4);
    }

    function visible(e) {
        const filtro = el('pkt-est-filtro').value;
        return filtro === 'todas' || (filtro === 'radio' && e.porRadio) || (filtro === 'internet' && e.porInternet);
    }

    function pintarEstaciones() {
        const cuerpo = el('pkt-est-filas');
        cuerpo.textContent = '';
        const lista = Object.keys(estaciones).map(function (k) { return estaciones[k]; }).filter(visible)
            .sort(function (a, b) { return String(b.ultimaUtc).localeCompare(String(a.ultimaUtc)); });
        const vacio = el('pkt-est-estado');
        vacio.hidden = lista.length > 0;
        vacio.textContent = t('Pkt_Est_Vacio');
        lista.slice(0, 500).forEach(function (e) {
            const fila = document.createElement('tr');
            celda(fila, e.id);
            celda(fila, fuenteTexto(e));
            celda(fila, posicionTexto(e));
            celda(fila, hora(e.ultimaUtc));
            celda(fila, datosTexto(e));
            cuerpo.appendChild(fila);
        });
        el('pkt-est-cantidad').textContent = t('Pkt_Est_Cantidad', lista.length);
        pintarMapa(lista);
    }

    function iniciarMapa() {
        if (mapa || typeof L === 'undefined') { return; }
        try {
            mapa = L.map('pkt-mapa', { center: [40, -3], zoom: 4, minZoom: 1, maxZoom: 12, worldCopyJump: true, attributionControl: false });
            capaMarcadores = L.layerGroup().addTo(mapa);
            fetch('/lib/mapa-base/paises-110m.geojson').then(function (r) { return r.json(); }).then(function (datos) {
                const p = RaTemas.paleta();
                L.geoJSON(datos, { style: { color: p.bordeSuave, weight: 0.8, fillColor: p.fondoElevado, fillOpacity: 1 }, interactive: false }).addTo(mapa).bringToBack();
            }).catch(function () { /* sin fondo local: el mapa sigue con las estaciones */ });
        } catch (e) {
            mapa = null;
            el('pkt-mapa-aviso').hidden = false;
        }
    }

    /** Color por fuente + forma del trazo: radio = relleno y borde continuo; Internet = hueco y borde discontinuo; ambas = relleno grande con borde doble. */
    function pintarMapa(lista) {
        if (!mapa || !capaMarcadores) { return; }
        capaMarcadores.clearLayers();
        const p = RaTemas.paleta();
        lista.forEach(function (e) {
            if (e.latitud === null || e.latitud === undefined) { return; }
            const radio = e.porRadio && e.porInternet ? 8 : (e.porRadio ? 6 : 5);
            const color = e.porRadio ? p.series[0] : p.series[1];
            const marcador = L.circleMarker([e.latitud, e.longitud], {
                radius: radio,
                color: e.porRadio && e.porInternet ? p.texto : color,
                weight: e.porRadio && e.porInternet ? 3 : 2,
                dashArray: e.porRadio ? null : '3 3',
                fillColor: color,
                fillOpacity: e.porRadio ? 0.85 : 0.1
            });
            // El texto viene del aire: se entrega a Leaflet como nodo DOM con textContent (nunca como HTML).
            const popup = document.createElement('div');
            popup.textContent = e.id + ' - ' + fuenteTexto(e) + ' - ' + datosTexto(e);
            marcador.bindPopup(popup);
            marcador.addTo(capaMarcadores);
        });
    }

    async function cargarEstaciones() {
        const r = await api('GET', '/api/packet/estaciones?fuente=todas');
        const nodo = el('pkt-est-estado');
        if (!r.ok) { nodo.hidden = false; nodo.textContent = t('Pkt_ErrorCarga'); return; }
        Object.keys(estaciones).forEach(function (k) { delete estaciones[k]; });
        r.datos.forEach(function (e) { estaciones[e.id] = e; });
        pintarEstaciones();
        const o = await api('GET', '/api/packet/objetos');
        const lista = el('pkt-obj-lista');
        lista.textContent = '';
        const objetos = o.ok ? o.datos : [];
        el('pkt-obj-vacio').hidden = objetos.length > 0;
        objetos.forEach(function (x) {
            const li = document.createElement('li');
            li.textContent = (x.vivo ? '' : '(x) ') + x.nombre + ' - ' + x.emisor + ' - ' + x.latitud.toFixed(4) + ', ' + x.longitud.toFixed(4) + (x.comentario ? ' - ' + x.comentario : '');
            lista.appendChild(li);
        });
    }

    // ---------------------------------------------------------------- monitor

    function filaMonitor(tr) {
        const fila = document.createElement('tr');
        fila.dataset.sentido = tr.sentido;
        celda(fila, hora(tr.fechaUtc));
        celda(fila, t('Pkt_Sentido_' + tr.sentido));
        celda(fila, tr.texto + (tr.detalle ? '  | ' + tr.detalle : ''), 'pkt-trama');
        return fila;
    }

    function pasaFiltroMonitor(tr) {
        const sentido = el('pkt-mon-sentido').value;
        const texto = el('pkt-mon-texto').value.trim().toLowerCase();
        return (!sentido || tr.sentido === sentido) && (!texto || tr.texto.toLowerCase().indexOf(texto) >= 0);
    }

    async function cargarMonitor() {
        const r = await api('GET', '/api/packet/monitor?max=300');
        const estadoNodo = el('pkt-mon-estado');
        if (!r.ok) { estadoNodo.hidden = false; estadoNodo.textContent = t('Pkt_ErrorCarga'); return; }
        const cuerpo = el('pkt-mon-filas');
        cuerpo.textContent = '';
        r.datos.filter(pasaFiltroMonitor).forEach(function (tr) { cuerpo.appendChild(filaMonitor(tr)); });
        estadoNodo.hidden = cuerpo.children.length > 0;
        estadoNodo.textContent = t('Pkt_Mon_Vacio');
    }

    function tramaNueva(tr) {
        if (monitorPausado || !pasaFiltroMonitor(tr)) { return; }
        const cuerpo = el('pkt-mon-filas');
        cuerpo.insertBefore(filaMonitor(tr), cuerpo.firstChild);
        while (cuerpo.children.length > 500) { cuerpo.removeChild(cuerpo.lastChild); }
        el('pkt-mon-estado').hidden = true;
    }

    // ---------------------------------------------------------------- mensajes

    function textoEstadoMensaje(m, maximo) {
        let texto = traducir('Pkt_MsgEstado_', m.estado);
        if (m.estado === 'Enviando') {
            texto += ' (' + t('Pkt_Msg_Intentos', m.intentos, maximo) + (m.proximoIntentoUtc ? ', ' + t('Pkt_Msg_Proximo', hora(m.proximoIntentoUtc)) : '') + ')';
        }
        if (m.detalle) { texto += ' - ' + traducirDetalle(m.detalle); }
        return texto;
    }

    function traducirDetalle(detalle) {
        return tiene('Pkt_Motivo_' + detalle) ? t('Pkt_Motivo_' + detalle) : detalle;
    }

    function botonAccion(texto, alPulsar) {
        const b = document.createElement('button');
        b.type = 'button';
        b.className = 'btn btn-sm btn-outline-light pkt-acciones';
        b.textContent = texto;
        b.addEventListener('click', alPulsar);
        return b;
    }

    async function cargarMensajes() {
        const r = await api('GET', '/api/packet/mensajes');
        if (!r.ok) { mensaje(t('Pkt_ErrorCarga'), 'error'); return; }
        const maximo = configuracion ? configuracion.mensajes.maximoIntentos : 5;
        const sal = el('pkt-msg-salientes');
        sal.textContent = '';
        el('pkt-msg-vacio-sal').hidden = r.datos.salientes.length > 0;
        r.datos.salientes.forEach(function (m) {
            const li = document.createElement('li');
            li.dataset.estado = m.estado;
            li.appendChild(document.createTextNode('#' + m.numero + ' > ' + m.destinatario + ': ' + m.texto + ' - ' + textoEstadoMensaje(m, maximo)));
            if (m.estado === 'Enviando') {
                li.appendChild(botonAccion(t('Pkt_Msg_Cancelar'), async function () { await api('POST', '/api/packet/mensajes/' + m.id + '/cancelar'); await cargarMensajes(); }));
            } else if (m.estado === 'SinConfirmar' || m.estado === 'NoTransmitido') {
                li.appendChild(botonAccion(t('Pkt_Msg_Reintentar'), async function () {
                    const x = await api('POST', '/api/packet/mensajes/' + m.id + '/reintentar');
                    if (!x.ok) { mensaje(textoError(x), 'error'); }
                    await cargarMensajes();
                }));
            }
            sal.appendChild(li);
        });
        const ent = el('pkt-msg-entrantes');
        ent.textContent = '';
        el('pkt-msg-vacio-ent').hidden = r.datos.entrantes.length > 0;
        r.datos.entrantes.forEach(function (m) {
            const li = document.createElement('li');
            li.dataset.estado = 'Entrante';
            li.dataset.nuevo = m.leido ? '0' : '1';
            li.textContent = hora(m.fechaUtc) + ' ' + m.origen + (m.esBoletin ? ' (' + t('Pkt_Msg_Boletin') + ')' : '') + ': ' + m.texto + ' [' + (m.fuente === 'Radio' ? 'RF' : 'IS') + ']';
            ent.appendChild(li);
        });
    }

    // ---------------------------------------------------------------- acciones

    async function accionConEstado(r, textoOk) {
        if (r.ok) { mensaje(textoOk || t('Pkt_Guardado'), 'ok'); } else { mensaje(textoError(r), 'error'); }
        await cargarEstado();
        return r.ok;
    }

    async function probar() {
        const nodo = el('pkt-prueba');
        nodo.hidden = false;
        nodo.textContent = t('Pkt_Cargando');
        const r = await api('POST', '/api/packet/tnc/probar');
        if (!r.datos) { nodo.textContent = t('Pkt_ErrorCarga'); return; }
        const d = r.datos;
        const partes = [(d.conectado ? '[OK] ' : '[X] ') + traducir('Pkt_Estado_', d.estado)];
        if (d.causa && d.causa !== 'Ninguna' && !d.conectado) { partes.push(traducir('Pkt_Causa_', d.causa)); }
        partes.push(traducir('Pkt_Accion_', d.accion));
        if (d.puertosAgw && d.puertosAgw.length) { partes.push(t('Pkt_Puertos_Agw', d.puertosAgw.join('; '))); }
        nodo.textContent = partes.join(' ');
        nodo.className = 'ra-estado pkt-nota ' + (d.conectado ? 'ra-estado--correcto' : 'ra-estado--error');
        await cargarEstado();
    }

    async function activarTransmision() {
        if (!el('pkt-tx-acepto').checked) { mensaje(t('Pkt_Err_falta_aviso_legal'), 'error'); return; }
        const region = estado ? estado.estacion.region : '';
        const r = await api('POST', '/api/packet/transmision/activar', { region: region, aceptoAviso: true });
        await accionConEstado(r, t('Pkt_Guardado'));
    }

    async function enviarMensaje() {
        const r = await api('POST', '/api/packet/mensajes', { destinatario: el('pkt-msg-dest').value.trim(), texto: el('pkt-msg-texto').value });
        if (r.ok) { el('pkt-msg-texto').value = ''; mensaje(t('Pkt_Guardado'), 'ok'); } else { mensaje(textoError(r), 'error'); }
        await cargarMensajes();
    }

    async function transmitirObjeto() {
        const lat = parseFloat(el('pkt-obj-lat').value);
        const lon = parseFloat(el('pkt-obj-lon').value);
        const r = await api('POST', '/api/packet/objetos', {
            nombre: el('pkt-obj-nombre').value.trim(), vivo: el('pkt-obj-vivo').checked,
            latitud: isNaN(lat) ? 999 : lat, longitud: isNaN(lon) ? 999 : lon, comentario: el('pkt-obj-comentario').value
        });
        await accionConEstado(r, t('Pkt_Obj_Transmitido'));
    }

    async function transmitirEstado() {
        const r = await api('POST', '/api/packet/estado-texto', { texto: el('pkt-obj-estado').value });
        await accionConEstado(r, t('Pkt_Obj_Transmitido'));
    }

    async function guardarCodigo() {
        const campo = el('pkt-ig-passcode');
        const r = await api('PUT', '/api/packet/igate/credenciales', { passcode: campo.value });
        campo.value = '';
        await accionConEstado(r, t('Pkt_Guardado'));
    }

    async function reproducirCaptura() {
        const r = await api('POST', '/api/packet/captura/reproducir', { texto: el('pkt-cap-texto').value, velocidad: numero('pkt-cap-velocidad', 1) });
        if (r.ok) { mensaje(t('Pkt_Cap_Iniciada', r.datos.total, r.datos.invalidas), 'ok'); } else { mensaje(textoError(r), 'error'); }
        await cargarEstado();
    }

    // El ejemplo sale de los recursos (Pkt_Cap_EjemploTexto): el script no fija textos.

    // ---------------------------------------------------------------- enlace con el servidor

    function conectarHub() {
        if (typeof signalR === 'undefined') { return; }
        conexionHub = new signalR.HubConnectionBuilder().withUrl('/hubs/packet').withAutomaticReconnect().build();
        conexionHub.on('Trama', tramaNueva);
        conexionHub.on('Estacion', function (e) { estaciones[e.id] = e; pintarEstaciones(); });
        conexionHub.on('MensajeSaliente', function () { cargarMensajes(); });
        conexionHub.on('MensajeEntrante', function (m) { mensaje(t('Pkt_Msg_Nuevo', m.origen, m.texto), 'info'); cargarMensajes(); });
        conexionHub.on('Estado', function (e) { pintarEstado(e); });
        conexionHub.start().catch(function () { /* sin hub: el sondeo periodico mantiene la pantalla al dia */ });
    }

    function enlazar(id, evento, manejador) { el(id).addEventListener(evento, manejador); }

    function enlazarBotones() {
        enlazar('pkt-tnc-tipo', 'change', mostrarGrupos);
        enlazar('pkt-btn-guardar-tnc', 'click', function () { guardar(cambiosEnlace); });
        enlazar('pkt-region', 'change', function () { guardar(cambiosEnlace); });
        enlazar('pkt-btn-probar', 'click', probar);
        enlazar('pkt-btn-conectar', 'click', async function () {
            await guardar(cambiosEnlace);
            const r = await api('POST', '/api/packet/tnc/conectar');
            await accionConEstado(r, t('Pkt_Estado_Conectando'));
        });
        enlazar('pkt-btn-desconectar', 'click', async function () { await accionConEstado(await api('POST', '/api/packet/tnc/desconectar'), t('Pkt_Estado_Desconectado')); });
        enlazar('pkt-est-filtro', 'change', pintarEstaciones);
        enlazar('pkt-btn-limpiar-est', 'click', async function () { await api('DELETE', '/api/packet/estaciones'); await cargarEstaciones(); });
        enlazar('pkt-mon-sentido', 'change', cargarMonitor);
        enlazar('pkt-mon-texto', 'input', cargarMonitor);
        enlazar('pkt-btn-pausar', 'click', function () {
            monitorPausado = !monitorPausado;
            el('pkt-btn-pausar').textContent = monitorPausado ? t('Pkt_Mon_Reanudar') : t('Pkt_Mon_Pausar');
        });
        enlazar('pkt-btn-enviar-msg', 'click', enviarMensaje);
        enlazar('pkt-btn-leidos', 'click', async function () { await api('POST', '/api/packet/mensajes/leidos'); await cargarMensajes(); });
        enlazar('pkt-btn-tx-activar', 'click', activarTransmision);
        enlazar('pkt-btn-tx-desactivar', 'click', async function () { await accionConEstado(await api('POST', '/api/packet/transmision/desactivar'), t('Pkt_Tx_Inactiva')); });
        enlazar('pkt-btn-guardar-tx', 'click', function () {
            guardar(function (c) {
                c.transmision.pttPorCoordinador = el('pkt-tx-ptt').checked;
                c.transmision.maximoTramasPorMinuto = numero('pkt-tx-max', 20);
                c.transmision.confirmarFueraDeBanda = el('pkt-tx-fuera').checked;
            });
        });
        enlazar('pkt-btn-guardar-bal', 'click', function () {
            guardar(function (c) {
                const b = c.baliza;
                b.activa = el('pkt-bal-activa').checked;
                b.intervaloMinutos = numero('pkt-bal-intervalo', 30);
                b.intervaloMinimoMinutos = numero('pkt-bal-minimo', 10);
                b.comentario = el('pkt-bal-comentario').value;
                b.simbolo = el('pkt-bal-simbolo').value || '>';
                b.tabla = el('pkt-bal-tabla').value || '/';
                b.ruta = el('pkt-bal-ruta').value.trim();
                b.destino = el('pkt-bal-destino').value.trim();
                b.ssid = numero('pkt-bal-ssid', 0);
                b.ambiguedad = parseInt(el('pkt-bal-ambiguedad').value, 10);
                b.comprimida = el('pkt-bal-comprimida').checked;
                const lat = el('pkt-bal-lat').value;
                const lon = el('pkt-bal-lon').value;
                b.latitud = lat === '' ? null : parseFloat(lat);
                b.longitud = lon === '' ? null : parseFloat(lon);
            });
        });
        enlazar('pkt-btn-emitir-bal', 'click', async function () { await accionConEstado(await api('POST', '/api/packet/baliza/emitir'), t('Pkt_Bal_Emitida')); });
        enlazar('pkt-btn-guardar-dig', 'click', async function () {
            const ok = await guardar(function (c) {
                c.digipeater.alias = el('pkt-dig-alias').value.split(',').map(function (x) { return x.trim().toUpperCase(); }).filter(Boolean);
                c.digipeater.ventanaDeduplicacionSegundos = numero('pkt-dig-ventana', 30);
                c.digipeater.maximoPorMinuto = numero('pkt-dig-limite', 30);
            });
            if (ok) { await api('POST', '/api/packet/digipeater/' + (el('pkt-dig-activo').checked ? 'true' : 'false')); await cargarConfiguracion(); await cargarEstado(); }
        });
        enlazar('pkt-btn-guardar-ig', 'click', function () {
            guardar(function (c) {
                c.igate.servidor = el('pkt-ig-servidor').value.trim();
                c.igate.puerto = numero('pkt-ig-puerto', 14580);
                c.igate.ssid = numero('pkt-ig-ssid', 10);
                c.igate.filtro = el('pkt-ig-filtro').value.trim();
                c.igate.internetARadio = el('pkt-ig-radio').checked;
                c.igate.ventanaEstacionLocalMinutos = numero('pkt-ig-ventana', 30);
                c.igate.maximoPorMinuto = numero('pkt-ig-limite', 60);
            });
        });
        enlazar('pkt-btn-ig-guardar-codigo', 'click', guardarCodigo);
        enlazar('pkt-btn-ig-borrar-codigo', 'click', async function () { await accionConEstado(await api('DELETE', '/api/packet/igate/credenciales'), t('Pkt_Guardado')); });
        enlazar('pkt-btn-ig-activar', 'click', async function () { await accionConEstado(await api('POST', '/api/packet/igate/activar'), t('Pkt_Guardado')); await cargarConfiguracion(); });
        enlazar('pkt-btn-ig-desactivar', 'click', async function () { await accionConEstado(await api('POST', '/api/packet/igate/desactivar'), t('Pkt_Guardado')); await cargarConfiguracion(); });
        enlazar('pkt-btn-obj-enviar', 'click', transmitirObjeto);
        enlazar('pkt-btn-estado-enviar', 'click', transmitirEstado);
        enlazar('pkt-btn-guardar-dw', 'click', function () {
            guardar(function (c) {
                c.direwolf.ruta = el('pkt-dw-ruta').value.trim();
                c.direwolf.dispositivoEntrada = el('pkt-dw-entrada').value;
                c.direwolf.dispositivoSalida = el('pkt-dw-salida').value;
                c.direwolf.metodoPtt = el('pkt-dw-ptt').value;
                c.direwolf.puertoPtt = el('pkt-dw-puerto-ptt').value;
                c.direwolf.direccionRigctld = el('pkt-dw-rigctld').value;
            });
        });
        enlazar('pkt-btn-dw-iniciar', 'click', async function () { await accionConEstado(await api('POST', '/api/packet/direwolf/iniciar'), t('Pkt_Dw_Estado_EnMarcha')); });
        enlazar('pkt-btn-dw-detener', 'click', async function () { await accionConEstado(await api('POST', '/api/packet/direwolf/detener'), t('Pkt_Dw_Estado_Detenido')); });
        enlazar('pkt-btn-cap-ejemplo', 'click', function () { el('pkt-cap-texto').value = t('Pkt_Cap_EjemploTexto'); });
        enlazar('pkt-btn-cap-reproducir', 'click', reproducirCaptura);
        enlazar('pkt-btn-cap-detener', 'click', async function () { await api('POST', '/api/packet/captura/detener'); await cargarEstado(); });
    }

    async function iniciar() {
        cargarTextos();
        if (!el('pkt-raiz')) { return; }
        enlazarBotones();
        iniciarMapa();
        await cargarConfiguracion();
        await Promise.all([cargarEstado(), cargarEstaciones(), cargarMonitor(), cargarMensajes()]);
        conectarHub();
        // Sondeo de respaldo (si el hub no conecta o se pierde un aviso): estado y mensajes cada 5 s.
        temporizador = setInterval(function () { cargarEstado(); cargarMensajes(); }, 5000);
        if (typeof RaTemas !== 'undefined' && RaTemas.alCambiar) { RaTemas.alCambiar(pintarEstaciones); }
    }

    document.addEventListener('DOMContentLoaded', iniciar);
    return { iniciar: iniciar };
})();
