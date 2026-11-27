'use strict';

/**
 * SDR: fuente de senal, espectro y waterfall con la rampa del tema, receptores virtuales con audio en el navegador, grabacion,
 * historial circular, memorias, exploracion e invitados. Los textos salen del diccionario i18n de la pagina (sdr-textos); los colores,
 * de los tokens del tema (--tema-*) y de RaTemas. Todas las peticiones llevan la cabecera del panel (X-Panel-Rig). Solo recepcion.
 */
const Sdr = (function () {
    let textos = {};
    let estado = null;
    let activo = 0;
    let ultimaLinea = null;
    let conexionHub = null;
    let contexto = null;
    let proximoAudio = 0;
    let rampa = null;
    let tamanoRampaTema = '';
    let panadapter = null;
    let memoriasCache = [];
    const MODOS = ['Am', 'FmEstrecha', 'FmAncha', 'Usb', 'Lsb', 'Cw'];
    const TIPOS_FUENTE = ['Sintetica', 'Soapy', 'RtlTcp', 'ProcesoExterno', 'Tci', 'Hpsdr', 'Archivo'];

    function el(id) { return document.getElementById(id); }

    function cargarTextos() {
        const nodo = el('sdr-textos');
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

    function mensaje(texto, tipo) {
        const nodo = el('sdr-mensaje');
        nodo.textContent = texto;
        nodo.className = 'ra-estado ra-estado--' + (tipo || 'info') + ' sdr-mensaje';
        nodo.hidden = !texto;
    }

    function aviso(texto) {
        const lista = el('sdr-avisos');
        const li = document.createElement('li');
        li.textContent = new Date().toLocaleTimeString() + ' ' + texto;
        lista.insertBefore(li, lista.firstChild);
        while (lista.children.length > 30) { lista.removeChild(lista.lastChild); }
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
            const tipo = respuesta.headers.get('content-type') || '';
            if (tipo.indexOf('json') >= 0) { datos = await respuesta.json(); } else { datos = await respuesta.text(); }
            if (!respuesta.ok) {
                const texto = datos && datos.mensaje ? datos.mensaje : String(respuesta.status);
                mensaje(t('Sdr_Aviso_Error', texto), 'error');
            }
            return { ok: respuesta.ok, estado: respuesta.status, datos: datos };
        } catch (e) {
            mensaje(t('Sdr_ErrorCarga'), 'error');
            return { ok: false, estado: 0, datos: null };
        }
    }

    // ------------------------------------------------------------------ estado

    function aplicarEstado(nuevo) {
        estado = nuevo;
        const conectado = !!nuevo.conectado;
        el('sdr-estado').textContent = t('Sdr_Estado_' + nuevo.estado) + (nuevo.fuente ? ' - ' + nuevo.fuente : '');
        el('sdr-motivo').textContent = nuevo.motivo || '';
        el('sdr-vacio').hidden = conectado;
        el('sdr-espectro-vacio').hidden = conectado && !!ultimaLinea;
        const motor = nuevo.motor || {};
        el('sdr-carga').textContent = conectado
            ? t('Sdr_Carga', Math.round((motor.carga || 0) * 100), motor.muestrasPerdidas || 0) + (motor.espectroReducido ? ' ' + t('Sdr_EspectroReducido') : '')
            : '';
        pintarReceptores();
        actualizarPanadapter();
        el('sdr-grab-estado').textContent = nuevo.grabando ? t('Sdr_Grab_Grabando', nuevo.rutaGrabacion || '') : (nuevo.circularSegundos > 0 ? t('Sdr_Circular_Activo', Math.round(nuevo.circularSegundos)) : '');
        const repro = nuevo.reproduccion;
        el('sdr-repro').hidden = !repro;
        if (repro) {
            el('sdr-repro-info').textContent = Math.round(repro.posicionS) + ' / ' + Math.round(repro.duracionS) + ' s' + (repro.incompleto ? ' - ' + t('Sdr_Repro_Incompleto') : '');
        }
        el('sdr-comp-invitados').textContent = t('Sdr_Comp_Invitados', nuevo.invitados || 0) + (nuevo.estacionDisponible ? '' : ' - ' + t('Sdr_Comp_NoDisponible'));
    }

    async function cargarEstado() {
        const r = await api('GET', '/api/sdr/estado');
        if (r.ok) { aplicarEstado(r.datos); } else { el('sdr-estado').textContent = t('Sdr_ErrorCarga'); }
    }

    // ------------------------------------------------------------------ fuente

    function visibilidadFuente() {
        const tipo = el('sdr-tipo').value;
        const grupos = {
            red: ['RtlTcp', 'Tci', 'Hpsdr'],
            soapy: ['Soapy'],
            archivo: ['Archivo'],
            proceso: ['ProcesoExterno'],
            radio: ['Soapy', 'RtlTcp', 'ProcesoExterno', 'Tci', 'Hpsdr', 'Sintetica']
        };
        document.querySelectorAll('[data-grupo]').forEach(function (nodo) {
            nodo.hidden = grupos[nodo.dataset.grupo].indexOf(tipo) < 0;
        });
        const puertos = { RtlTcp: 1234, Tci: 50001, Hpsdr: 1024 };
        if (puertos[tipo]) { el('sdr-puerto').value = puertos[tipo]; }
    }

    function numero(id, defecto) {
        const v = parseFloat(el(id).value);
        return Number.isFinite(v) ? v : defecto;
    }

    async function conectar() {
        mensaje('', 'info');
        const cuerpo = {
            tipo: TIPOS_FUENTE.indexOf(el('sdr-tipo').value),
            host: el('sdr-host').value || null,
            puerto: el('sdr-puerto').value ? parseInt(el('sdr-puerto').value, 10) : null,
            dispositivo: el('sdr-dispositivo').value || null,
            ruta: el('sdr-ruta').value || null,
            ejecutable: el('sdr-ejecutable').value || null,
            tasaHz: el('sdr-tasa').value ? numero('sdr-tasa', null) : null,
            frecuenciaHz: numero('sdr-frecuencia', null),
            gananciaDb: numero('sdr-ganancia', null),
            ppm: numero('sdr-ppm', 0),
            conversorHz: numero('sdr-conversor', 0)
        };
        activarAudio();
        const r = await api('POST', '/api/sdr/fuente', cuerpo);
        if (r.ok) { aplicarEstado(r.datos); }
    }

    async function desconectar() {
        const r = await api('DELETE', '/api/sdr/fuente');
        if (r.ok) { ultimaLinea = null; aplicarEstado(r.datos); limpiarWaterfall(); }
    }

    async function aplicarAjustes() {
        const f = numero('sdr-frecuencia', 0);
        if (f > 0) { await api('PUT', '/api/sdr/frecuencia-central', { valor: f }); }
        await api('PUT', '/api/sdr/ganancia', { valor: numero('sdr-ganancia', 30) });
        const r = await api('PUT', '/api/sdr/correccion', { ppm: numero('sdr-ppm', 0), conversorHz: numero('sdr-conversor', 0) });
        if (r.ok) { aplicarEstado(r.datos); }
    }

    // ------------------------------------------------------------------ espectro y waterfall

    function rampaTema() {
        const clave = document.documentElement.getAttribute('data-tema') || '';
        if (!rampa || clave !== tamanoRampaTema) {
            tamanoRampaTema = clave;
            rampa = (typeof RaTemas !== 'undefined' && RaTemas.rampaWaterfall) ? RaTemas.rampaWaterfall(256) : null;
        }
        return rampa;
    }

    function colorToken(nombre, respaldo) {
        const v = getComputedStyle(document.documentElement).getPropertyValue(nombre).trim();
        return v || respaldo;
    }

    function limpiarWaterfall() {
        const c = el('sdr-waterfall');
        c.getContext('2d').clearRect(0, 0, c.width, c.height);
        const e = el('sdr-espectro');
        e.getContext('2d').clearRect(0, 0, e.width, e.height);
        if (panadapter) { panadapter.limpiar(); }
    }

    function alRecibirLinea(linea) {
        ultimaLinea = linea;
        el('sdr-espectro-vacio').hidden = true;
        if (panadapter) { panadapter.linea(linea); return; }
        dibujarEspectro();
        dibujarWaterfall(linea);
    }

    function frecuenciaDeX(x, ancho) {
        const n = ultimaLinea.magnitudes.length;
        const bin = Math.max(0, Math.min(n - 1, Math.round(x / ancho * (n - 1))));
        return ultimaLinea.frecuenciaMinHz + bin * ultimaLinea.resolucionHz;
    }

    function xDeFrecuencia(f, ancho) {
        const n = ultimaLinea.magnitudes.length;
        return (f - ultimaLinea.frecuenciaMinHz) / (ultimaLinea.resolucionHz * (n - 1)) * ancho;
    }

    function dibujarEspectro() {
        if (!ultimaLinea) { return; }
        const c = el('sdr-espectro');
        const g = c.getContext('2d');
        g.clearRect(0, 0, c.width, c.height);
        const n = ultimaLinea.magnitudes.length;
        g.strokeStyle = colorToken('--tema-acento', 'Highlight');
        g.lineWidth = 1.5;
        g.beginPath();
        for (let i = 0; i < n; i++) {
            const x = i / (n - 1) * c.width;
            const y = c.height - (ultimaLinea.magnitudes[i] / 255) * c.height;
            if (i === 0) { g.moveTo(x, y); } else { g.lineTo(x, y); }
        }
        g.stroke();
        // Marcas de los receptores virtuales (con texto, no solo color).
        g.font = '12px sans-serif';
        const marca = colorToken('--tema-aviso', 'Mark');
        const texto = colorToken('--tema-texto', 'CanvasText');
        ((estado && estado.canales) || []).forEach(function (canal) {
            const cfg = canal.configuracion;
            const x = xDeFrecuencia(cfg.frecuenciaHz, c.width);
            if (x < 0 || x > c.width) { return; }
            const mitad = (cfg.anchoFiltroHz > 0 ? cfg.anchoFiltroHz : 3000) / 2 / (ultimaLinea.resolucionHz * (n - 1)) * c.width;
            g.fillStyle = marca;
            g.globalAlpha = canal.id === activo ? 0.35 : 0.2;
            g.fillRect(x - mitad, 0, mitad * 2, c.height);
            g.globalAlpha = 1;
            g.fillStyle = texto;
            g.fillText('#' + canal.id + ' ' + t('Sdr_Modo_' + MODOS[cfg.modo] || cfg.modo), x + 3, 14);
        });
    }

    function dibujarWaterfall(linea) {
        const c = el('sdr-waterfall');
        const g = c.getContext('2d');
        g.drawImage(c, 0, 1);
        const colores = rampaTema();
        const n = linea.magnitudes.length;
        const imagen = g.createImageData(c.width, 1);
        for (let x = 0; x < c.width; x++) {
            const v = linea.magnitudes[Math.min(n - 1, Math.floor(x / c.width * n))];
            const col = colores ? colores[v] : [v, v, v];
            imagen.data[x * 4] = col[0];
            imagen.data[x * 4 + 1] = col[1];
            imagen.data[x * 4 + 2] = col[2];
            imagen.data[x * 4 + 3] = 255;
        }
        g.putImageData(imagen, 0, 0);
    }

    function lectura() {
        const canal = canalActivo();
        el('sdr-lectura').textContent = canal
            ? t('Sdr_Espectro_Lectura', canal.id, (canal.configuracion.frecuenciaHz / 1e6).toFixed(4), t('Sdr_Modo_' + MODOS[canal.configuracion.modo]))
            : '';
    }

    function canalActivo() {
        const lista = (estado && estado.canales) || [];
        return lista.find(function (c) { return c.id === activo; }) || lista[0] || null;
    }

    function modoSugerido(f) {
        if (f >= 87.5e6 && f <= 108e6) { return 2; }
        if (f >= 118e6 && f <= 137e6) { return 0; }
        if (f >= 144e6) { return 1; }
        return f < 10e6 ? 4 : 3;
    }

    async function crearReceptor(frecuencia) {
        const modo = modoSugerido(frecuencia);
        const r = await api('POST', '/api/sdr/canales', { id: 0, nombre: 'Rx', frecuenciaHz: Math.round(frecuencia), modo: modo, anchoFiltroHz: 0, destinos: 1 });
        if (r.ok) {
            activo = r.datos.id;
            mensaje(t('Sdr_Rx_Creado'), 'info');
            activarAudio();
            await cargarEstado();
        }
    }

    function alClicEspectro(evento) {
        if (!ultimaLinea) { return; }
        const c = el('sdr-espectro');
        const rect = c.getBoundingClientRect();
        crearReceptor(frecuenciaDeX((evento.clientX - rect.left) / rect.width * c.width, c.width));
    }

    function alTeclaEspectro(evento) {
        const canal = canalActivo();
        if (evento.key === 'Enter' && estado && estado.conectado) {
            crearReceptor(estado.frecuenciaCentralHz);
            evento.preventDefault();
        } else if (canal && (evento.key === 'ArrowLeft' || evento.key === 'ArrowRight')) {
            const paso = evento.shiftKey ? 1000 : 100;
            const cfg = Object.assign({}, canal.configuracion, { frecuenciaHz: canal.configuracion.frecuenciaHz + (evento.key === 'ArrowRight' ? paso : -paso) });
            actualizarCanal(canal.id, cfg);
            evento.preventDefault();
        }
    }

    // ------------------------------------------------------------------ panadapter interactivo (sdrPanadapter.js)

    function anunciarPanadapter(texto) {
        const nodo = el('sdrpan-anuncio');
        if (nodo) { nodo.textContent = texto; }
    }

    function megahercios(f) { return (f / 1e6).toFixed(4); }

    /** Pasa los receptores y las memorias al panadapter (marcas con texto, no solo color). */
    function actualizarPanadapter() {
        if (!panadapter) { return; }
        const lista = (estado && estado.canales) || [];
        const activoActual = canalActivo();
        panadapter.establecerCanales(lista.map(function (c) {
            return {
                id: c.id,
                frecuenciaHz: c.configuracion.frecuenciaHz,
                anchoHz: c.configuracion.anchoFiltroHz,
                modo: c.configuracion.modo,
                activo: !!activoActual && c.id === activoActual.id,
                etiqueta: t('Sdr_Modo_' + MODOS[c.configuracion.modo])
            };
        }));
        panadapter.establecerMarcadores(memoriasCache.map(function (m) {
            return { frecuenciaHz: m.frecuenciaHz, texto: m.nombre };
        }));
    }

    /** Clic: sintoniza el receptor activo; con Ctrl, clic derecho o sin receptores, crea uno nuevo. */
    function sintonizarDesdePanadapter(frecuencia, nuevo) {
        const canal = canalActivo();
        if (!canal || nuevo) {
            crearReceptor(frecuencia);
            return;
        }
        const cfg = Object.assign({}, canal.configuracion, { frecuenciaHz: Math.round(frecuencia) });
        actualizarCanal(canal.id, cfg);
        anunciarPanadapter(t('SdrPan_Sintonizado', megahercios(frecuencia)));
    }

    function ajustarDesdePanadapter(delta) {
        const canal = canalActivo();
        if (!canal) { return; }
        const cfg = Object.assign({}, canal.configuracion, { frecuenciaHz: canal.configuracion.frecuenciaHz + delta });
        actualizarCanal(canal.id, cfg);
    }

    function iniciarPanadapter() {
        panadapter = SdrPanadapter.crear({
            espectro: el('sdr-espectro'),
            waterfall: el('sdr-waterfall'),
            alSintonizar: sintonizarDesdePanadapter,
            alAjustarFrecuencia: ajustarDesdePanadapter,
            alFiltro: function (id, ancho) {
                const canal = ((estado && estado.canales) || []).find(function (c) { return c.id === id; });
                if (canal) { actualizarCanal(id, Object.assign({}, canal.configuracion, { anchoFiltroHz: ancho })); }
            },
            alSeleccionar: function (id) { activo = id; pintarReceptores(); actualizarPanadapter(); },
            alActivar: function (centro) { if (estado && estado.conectado) { crearReceptor(centro || estado.frecuenciaCentralHz); } },
            alAnunciar: anunciarPanadapter,
            alCursor: function (f) {
                el('sdrpan-cursor').textContent = f === null ? SdrPanadapter.t('SdrPan_SinCursor') : SdrPanadapter.t('SdrPan_Cursor', megahercios(f));
            }
        });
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

    // ------------------------------------------------------------------ receptores

    async function actualizarCanal(id, cfg) {
        const r = await api('PUT', '/api/sdr/canales/' + id, cfg);
        if (r.ok) { aplicarEstado(r.datos); lectura(); }
    }

    function campo(rotulo, tipo, valor, alCambiar, atributos) {
        const etiqueta = document.createElement('label');
        etiqueta.textContent = rotulo;
        const entrada = document.createElement('input');
        entrada.type = tipo;
        Object.keys(atributos || {}).forEach(function (k) { entrada.setAttribute(k, atributos[k]); });
        if (tipo === 'checkbox') {
            entrada.checked = !!valor;
            etiqueta.className = 'sdr-casilla';
            etiqueta.insertBefore(entrada, etiqueta.firstChild);
            etiqueta.insertBefore(document.createTextNode(' '), entrada.nextSibling);
            entrada.addEventListener('change', function () { alCambiar(entrada.checked); });
        } else {
            entrada.value = valor;
            entrada.className = 'form-control form-control-sm';
            etiqueta.appendChild(entrada);
            entrada.addEventListener('change', function () { alCambiar(parseFloat(entrada.value)); });
        }
        return etiqueta;
    }

    function pintarReceptores() {
        const cont = el('sdr-receptores');
        const lista = (estado && estado.canales) || [];
        el('sdr-rx-vacio').hidden = lista.length > 0;
        // Se reconstruye solo si cambia el conjunto o la configuracion (para no perder el foco mientras se escribe).
        const firma = JSON.stringify(lista.map(function (c) { return [c.id, c.configuracion]; })) + activo;
        if (cont.dataset.firma !== firma) {
            cont.dataset.firma = firma;
            cont.textContent = '';
            lista.forEach(function (canal) { cont.appendChild(tarjeta(canal)); });
        }
        lista.forEach(function (canal) {
            const nodo = cont.querySelector('[data-canal="' + canal.id + '"]');
            if (!nodo) { return; }
            nodo.querySelector('.sdr-nivel > span').style.width = Math.max(0, Math.min(100, (canal.nivelDbfs + 100) / 100 * 100)) + '%';
            nodo.querySelector('.sdr-nivel-texto').textContent = t('Sdr_Rx_Nivel', canal.nivelDbfs.toFixed(0)) + ' ' + (canal.silenciadorAbierto ? t('Sdr_Rx_Abierto') : t('Sdr_Rx_Cerrado'));
            nodo.dataset.silenciado = String(!canal.silenciadorAbierto);
        });
        lectura();
    }

    function tarjeta(canal) {
        const cfg = canal.configuracion;
        const caja = document.createElement('div');
        caja.className = 'sdr-rx';
        caja.dataset.canal = String(canal.id);
        caja.dataset.activo = String(canal.id === activo);
        const titulo = document.createElement('h4');
        titulo.textContent = '#' + canal.id + ' ' + (cfg.nombre || 'Rx');
        titulo.tabIndex = 0;
        titulo.addEventListener('click', function () { activo = canal.id; pintarReceptores(); actualizarPanadapter(); });
        caja.appendChild(titulo);
        const nivel = document.createElement('span');
        nivel.className = 'sdr-nivel';
        nivel.appendChild(document.createElement('span'));
        caja.appendChild(nivel);
        const texto = document.createElement('span');
        texto.className = 'sdr-nivel-texto';
        caja.appendChild(texto);

        const nuevo = function (cambios) { actualizarCanal(canal.id, Object.assign({}, cfg, cambios)); };
        caja.appendChild(campo(t('Sdr_Rx_Frecuencia'), 'number', cfg.frecuenciaHz, function (v) { nuevo({ frecuenciaHz: v }); }, { step: '100' }));
        const etModo = document.createElement('label');
        etModo.textContent = t('Sdr_Rx_Modo');
        const selModo = document.createElement('select');
        selModo.className = 'form-select form-select-sm';
        MODOS.forEach(function (m, i) {
            const o = document.createElement('option');
            o.value = String(i);
            o.textContent = t('Sdr_Modo_' + m);
            selModo.appendChild(o);
        });
        selModo.value = String(cfg.modo);
        selModo.addEventListener('change', function () { nuevo({ modo: parseInt(selModo.value, 10), anchoFiltroHz: 0 }); });
        etModo.appendChild(selModo);
        caja.appendChild(etModo);
        caja.appendChild(campo(t('Sdr_Rx_Ancho'), 'number', cfg.anchoFiltroHz, function (v) { nuevo({ anchoFiltroHz: v }); }, { min: '0', step: '50' }));
        caja.appendChild(campo(t('Sdr_Rx_Volumen'), 'number', cfg.volumenDb, function (v) { nuevo({ volumenDb: v }); }, { min: '-40', max: '20' }));
        caja.appendChild(campo(t('Sdr_Rx_Silenciador'), 'checkbox', cfg.silenciadorActivo, function (v) { nuevo({ silenciadorActivo: v }); }));
        caja.appendChild(campo(t('Sdr_Rx_Umbral'), 'number', cfg.umbralSilenciadorDbfs, function (v) { nuevo({ umbralSilenciadorDbfs: v }); }, { min: '-120', max: '0' }));
        caja.appendChild(campo(t('Sdr_Rx_Agc'), 'checkbox', cfg.agcActivo, function (v) { nuevo({ agcActivo: v }); }));
        caja.appendChild(campo(t('Sdr_Rx_Nr'), 'checkbox', cfg.reductorRuido, function (v) { nuevo({ reductorRuido: v }); }));
        caja.appendChild(campo(t('Sdr_Rx_Nb'), 'checkbox', cfg.supresorImpulsos, function (v) { nuevo({ supresorImpulsos: v }); }));
        caja.appendChild(campo(t('Sdr_Rx_Notch'), 'number', cfg.notchHz, function (v) { nuevo({ notchHz: v }); }, { min: '0', max: '20000' }));
        caja.appendChild(campo(t('Sdr_Rx_Escuchar'), 'checkbox', (cfg.destinos & 1) !== 0, function (v) { nuevo({ destinos: v ? (cfg.destinos | 1) : (cfg.destinos & ~1) }); }));
        const grabar = document.createElement('button');
        grabar.type = 'button';
        grabar.className = 'btn btn-sm btn-outline-secondary';
        const grabando = (cfg.destinos & 4) !== 0;
        grabar.textContent = t('Sdr_Rx_GrabarAudio') + (grabando ? ' [REC]' : '');
        grabar.addEventListener('click', async function () {
            const r = await api(grabando ? 'DELETE' : 'POST', '/api/sdr/canales/' + canal.id + '/grabacion-audio');
            if (r.ok) { await cargarEstado(); }
        });
        caja.appendChild(grabar);
        const quitar = document.createElement('button');
        quitar.type = 'button';
        quitar.className = 'btn btn-sm btn-outline-danger';
        quitar.textContent = t('Sdr_Rx_Eliminar');
        quitar.addEventListener('click', async function () {
            const r = await api('DELETE', '/api/sdr/canales/' + canal.id);
            if (r.ok) { mensaje(t('Sdr_Rx_Eliminado'), 'info'); aplicarEstado(r.datos); }
        });
        caja.appendChild(quitar);
        return caja;
    }

    // ------------------------------------------------------------------ audio en el navegador

    function activarAudio() {
        if (!contexto) {
            const Contexto = window.AudioContext || window.webkitAudioContext;
            if (Contexto) { contexto = new Contexto(); }
        }
        if (contexto && contexto.state === 'suspended') { contexto.resume(); }
    }

    function base64ABytes(b64) {
        const bin = atob(b64);
        const bytes = new Uint8Array(bin.length);
        for (let i = 0; i < bin.length; i++) { bytes[i] = bin.charCodeAt(i); }
        return bytes;
    }

    function reproducirAudio(audio) {
        if (!contexto || contexto.state !== 'running') { return; }
        const bytes = typeof audio.pcm16 === 'string' ? base64ABytes(audio.pcm16) : new Uint8Array(audio.pcm16);
        const n = bytes.length >> 1;
        if (n === 0) { return; }
        const buffer = contexto.createBuffer(1, n, audio.tasaHz);
        const datos = buffer.getChannelData(0);
        for (let i = 0; i < n; i++) {
            let v = bytes[2 * i] | (bytes[2 * i + 1] << 8);
            if (v & 0x8000) { v -= 0x10000; }
            datos[i] = v / 32768;
        }
        const fuente = contexto.createBufferSource();
        fuente.buffer = buffer;
        fuente.connect(contexto.destination);
        const ahora = contexto.currentTime;
        if (proximoAudio < ahora + 0.02) { proximoAudio = ahora + 0.05; }
        fuente.start(proximoAudio);
        proximoAudio += buffer.duration;
    }

    // ------------------------------------------------------------------ grabacion, memorias, exploracion, compartir

    async function estimar() {
        const r = await api('GET', '/api/sdr/grabacion/estimacion?formato=' + el('sdr-formato').value);
        if (r.ok) {
            const gb = function (b) { return (b / 1073741824).toFixed(1); };
            el('sdr-grab-estado').textContent = t('Sdr_Grab_Estimacion', gb(r.datos.bytesPorHora), gb(r.datos.bytesLibres), r.datos.alcanzaUnaHora ? t('Sdr_Grab_Alcanza') : t('Sdr_Grab_NoAlcanza'));
        }
    }

    async function grabar() {
        const r = await api('POST', '/api/sdr/grabacion', { formato: el('sdr-formato').value === 'Wav' ? 1 : 0 });
        if (r.ok) { await cargarEstado(); }
    }

    async function detenerGrabacion() {
        const r = await api('DELETE', '/api/sdr/grabacion');
        if (r.ok) {
            if (r.datos) { mensaje(t('Sdr_Grab_Cerrada', r.datos.muestras), 'info'); }
            await cargarEstado();
        }
    }

    async function circular() {
        const r = await api('PUT', '/api/sdr/circular', { segundos: numero('sdr-circular', 0) });
        if (r.ok) { await cargarEstado(); }
    }

    async function guardarUltimo() {
        const r = await api('POST', '/api/sdr/circular/guardar', { segundos: numero('sdr-circular', 30), motivo: 'Manual' });
        if (r.ok) { mensaje(t('Sdr_Circular_Guardado', r.datos.muestras), 'info'); }
    }

    async function cargarMemorias() {
        const r = await api('GET', '/api/sdr/memorias');
        const lista = el('sdr-memorias');
        lista.textContent = '';
        const datos = r.ok ? r.datos : [];
        memoriasCache = datos;
        actualizarPanadapter();
        el('sdr-mem-vacio').hidden = datos.length > 0;
        datos.forEach(function (m) {
            const li = document.createElement('li');
            const texto = document.createElement('span');
            texto.textContent = m.nombre + ' - ' + (m.frecuenciaHz / 1e6).toFixed(4) + ' MHz ' + t('Sdr_Modo_' + MODOS[m.modo]);
            li.appendChild(texto);
            const aplicar = document.createElement('button');
            aplicar.type = 'button';
            aplicar.className = 'btn btn-sm btn-outline-primary';
            aplicar.textContent = t('Sdr_Mem_Aplicar');
            aplicar.addEventListener('click', function () { crearReceptor(m.frecuenciaHz); });
            const borrar = document.createElement('button');
            borrar.type = 'button';
            borrar.className = 'btn btn-sm btn-outline-danger';
            borrar.textContent = t('Sdr_Mem_Borrar');
            borrar.addEventListener('click', async function () { await api('DELETE', '/api/sdr/memorias/' + encodeURIComponent(m.nombre)); cargarMemorias(); });
            li.appendChild(aplicar);
            li.appendChild(borrar);
            lista.appendChild(li);
        });
    }

    async function guardarMemoria() {
        const canal = canalActivo();
        const nombre = el('sdr-mem-nombre').value.trim();
        if (!canal || !nombre) { return; }
        const r = await api('POST', '/api/sdr/memorias', { nombre: nombre, frecuenciaHz: canal.configuracion.frecuenciaHz, modo: canal.configuracion.modo, anchoFiltroHz: canal.configuracion.anchoFiltroHz });
        if (r.ok) { el('sdr-mem-nombre').value = ''; cargarMemorias(); }
    }

    async function exportarMemorias() {
        const r = await api('GET', '/api/sdr/memorias/exportar?formato=csv');
        if (r.ok) {
            const enlace = document.createElement('a');
            enlace.href = URL.createObjectURL(new Blob([r.datos], { type: 'text/csv' }));
            enlace.download = 'memorias-sdr.csv';
            enlace.click();
            URL.revokeObjectURL(enlace.href);
        }
    }

    async function importarMemorias() {
        const r = await api('POST', '/api/sdr/memorias/importar', { texto: el('sdr-mem-importar').value });
        if (r.ok) { mensaje(t('Sdr_Mem_Importadas', r.datos.importadas, r.datos.rechazadas), 'info'); cargarMemorias(); }
    }

    async function explorar() {
        const canal = canalActivo();
        if (!canal) { return; }
        await api('POST', '/api/sdr/exploracion', { canalId: canal.id, desdeHz: numero('sdr-scan-desde', 0), hastaHz: numero('sdr-scan-hasta', 0), pasoHz: numero('sdr-scan-paso', 5000), umbralDbfs: numero('sdr-scan-umbral', -60) });
    }

    async function cargarComparticion() {
        const r = await api('GET', '/api/sdr/compartir');
        if (!r.ok) { return; }
        const aviso = el('sdr-comp-aviso');
        aviso.textContent = r.datos.avisoLegal;
        aviso.hidden = !el('sdr-comp-ampliar').checked;
        const lista = el('sdr-invitaciones');
        lista.textContent = '';
        el('sdr-comp-vacio').hidden = r.datos.invitaciones.length > 0;
        r.datos.invitaciones.forEach(function (i) {
            const li = document.createElement('li');
            const texto = document.createElement('span');
            texto.textContent = i.etiqueta + ' (' + new Date(i.caduca).toLocaleString() + ')';
            const revocar = document.createElement('button');
            revocar.type = 'button';
            revocar.className = 'btn btn-sm btn-outline-danger';
            revocar.textContent = t('Sdr_Comp_Revocar');
            revocar.addEventListener('click', async function () {
                const x = await api('DELETE', '/api/sdr/compartir/invitaciones/' + i.id);
                if (x.ok) { mensaje(t('Sdr_Comp_Revocada', x.datos.cerradas), 'info'); cargarComparticion(); }
            });
            li.appendChild(texto);
            li.appendChild(revocar);
            lista.appendChild(li);
        });
        const sesiones = el('sdr-sesiones');
        sesiones.textContent = '';
        r.datos.sesiones.forEach(function (s) {
            const li = document.createElement('li');
            const texto = document.createElement('span');
            texto.textContent = s.id.substring(0, 8) + (s.bajaTasaDatos ? ' [LOW]' : '');
            const expulsar = document.createElement('button');
            expulsar.type = 'button';
            expulsar.className = 'btn btn-sm btn-outline-danger';
            expulsar.textContent = t('Sdr_Comp_Expulsar');
            expulsar.addEventListener('click', async function () { await api('DELETE', '/api/sdr/compartir/sesiones/' + s.id); cargarComparticion(); });
            li.appendChild(texto);
            li.appendChild(expulsar);
            sesiones.appendChild(li);
        });
    }

    async function crearInvitacion() {
        const r = await api('POST', '/api/sdr/compartir/invitaciones', {
            etiqueta: el('sdr-comp-etiqueta').value || 'Invitado',
            minutos: parseInt(el('sdr-comp-minutos').value, 10) || 60,
            maximoOyentes: parseInt(el('sdr-comp-oyentes').value, 10) || 3,
            ampliacionConfirmada: el('sdr-comp-ampliar').checked
        });
        if (r.ok) {
            el('sdr-comp-token').value = r.datos.token;
            el('sdr-comp-token-caja').hidden = false;
            cargarComparticion();
        }
    }

    async function accionSimple(metodo, url, cuerpo) {
        const r = await api(metodo, url, cuerpo);
        if (r.ok && r.datos && r.datos.conectado !== undefined) { aplicarEstado(r.datos); }
    }

    // ------------------------------------------------------------------ hub

    async function conectarHub() {
        if (typeof signalR === 'undefined') { return; }
        conexionHub = new signalR.HubConnectionBuilder().withUrl('/hubs/sdr').withAutomaticReconnect().build();
        conexionHub.on('Estado', aplicarEstado);
        conexionHub.on('Espectro', alRecibirLinea);
        conexionHub.on('Audio', reproducirAudio);
        conexionHub.on('Aviso', aviso);
        conexionHub.on('Decodificacion', function (canal, texto, frecuencia, snr) { aviso('#' + canal + ' [' + frecuencia + ' Hz, ' + snr + ' dB] ' + texto); });
        try { await conexionHub.start(); } catch (e) { aviso(t('Sdr_ErrorCarga')); }
    }

    function enlazar() {
        el('sdr-tipo').addEventListener('change', visibilidadFuente);
        el('sdr-btn-conectar').addEventListener('click', conectar);
        el('sdr-btn-desconectar').addEventListener('click', desconectar);
        el('sdr-btn-aplicar').addEventListener('click', aplicarAjustes);
        if (typeof SdrPanadapter !== 'undefined') {
            iniciarPanadapter();
        } else {
            el('sdr-espectro').addEventListener('click', alClicEspectro);
            el('sdr-espectro').addEventListener('keydown', alTeclaEspectro);
        }
        el('sdr-btn-nuevo-rx').addEventListener('click', function () { if (estado && estado.conectado) { crearReceptor(estado.frecuenciaCentralHz); } });
        el('sdr-btn-estimar').addEventListener('click', estimar);
        el('sdr-btn-grabar').addEventListener('click', grabar);
        el('sdr-btn-detener-grab').addEventListener('click', detenerGrabacion);
        el('sdr-btn-circular').addEventListener('click', circular);
        el('sdr-btn-guardar-ultimo').addEventListener('click', guardarUltimo);
        el('sdr-btn-pausa').addEventListener('click', function () { accionSimple('POST', '/api/sdr/reproduccion', { accion: 'pausa' }); });
        el('sdr-btn-reanudar').addEventListener('click', function () { accionSimple('POST', '/api/sdr/reproduccion', { accion: 'reanudar' }); });
        el('sdr-btn-saltar').addEventListener('click', function () { accionSimple('POST', '/api/sdr/reproduccion', { accion: 'saltar', posicionS: numero('sdr-posicion', 0) }); });
        el('sdr-btn-mem-guardar').addEventListener('click', guardarMemoria);
        el('sdr-btn-mem-exportar').addEventListener('click', exportarMemorias);
        el('sdr-btn-mem-importar').addEventListener('click', importarMemorias);
        el('sdr-btn-scan').addEventListener('click', explorar);
        el('sdr-btn-scan-parar').addEventListener('click', function () { accionSimple('DELETE', '/api/sdr/exploracion'); });
        el('sdr-btn-comp-crear').addEventListener('click', crearInvitacion);
        el('sdr-comp-ampliar').addEventListener('change', function () { el('sdr-comp-aviso').hidden = !el('sdr-comp-ampliar').checked; });
        // Al cambiar de tema se redibuja con la paleta nueva (sin recargar).
        if (typeof RaTemas !== 'undefined' && RaTemas.alCambiar) { RaTemas.alCambiar(function () { rampa = null; dibujarEspectro(); }); }
    }

    function iniciar() {
        cargarTextos();
        enlazar();
        visibilidadFuente();
        cargarEstado();
        cargarMemorias();
        cargarComparticion();
        conectarHub();
    }

    if (document.readyState === 'loading') { document.addEventListener('DOMContentLoaded', iniciar); } else { iniciar(); }
    return { t: t };
})();
