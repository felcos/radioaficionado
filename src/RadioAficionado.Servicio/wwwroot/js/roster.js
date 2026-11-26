'use strict';

/**
 * Roster: lista de llamadas en vivo con etiquetas de necesidad, filtros, presets, avisos y responder.
 * Recibe las estaciones por SignalR (HubRoster) y se mantiene al dia sin recargar.
 */
const Roster = (function () {
    const estaciones = new Map();
    let ajustes = { caducidadMin: 15 };
    let presets = [];
    let silenciado = false;
    let orden = { campo: 'necesidad', ascendente: false };
    let pintadoPendiente = false;
    let totalIndice = 0;
    let entidadPropia = null;

    function el(id) { return document.getElementById(id); }

    function filtros() {
        return {
            soloCq: el('int-f-solo-cq').checked,
            soloNecesarias: el('int-f-solo-necesarias').checked,
            soloDx: el('int-f-solo-dx').checked,
            banda: el('int-f-banda').value,
            modificador: el('int-f-modificador').value
        };
    }

    function pasaFiltros(e, f) {
        if (f.soloCq && !e.esCq) { return false; }
        if (f.soloNecesarias && !e.esNecesaria) { return false; }
        if (f.soloDx && (!e.prefijoEntidad || e.prefijoEntidad === entidadPropia)) { return false; }
        if (f.banda && e.banda !== f.banda) { return false; }
        if (f.modificador && e.modificadorCq !== f.modificador) { return false; }
        return true;
    }

    function claveOrden(e) {
        switch (orden.campo) {
            case 'indicativo': return e.indicativo;
            case 'entidad': return e.entidad || '';
            case 'distancia': return e.distanciaKm === null ? -1 : e.distanciaKm;
            case 'snr': return e.snr;
            case 'edad': return e.edadSegundos;
            default: return (e.esNecesaria ? 0 : 1) * 1000000 + e.edadSegundos;
        }
    }

    function ordenar(lista) {
        if (orden.campo === 'necesidad') {
            lista.sort(function (x, y) {
                if (x.esNecesaria !== y.esNecesaria) { return x.esNecesaria ? -1 : 1; }
                return x.edadSegundos - y.edadSegundos;
            });
            return;
        }
        const dir = orden.ascendente ? 1 : -1;
        lista.sort(function (x, y) {
            const a = claveOrden(x);
            const b = claveOrden(y);
            return a < b ? -dir : (a > b ? dir : 0);
        });
    }

    function etiquetasDe(e) {
        const partes = [];
        if (e.esCq) {
            let textoCq = IntComun.t('Int_Cq_Cq');
            if (e.modificadorCq === 'Region') { textoCq = IntComun.t('Int_Cq_Region', e.regionCq || ''); }
            else if (e.modificadorCq && e.modificadorCq !== 'Ninguno') { textoCq = IntComun.t('Int_Cq_' + e.modificadorCq); }
            partes.push('<span class="ra-nec ra-nec--cq"><span class="ra-nec-icono" aria-hidden="true">&#9990;</span> ' + IntComun.escapar(textoCq) + '</span>');
        }
        e.categorias.forEach(function (c) {
            if (c === 'YaConfirmado' && !e.confirmacionDisponible) { return; }
            partes.push(IntComun.etiqueta(c));
        });
        if (e.entidadDesconocida) {
            partes.push('<span class="ra-nec ra-nec--desconocida"><span class="ra-nec-icono" aria-hidden="true">?</span> ' + IntComun.escapar(IntComun.t('Int_Cat_EntidadDesconocida')) + '</span>');
        }
        if (e.zonaCq !== null && !e.zonaSegura && !e.entidadDesconocida) {
            partes.push('<span class="ra-nec ra-nec--desconocida"><span class="ra-nec-icono" aria-hidden="true">?</span> ' + IntComun.escapar(IntComun.t('Int_Cat_ZonaNoSegura')) + '</span>');
        }
        if (e.resaltada) {
            partes.push('<span class="ra-nec ra-nec--resaltada"><span class="ra-nec-icono" aria-hidden="true">&#9873;</span> ' + IntComun.escapar(IntComun.t('Int_Cat_Resaltada')) + '</span>');
        }
        return partes.join(' ');
    }

    function filaHtml(e) {
        const distancia = e.distanciaKm === null ? '—' : IntComun.t('Int_Km', Math.round(e.distanciaKm)) + ' / ' + Math.round(e.rumboGrados) + '°';
        const bandaModo = [e.banda, e.modo].filter(Boolean).join(' / ') || '—';
        return '<tr class="' + (e.esNecesaria ? 'int-fila-necesaria' : '') + (e.resaltada ? ' int-fila-resaltada' : '') + '" data-clave="' + IntComun.escapar(e.clave) + '">' +
            '<th scope="row" class="dato-radio">' + IntComun.escapar(e.indicativo) + '</th>' +
            '<td>' + IntComun.escapar(e.entidad || '—') + '</td>' +
            '<td class="dato-radio">' + IntComun.escapar(e.cuadricula || '—') + '</td>' +
            '<td>' + IntComun.escapar(distancia) + '</td>' +
            '<td>' + IntComun.escapar(e.snr) + '</td>' +
            '<td>' + IntComun.escapar(bandaModo) + '</td>' +
            '<td>' + IntComun.escapar(IntComun.edad(e.edadSegundos)) + '</td>' +
            '<td class="int-etiquetas">' + etiquetasDe(e) + '</td>' +
            '<td><button type="button" class="btn btn-sm btn-outline-light" data-int-responder="' + IntComun.escapar(e.clave) + '">' + IntComun.escapar(IntComun.t('Int_Btn_Responder')) + '</button></td>' +
            '</tr>';
    }

    function pintar() {
        pintadoPendiente = false;
        const f = filtros();
        const todas = Array.from(estaciones.values());
        const visibles = todas.filter(function (e) { return pasaFiltros(e, f); });
        ordenar(visibles);

        const vacio = el('int-estado-vacio');
        const sinFiltro = el('int-estado-sinfiltro');
        const tabla = el('int-tabla-roster');
        vacio.hidden = todas.length !== 0;
        sinFiltro.hidden = !(todas.length > 0 && visibles.length === 0);
        tabla.hidden = visibles.length === 0;
        el('int-total').textContent = IntComun.t('Int_Roster_Total', visibles.length, todas.length);
        el('int-roster-cuerpo').innerHTML = visibles.slice(0, 500).map(filaHtml).join('');
    }

    function programarPintado() {
        if (pintadoPendiente) { return; }
        pintadoPendiente = true;
        window.requestAnimationFrame(pintar);
    }

    function normalizar(e) {
        e.categorias = e.categorias || [];
        return e;
    }

    function alActualizar(dto, esNueva) {
        estaciones.set(dto.clave, normalizar(dto));
        programarPintado();
    }

    function alCaducar(claves) {
        claves.forEach(function (c) { estaciones.delete(c); });
        programarPintado();
    }

    function alLimpiar(motivo) {
        estaciones.clear();
        IntComun.mostrarMensaje('int-mensaje', IntComun.t('Int_Roster_Limpiado', motivo), 'info');
        programarPintado();
    }

    function alAvisar(aviso) {
        if (silenciado) { return; }
        const lista = aviso.categorias.map(function (c) { return IntComun.t('Int_Cat_' + c); }).join(', ');
        const texto = IntComun.t('Int_Aviso_Texto', aviso.indicativo, aviso.banda || '?', lista);
        const anuncio = el('int-anuncios');
        if (anuncio) { anuncio.textContent = texto; }
        IntComun.mostrarMensaje('int-aviso', texto, 'correcto');
        if (aviso.sonido) { IntComun.pitar(); }
    }

    function envejecer() {
        const maximo = ajustes.caducidadMin * 60;
        const ahora = Date.now();
        let cambio = false;
        estaciones.forEach(function (e, clave) {
            const edad = Math.max(0, Math.round((ahora - new Date(e.ultimaVez).getTime()) / 1000));
            e.edadSegundos = edad;
            if (edad > maximo) { estaciones.delete(clave); cambio = true; }
        });
        if (cambio || estaciones.size > 0) { programarPintado(); }
    }

    function cargar() {
        el('int-estado-carga').hidden = false;
        el('int-estado-error').hidden = true;
        return IntComun.pedir('/api/roster').then(function (r) {
            el('int-estado-carga').hidden = true;
            if (!r.ok) {
                el('int-estado-error-texto').textContent = IntComun.t('Int_ErrorCarga', IntComun.mensajeDe(r));
                el('int-estado-error').hidden = false;
                return;
            }
            estaciones.clear();
            r.datos.estaciones.forEach(function (e) { estaciones.set(e.clave, normalizar(e)); });
            ajustes.caducidadMin = r.datos.ajustes.caducidadMin;
            totalIndice = r.datos.contactosEnIndice;
            entidadPropia = r.datos.entidadPropia || null;
            el('int-aviso-localizador').hidden = r.datos.tienePosicionPropia;
            el('int-aviso-confirmacion').hidden = r.datos.confirmacionDisponible;
            pintar();
        }).catch(function (err) {
            el('int-estado-carga').hidden = true;
            el('int-estado-error-texto').textContent = IntComun.t('Int_ErrorCarga', String(err));
            el('int-estado-error').hidden = false;
        });
    }

    function cargarPresets() {
        return IntComun.pedir('/api/roster/presets').then(function (r) {
            presets = r.ok && Array.isArray(r.datos) ? r.datos : [];
            const sel = el('int-f-preset');
            sel.innerHTML = '<option value="">' + IntComun.escapar(IntComun.t('Int_Preset_Ninguno')) + '</option>' +
                presets.map(function (p) { return '<option value="' + IntComun.escapar(p.nombre) + '">' + IntComun.escapar(p.nombre) + '</option>'; }).join('');
        });
    }

    function aplicarPreset(nombre) {
        const p = presets.find(function (x) { return x.nombre === nombre; });
        if (!p) { return; }
        el('int-f-solo-cq').checked = !!p.soloCq;
        el('int-f-solo-necesarias').checked = !!p.soloNecesarias;
        el('int-f-solo-dx').checked = !!p.soloDx;
        el('int-f-banda').value = p.banda || '';
        el('int-f-modificador').value = p.modificador || '';
        programarPintado();
    }

    function guardarPreset() {
        const nombre = (el('int-f-preset-nombre').value || '').trim();
        if (!nombre) { el('int-f-preset-nombre').focus(); return; }
        const f = filtros();
        IntComun.pedir('/api/roster/presets', 'POST', {
            nombre: nombre, soloCq: f.soloCq, soloNecesarias: f.soloNecesarias, soloDx: f.soloDx, banda: f.banda, modificador: f.modificador
        }).then(function (r) {
            if (!r.ok) { IntComun.mostrarMensaje('int-mensaje', IntComun.t('Int_Error', IntComun.mensajeDe(r)), 'error'); return; }
            el('int-f-preset-nombre').value = '';
            IntComun.mostrarMensaje('int-mensaje', IntComun.t('Int_Preset_Guardado', nombre), 'correcto');
            cargarPresets().then(function () { el('int-f-preset').value = nombre; });
        });
    }

    function borrarPreset() {
        const nombre = el('int-f-preset').value;
        if (!nombre) { return; }
        IntComun.pedir('/api/roster/presets/' + encodeURIComponent(nombre), 'DELETE').then(function (r) {
            if (!r.ok) { IntComun.mostrarMensaje('int-mensaje', IntComun.t('Int_Error', IntComun.mensajeDe(r)), 'error'); return; }
            IntComun.mostrarMensaje('int-mensaje', IntComun.t('Int_Preset_Borrado', nombre), 'info');
            cargarPresets();
        });
    }

    function responder(clave) {
        const e = estaciones.get(clave);
        IntComun.pedir('/api/roster/responder', 'POST', { clave: clave }).then(function (r) {
            if (!r.ok) { IntComun.mostrarMensaje('int-mensaje', IntComun.t('Int_Responder_Error', IntComun.mensajeDe(r)), 'error'); return; }
            const via = r.datos && r.datos.via === 'udp' ? 'Int_Responder_Udp' : 'Int_Responder_Local';
            IntComun.mostrarMensaje('int-mensaje', IntComun.t(via, e ? e.indicativo : ''), 'correcto');
        });
    }

    function actualizarBotonSilencio() {
        const b = el('int-btn-silenciar');
        b.textContent = silenciado ? IntComun.t('Int_Alertas_Activar') : IntComun.t('Int_Alertas_Silenciar');
        b.setAttribute('aria-pressed', silenciado ? 'true' : 'false');
        if (silenciado) { IntComun.mostrarMensaje('int-aviso', IntComun.t('Int_Alertas_Silenciadas'), 'info'); }
        else { IntComun.mostrarMensaje('int-aviso', '', 'info'); }
    }

    function init() {
        ['int-f-solo-cq', 'int-f-solo-necesarias', 'int-f-solo-dx', 'int-f-banda', 'int-f-modificador'].forEach(function (id) {
            el(id).addEventListener('change', programarPintado);
        });
        el('int-f-preset').addEventListener('change', function (ev) { aplicarPreset(ev.target.value); });
        el('int-btn-preset-guardar').addEventListener('click', guardarPreset);
        el('int-btn-preset-borrar').addEventListener('click', borrarPreset);
        el('int-btn-limpiar').addEventListener('click', function () {
            IntComun.pedir('/api/roster/limpiar', 'POST');
        });
        el('int-btn-silenciar').addEventListener('click', function () {
            silenciado = !silenciado;
            try { window.localStorage.setItem('int-roster-silenciado', silenciado ? '1' : '0'); } catch (e) { /* sin almacenamiento */ }
            actualizarBotonSilencio();
        });
        el('int-estado-reintentar').addEventListener('click', cargar);
        el('int-roster-cuerpo').addEventListener('click', function (ev) {
            const boton = ev.target.closest('[data-int-responder]');
            if (boton) { responder(boton.getAttribute('data-int-responder')); }
        });
        document.querySelectorAll('#int-tabla-roster th[data-orden]').forEach(function (th) {
            th.addEventListener('click', function () {
                const campo = th.getAttribute('data-orden');
                orden = { campo: campo, ascendente: orden.campo === campo ? !orden.ascendente : true };
                programarPintado();
            });
        });
        try { silenciado = window.localStorage.getItem('int-roster-silenciado') === '1'; } catch (e) { silenciado = false; }
        actualizarBotonSilencio();

        IntComun.conectarHub('/hubs/roster', {
            EstacionActualizada: alActualizar,
            EstacionesCaducadas: alCaducar,
            RosterLimpiado: alLimpiar,
            AvisoNecesidad: alAvisar
        }, function (estado, recargar) {
            IntComun.pintarConexion('int-conexion', estado);
            if (recargar) { cargar(); }
        });

        cargarPresets();
        cargar();
        window.setInterval(envejecer, 5000);
    }

    return { init: init };
})();

document.addEventListener('DOMContentLoaded', Roster.init);
