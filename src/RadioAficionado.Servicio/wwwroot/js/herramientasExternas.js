'use strict';

/**
 * Herramientas externas opcionales: recepcion de satelites con SatDump (preparar, lanzar, sesiones y galeria) y simulador NEC.
 * Todo funciona sin ellas: si no estan configuradas se explica como activarlas. Los parametros del paso pueden llegar por la URL
 * (?satelite=NOAA%2019&aos=...&los=...) desde la lista de pasos de satelite.
 */
const Externas = (function () {
    let estado = null;
    let temporizador = null;
    let sesionVista = null;
    const urlsImagen = [];

    function el(id) { return HX.el(id); }

    function textoEstado(h) {
        if (!h.configurado) { return HX.t('HX_Ext_Estado_NoConfigurado'); }
        if (!h.existe) { return HX.t('HX_Ext_Estado_NoEncontrado'); }
        if (!h.licenciaAceptada) { return HX.t('HX_Ext_Estado_SinLicencia'); }
        if (h.circuitoAbierto) { return HX.t('HX_Ext_Estado_Circuito'); }
        return HX.t('HX_Ext_Estado_Listo');
    }

    function clasesEstado(h) {
        const listo = h.configurado && h.existe && h.licenciaAceptada && !h.circuitoAbierto;
        return 'ra-estado ' + (listo ? 'ra-estado--ok' : 'ra-estado--aviso');
    }

    async function cargar() {
        const r = await HX.api('GET', 'externas/estado');
        el('hx-cargando').hidden = true;
        if (!r.ok) { HX.mensaje(HX.t('HX_ErrorCarga'), 'error'); return; }
        estado = r.datos;
        pintarEstado();
        if (el('hx-sat-satelite').options.length === 0) { llenarCatalogos(); }
        await cargarSesiones();
    }

    function pintarEstado() {
        const s = estado.satdump;
        const n = estado.nec;
        const sat = { configurado: s.configurado, existe: s.existe, licenciaAceptada: s.licenciaAceptada, circuitoAbierto: s.circuitoAbierto };
        const nec = { configurado: n.configurado, existe: n.existe, licenciaAceptada: n.licenciaAceptada, circuitoAbierto: n.circuitoAbierto };
        el('hx-sat-estado').textContent = textoEstado(sat);
        el('hx-sat-estado').className = clasesEstado(sat);
        el('hx-nec-estado').textContent = textoEstado(nec);
        el('hx-nec-estado').className = clasesEstado(nec);
        el('hx-sat-licencia').textContent = s.licencia;
        el('hx-nec-licencia').textContent = n.licencia;
        if (document.activeElement !== el('hx-sat-ruta')) { el('hx-sat-ruta').value = s.ruta || ''; }
        if (document.activeElement !== el('hx-nec-ruta')) { el('hx-nec-ruta').value = n.ruta || ''; }
        el('hx-sat-acepto').checked = s.licenciaAceptada;
        el('hx-nec-acepto').checked = n.licenciaAceptada;
        el('hx-sat-reactivar').hidden = !s.circuitoAbierto;
        el('hx-nec-reactivar').hidden = !n.circuitoAbierto;
        const listoSat = s.configurado && s.existe && s.licenciaAceptada && !s.circuitoAbierto;
        el('hx-sat-lanzar').disabled = !listoSat || s.enCurso;
        el('hx-nec-simular').disabled = !(n.configurado && n.existe && n.licenciaAceptada && !n.circuitoAbierto);
    }

    function llenarCatalogos() {
        const sats = el('hx-sat-satelite');
        estado.satelites.forEach(function (s) { sats.appendChild(HX.nodo('option', { value: s.nombre }, s.nombre)); });
        const perfiles = el('hx-sat-perfil');
        perfiles.appendChild(HX.nodo('option', { value: '' }, HX.t('HX_Ext_Sat_PerfilAuto')));
        estado.perfiles.forEach(function (p) { perfiles.appendChild(HX.nodo('option', { value: p.id }, p.id)); });
        const url = new URLSearchParams(window.location.search);
        const pedido = url.get('satelite');
        if (pedido) {
            sats.value = pedido;
            window.__hxAos = url.get('aos');
            window.__hxLos = url.get('los');
        }
    }

    function cuerpoRecepcion() {
        return {
            satelite: el('hx-sat-satelite').value,
            perfil: el('hx-sat-perfil').value || null,
            aos: window.__hxAos || null,
            los: window.__hxLos || null
        };
    }

    async function guardarSat() {
        const r = await HX.api('PUT', 'externas/satdump', { ruta: el('hx-sat-ruta').value.trim(), licenciaAceptada: el('hx-sat-acepto').checked });
        if (!r.ok) { HX.mensaje(HX.codigo(r.datos && r.datos.codigoMensaje), 'error'); return; }
        HX.mensaje(HX.t('HX_Ext_Guardado'), 'ok');
        cargar();
    }

    async function guardarNec() {
        const r = await HX.api('PUT', 'externas/nec', { ruta: el('hx-nec-ruta').value.trim(), licenciaAceptada: el('hx-nec-acepto').checked });
        if (!r.ok) { HX.mensaje(HX.codigo(r.datos && r.datos.codigoMensaje), 'error'); return; }
        HX.mensaje(HX.t('HX_Ext_Guardado'), 'ok');
        cargar();
    }

    async function reactivar(ruta) {
        await HX.api('POST', ruta);
        HX.mensaje(HX.t('HX_Ext_Reactivada'), 'ok');
        cargar();
    }

    async function limpiar() {
        const r = await HX.api('POST', 'externas/satdump/limpiar');
        if (r.ok) { HX.mensaje(HX.t('HX_Ext_Sat_Limpiadas', r.datos.borradas), 'ok'); }
    }

    async function preparar() {
        const r = await HX.api('POST', 'externas/satdump/preparar', cuerpoRecepcion());
        if (!r.ok) { HX.mensaje(HX.codigo(r.datos && r.datos.codigoMensaje), 'error'); return; }
        const p = r.datos;
        const filas = el('hx-sat-plan-filas');
        HX.vaciar(filas);
        [
            ['HX_Ext_Sat_Satelite', p.satelite],
            ['HX_Ext_Sat_Perfil', p.perfilId],
            ['HX_Ext_Sat_Frecuencia', HX.numero(p.frecuenciaHz / 1e6, 4) + ' MHz'],
            ['HX_Ext_Sat_Duracion', p.duracionSegundos],
            ['HX_Ext_Sat_Pipeline', p.pipeline]
        ].forEach(function (f) {
            filas.appendChild(HX.nodo('tr', null, [HX.nodo('th', { scope: 'row' }, HX.t(f[0])), HX.nodo('td', null, f[1])]));
        });
        el('hx-sat-argumentos').textContent = p.argumentos.join(' ');
        el('hx-sat-plan').hidden = false;
    }

    async function lanzar() {
        const r = await HX.api('POST', 'externas/satdump/lanzar', cuerpoRecepcion());
        if (!r.ok) { HX.mensaje(HX.codigo(r.datos && r.datos.codigoMensaje), 'error'); return; }
        sesionVista = r.datos.id;
        await cargar();
    }

    async function cancelar(id) {
        await HX.api('POST', 'externas/satdump/sesiones/' + id + '/cancelar');
        cargarSesiones();
    }

    async function cargarSesiones() {
        const r = await HX.api('GET', 'externas/satdump/sesiones');
        const lista = r.ok && Array.isArray(r.datos) ? r.datos : [];
        const ul = el('hx-sat-sesiones');
        HX.vaciar(ul);
        el('hx-sat-vacio').hidden = lista.length > 0;
        let enCurso = false;
        lista.forEach(function (s) {
            if (s.estado === 'EnCurso') { enCurso = true; }
            const ver = HX.nodo('button', { type: 'button', clase: 'btn btn-sm btn-outline-light' }, HX.t('HX_Ext_Sat_Galeria'));
            ver.addEventListener('click', function () { sesionVista = s.id; mostrarDetalle(s); });
            const fila = [HX.nodo('span', null, s.satelite + ' - ' + s.perfil + ' - ' + HX.t('HX_Ext_Sat_Estado_' + s.estado) + ' '), ver];
            if (s.estado === 'EnCurso') {
                const c = HX.nodo('button', { type: 'button', clase: 'btn btn-sm btn-outline-light' }, HX.t('HX_Ext_Sat_Cancelar'));
                c.addEventListener('click', function () { cancelar(s.id); });
                fila.push(HX.nodo('span', null, ' '), c);
            }
            ul.appendChild(HX.nodo('li', null, fila));
        });
        const actual = lista.find(function (s) { return s.id === sesionVista; }) || null;
        if (actual) { mostrarDetalle(actual); }
        if (temporizador) { clearTimeout(temporizador); temporizador = null; }
        if (enCurso) { temporizador = setTimeout(cargarSesiones, 5000); }
        if (estado) { el('hx-sat-lanzar').disabled = enCurso || !(estado.satdump.configurado && estado.satdump.existe && estado.satdump.licenciaAceptada && !estado.satdump.circuitoAbierto); }
    }

    async function mostrarDetalle(s) {
        el('hx-sat-detalle').hidden = false;
        el('hx-sat-salida').textContent = s.salida || '';
        const galeria = el('hx-sat-galeria');
        HX.vaciar(galeria);
        urlsImagen.splice(0).forEach(function (u) { URL.revokeObjectURL(u); });
        el('hx-sat-sin-imagenes').hidden = s.imagenes.length > 0;
        for (const ruta of s.imagenes.slice(0, 40)) {
            const url = await HX.imagen('externas/satdump/sesiones/' + s.id + '/imagen?ruta=' + encodeURIComponent(ruta));
            if (url) {
                urlsImagen.push(url);
                galeria.appendChild(HX.nodo('img', { src: url, alt: ruta, loading: 'lazy', clase: 'hx-miniatura' }));
            }
        }
    }

    async function simular() {
        el('hx-nec-error').hidden = true;
        el('hx-nec-resultado').hidden = true;
        el('hx-nec-progreso').hidden = false;
        el('hx-nec-simular').disabled = true;
        const r = await HX.api('POST', 'externas/nec/simular', {
            tipo: el('hx-nec-tipo').value,
            frecuenciaMhz: HX.leerNumero(el('hx-nec-frecuencia').value) || 0,
            alturaMetros: HX.leerNumero(el('hx-nec-altura').value) || 0,
            radioHiloMm: HX.leerNumero(el('hx-nec-radio').value) || 0,
            elementos: parseInt(el('hx-nec-elementos').value, 10) || 3
        });
        el('hx-nec-progreso').hidden = true;
        el('hx-nec-simular').disabled = false;
        if (!r.ok) {
            const e = el('hx-nec-error');
            e.textContent = HX.codigo(r.datos && r.datos.codigoMensaje) + (r.datos && r.datos.salida ? ' ' + r.datos.salida : '');
            e.hidden = false;
            return;
        }
        const filas = el('hx-nec-filas');
        HX.vaciar(filas);
        [
            ['HX_Ext_Nec_Resistencia', r.datos.resistenciaOhm, ' ohm'],
            ['HX_Ext_Nec_Reactancia', r.datos.reactanciaOhm, ' ohm'],
            ['HX_Ext_Nec_Ganancia', r.datos.gananciaDbi, ' dB'],
            ['HX_Ext_Nec_Roe50', r.datos.roe50, '']
        ].forEach(function (f) {
            filas.appendChild(HX.nodo('tr', null, [HX.nodo('th', { scope: 'row' }, HX.t(f[0])), HX.nodo('td', null, f[1] === null ? '' : HX.numero(f[1], 2) + f[2])]));
        });
        el('hx-nec-resultado').hidden = false;
    }

    function iniciar() {
        el('hx-sat-guardar').addEventListener('click', guardarSat);
        el('hx-nec-guardar').addEventListener('click', guardarNec);
        el('hx-sat-reactivar').addEventListener('click', function () { reactivar('externas/satdump/reactivar'); });
        el('hx-nec-reactivar').addEventListener('click', function () { reactivar('externas/nec/reactivar'); });
        el('hx-sat-limpiar').addEventListener('click', limpiar);
        el('hx-sat-preparar').addEventListener('click', preparar);
        el('hx-sat-lanzar').addEventListener('click', lanzar);
        el('hx-nec-simular').addEventListener('click', simular);
        cargar();
    }

    document.addEventListener('DOMContentLoaded', iniciar);
    return { iniciar: iniciar };
})();
