'use strict';

/**
 * Servicios en linea: estado y transparencia, credenciales, indicativos, concursos, spots, premios, alertas y paquete sin conexion.
 * Los textos salen del diccionario i18n de la pagina (sl-textos); los colores, de los tokens del tema (--tema-*).
 * Nunca se escribe HTML con datos de terceros: todo se construye con textContent. Las operaciones que cambian estado llevan
 * la cabecera X-Panel-Confirmaciones que exige la API local.
 */
const ServiciosLinea = (function () {
    const API = '/api/servicios-linea';
    let textos = {};
    let cfg = null;
    let radio = null;
    let temporizadorSpots = null;
    const FUENTES = ['Qrz', 'HamQth', 'Calendario', 'Pota', 'Sota', 'Push', 'Webhook'];
    const TIPOS_ALERTA = ['DxccNueva', 'Banda', 'Modo', 'Indicativo', 'BandaYModo', 'ActivacionPota', 'ActivacionSota', 'IslaNueva', 'PrefijoNuevo', 'ConcursoProximo'];
    const CAMPOS = ['nombre', 'localidad', 'pais', 'cuadricula', 'zonaCq', 'zonaItu', 'isla', 'estado', 'gestorQsl'];

    function el(id) { return document.getElementById(id); }

    function cargarTextos() {
        const nodo = el('sl-textos');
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

    function h(etiqueta, atributos, hijos) {
        const nodo = document.createElement(etiqueta);
        Object.keys(atributos || {}).forEach(function (k) {
            if (k === 'texto') { nodo.textContent = atributos[k]; } else { nodo.setAttribute(k, atributos[k]); }
        });
        (hijos || []).forEach(function (c) { nodo.appendChild(typeof c === 'string' ? document.createTextNode(c) : c); });
        return nodo;
    }

    function vaciar(nodo) { while (nodo.firstChild) { nodo.removeChild(nodo.firstChild); } }

    /** true si la direccion es https (solo se enlazan direcciones https de terceros). */
    function esHttps(url) {
        try { return new URL(url).protocol === 'https:'; } catch (e) { return false; }
    }

    function fechaUtc(iso) { return iso ? new Date(iso).toISOString().replace('T', ' ').slice(0, 16) + 'Z' : t('SL_Srv_Nunca'); }

    function fechaLocal(iso) { return new Date(iso).toLocaleString(document.documentElement.lang || undefined); }

    function mensaje(texto, tipo) {
        const nodo = el('sl-mensaje');
        nodo.className = 'ra-estado sl-mensaje ra-estado--' + (tipo || 'info');
        nodo.textContent = texto;
        nodo.hidden = !texto;
    }

    function textoError(estado, cuerpo) {
        const cod = cuerpo && cuerpo.codigo ? cuerpo.codigo : null;
        if (cod && Object.prototype.hasOwnProperty.call(textos, 'SL_Err_' + cod)) { return t('SL_Err_' + cod); }
        if (cuerpo && cuerpo.extra && Object.prototype.hasOwnProperty.call(textos, 'SL_Err_' + cuerpo.extra)) { return t('SL_Err_' + cuerpo.extra); }
        if (Object.prototype.hasOwnProperty.call(textos, 'SL_Err_' + estado)) { return t('SL_Err_' + estado); }
        return t('SL_Err_Generico');
    }

    /** Llama a la API; devuelve { ok, estado, cuerpo }. Nunca lanza: los errores se traducen a texto. */
    async function api(ruta, metodo, cuerpo) {
        const cabeceras = { 'Accept': 'application/json' };
        const opciones = { method: metodo || 'GET', headers: cabeceras };
        if (opciones.method !== 'GET') { cabeceras['X-Panel-Confirmaciones'] = '1'; }
        if (cuerpo !== undefined) { cabeceras['Content-Type'] = 'application/json'; opciones.body = JSON.stringify(cuerpo); }
        try {
            const r = await fetch(API + ruta, opciones);
            let datos = null;
            try { datos = await r.json(); } catch (e) { datos = null; }
            return { ok: r.ok, estado: r.status, cuerpo: datos };
        } catch (e) {
            return { ok: false, estado: 0, cuerpo: null };
        }
    }

    function informar(r, textoOk) {
        if (r.ok) { mensaje(textoOk || '', 'ok'); return true; }
        mensaje(r.estado === 0 ? t('SL_Sin_Conexion') : textoError(r.estado, r.cuerpo), 'error');
        return false;
    }

    // ---- Pestanas ----
    function mostrarPanel(id) {
        document.querySelectorAll('.sl-pestana').forEach(function (b) { b.setAttribute('aria-selected', b.dataset.panel === id ? 'true' : 'false'); });
        document.querySelectorAll('.sl-panel').forEach(function (p) { p.hidden = p.id !== id; });
        pararSpots();
        if (id === 'sl-p-servicios') { cargarServicios(); }
        if (id === 'sl-p-indicativos') { cargarHistorial(); cargarEnriquecimiento(); }
        if (id === 'sl-p-concursos') { cargarCalendario(); }
        if (id === 'sl-p-spots') { cargarSpots(); cargarFiltros(); iniciarSpots(); }
        if (id === 'sl-p-premios') { cargarPremios(); }
        if (id === 'sl-p-alertas') { cargarAlertas(); }
        if (id === 'sl-p-paquete') { cargarPaquete(); }
    }

    // ---- Servicios, estado y transparencia ----
    function insignia(texto, clase) { return h('span', { class: 'sl-insignia sl-insignia--' + clase, texto: texto }); }

    async function cargarServicios() {
        const [re, rc] = await Promise.all([api('/estado'), api('/configuracion')]);
        el('sl-cargando').hidden = true;
        if (!re.ok || !rc.ok) { mensaje(re.estado === 0 ? t('SL_Sin_Conexion') : t('SL_Error_Carga'), 'error'); return; }
        cfg = rc.cuerpo;
        pintarConfiguracion();
        const cont = el('sl-servicios');
        vaciar(cont);
        re.cuerpo.fuentes.forEach(function (f) { cont.appendChild(tarjetaFuente(f)); });
    }

    function tarjetaFuente(f) {
        const idBase = 'sl-f-' + f.fuente;
        const activa = h('input', { type: 'checkbox', id: idBase + '-activa' });
        activa.checked = !!f.activa;
        activa.addEventListener('change', async function () {
            const nueva = JSON.parse(JSON.stringify(cfg));
            nueva.fuentes = nueva.fuentes || {};
            nueva.fuentes[f.fuente] = nueva.fuentes[f.fuente] || { activa: false, topeDiario: 0 };
            nueva.fuentes[f.fuente].activa = activa.checked;
            const r = await api('/configuracion', 'PUT', nueva);
            if (informar(r)) { cfg = r.cuerpo.configuracion; cargarServicios(); }
        });
        const cab = h('div', { class: 'sl-fuente-cab' }, [
            h('h4', { texto: t('SL_Fuente_' + f.fuente) }),
            h('label', { class: 'sl-casilla', for: idBase + '-activa' }, [activa, h('span', { texto: t('SL_Srv_Activa') })])
        ]);
        const estado = h('div', { class: 'sl-insignias' }, [
            insignia(f.requiereCuenta ? t('SL_Srv_RequiereCuenta') : t('SL_Srv_SinCuenta'), 'neutra'),
            f.requiereCuenta ? insignia(f.tieneCredenciales ? t('SL_Srv_Credenciales_Si') : t('SL_Srv_Credenciales_No'), f.tieneCredenciales ? 'ok' : 'aviso') : document.createTextNode('')
        ]);
        const datos = h('dl', { class: 'sl-datos' }, [
            h('dt', { texto: t('SL_Srv_UltimoExito') }), h('dd', { texto: fechaUtc(f.ultimoExito) }),
            h('dt', { texto: t('SL_Srv_UltimoError') }), h('dd', { texto: f.ultimoError ? fechaUtc(f.ultimoError) + (f.mensajeError ? ' - ' + f.mensajeError : '') : t('SL_Srv_Nunca') }),
            h('dt', { texto: t('SL_Srv_UsoHoy') }), h('dd', { texto: f.peticionesHoy + ' / ' + f.topeDiario }),
            h('dt', { texto: t('SL_Srv_Sale') }), h('dd', { texto: f.categoriasEnviadas.map(function (c) { return t('SL_Cat_' + c); }).join(', ') })
        ]);
        const tarjeta = h('article', { class: 'sl-fuente', 'aria-labelledby': idBase + '-activa' }, [cab, estado, datos]);
        if (f.pausada) { tarjeta.appendChild(h('p', { class: 'ra-estado ra-estado--aviso', texto: '⚠ ' + t('SL_Srv_Pausada') })); }
        if (f.formatoNoReconocido) { tarjeta.appendChild(h('p', { class: 'ra-estado ra-estado--aviso', texto: '⚠ ' + t('SL_Srv_Formato') })); }
        if (f.relojDesfasado) { tarjeta.appendChild(h('p', { class: 'ra-estado ra-estado--aviso', texto: '⚠ ' + t('SL_Srv_Reloj', f.desfaseSegundos) })); }
        if (f.requiereCuenta) { tarjeta.appendChild(formularioCredenciales(f, idBase)); }
        const probar = h('button', { type: 'button', class: 'btn btn-sm btn-outline-light', texto: t('SL_Srv_Probar') });
        probar.addEventListener('click', async function () {
            const r = await api('/probar/' + f.fuente, 'POST');
            if (!r.ok) { informar(r); return; }
            if (r.cuerpo.resultado === 'Ok') { mensaje(t('SL_Srv_ProbarOk', r.cuerpo.elementos || 'ok'), 'ok'); } else { mensaje(t('SL_Srv_ProbarFallo', r.cuerpo.mensaje || r.cuerpo.resultado), 'error'); }
            cargarServicios();
        });
        tarjeta.appendChild(h('div', { class: 'sl-botones' }, [probar]));
        return tarjeta;
    }

    function formularioCredenciales(f, idBase) {
        const esWebhook = f.fuente === 'Webhook';
        const usuario = h('input', { type: 'text', id: idBase + '-usuario', class: 'form-control form-control-sm', autocomplete: 'off', maxlength: '40' });
        const secreto = h('input', { type: esWebhook ? 'url' : 'password', id: idBase + '-secreto', class: 'form-control form-control-sm', autocomplete: 'new-password', maxlength: '500' });
        const guardar = h('button', { type: 'button', class: 'btn btn-sm btn-primary', texto: t('SL_Srv_Guardar') });
        const borrar = h('button', { type: 'button', class: 'btn btn-sm btn-outline-light', texto: t('SL_Srv_Borrar') });
        if (!esWebhook && cfg) { usuario.value = f.fuente === 'Qrz' ? (cfg.usuarioQrz || '') : (cfg.usuarioHamQth || ''); }
        guardar.addEventListener('click', async function () {
            const r = await api('/credenciales/' + f.fuente, 'PUT', { cuenta: usuario.value, secreto: secreto.value });
            secreto.value = '';
            if (informar(r, t('SL_Srv_Guardadas'))) { cargarServicios(); }
        });
        borrar.addEventListener('click', async function () {
            const r = await api('/credenciales/' + f.fuente, 'DELETE');
            if (informar(r, r.ok ? t('SL_Srv_Borradas', r.cuerpo.cacheBorrada) : '')) { cargarServicios(); }
        });
        const filas = [];
        if (!esWebhook) {
            filas.push(h('label', { for: idBase + '-usuario', texto: t('SL_Srv_Usuario') }), usuario);
        }
        filas.push(h('label', { for: idBase + '-secreto', texto: esWebhook ? t('SL_Srv_Direccion') : t('SL_Srv_Contrasena') }), secreto);
        return h('div', { class: 'sl-formulario' }, filas.concat([h('div', { class: 'sl-botones' }, [guardar, borrar])]));
    }

    function pintarConfiguracion() {
        if (!cfg) { return; }
        el('sl-cfg-sinconexion').checked = !!cfg.modoSinConexion;
        el('sl-cfg-estricto').checked = !!cfg.modoEstrictoCache;
        el('sl-cfg-medida').checked = !!cfg.conexionMedida;
        el('sl-cfg-direccion').checked = !!cfg.guardarDireccionQsl;
        el('sl-cfg-minimo').checked = !!cfg.contenidoMinimo;
        el('sl-cfg-silencio').checked = !!cfg.silencioActivo;
        el('sl-cfg-silencio-de').value = (cfg.silencioInicio || '23:00').slice(0, 5);
        el('sl-cfg-silencio-a').value = (cfg.silencioFin || '07:00').slice(0, 5);
        el('sl-cfg-limite').value = cfg.limitePorHora;
        el('sl-cfg-intervalo').value = cfg.intervaloSpotsSegundos;
        el('sl-cfg-caducidad').value = cfg.caducidadDatosDias;
        el('sl-cfg-urlcal').value = cfg.urlCalendarioAlternativo || '';
    }

    async function guardarConfiguracion(ev) {
        ev.preventDefault();
        const nueva = JSON.parse(JSON.stringify(cfg));
        nueva.modoSinConexion = el('sl-cfg-sinconexion').checked;
        nueva.modoEstrictoCache = el('sl-cfg-estricto').checked;
        nueva.conexionMedida = el('sl-cfg-medida').checked;
        nueva.guardarDireccionQsl = el('sl-cfg-direccion').checked;
        nueva.contenidoMinimo = el('sl-cfg-minimo').checked;
        nueva.silencioActivo = el('sl-cfg-silencio').checked;
        nueva.silencioInicio = el('sl-cfg-silencio-de').value || '23:00';
        nueva.silencioFin = el('sl-cfg-silencio-a').value || '07:00';
        nueva.limitePorHora = parseInt(el('sl-cfg-limite').value, 10) || 10;
        nueva.intervaloSpotsSegundos = parseInt(el('sl-cfg-intervalo').value, 10) || 60;
        nueva.caducidadDatosDias = parseInt(el('sl-cfg-caducidad').value, 10) || 7;
        nueva.urlCalendarioAlternativo = el('sl-cfg-urlcal').value.trim();
        const r = await api('/configuracion', 'PUT', nueva);
        if (!informar(r)) { return; }
        cfg = r.cuerpo.configuracion;
        pintarConfiguracion();
        mensaje(r.cuerpo.correcciones.length ? t('SL_Cfg_Correcciones', r.cuerpo.correcciones.join(', ')) : t('SL_Cfg_Guardado'), r.cuerpo.correcciones.length ? 'aviso' : 'ok');
    }

    // ---- Indicativos ----
    async function consultarIndicativo(ev) {
        ev.preventDefault();
        const texto = el('sl-ind-texto').value.trim();
        const estado = el('sl-ind-estado');
        const cont = el('sl-ind-resultado');
        vaciar(cont);
        el('sl-ind-borrar').hidden = true;
        if (!texto) { estado.textContent = t('SL_Ind_Vacio'); return; }
        estado.textContent = t('SL_Cargando');
        const r = await api('/indicativo/' + encodeURIComponent(texto));
        if (r.estado === 0) { estado.textContent = t('SL_Sin_Conexion'); return; }
        const c = r.cuerpo || {};
        if (c.estado === 'Invalido') { estado.textContent = t('SL_Ind_Invalido'); return; }
        const partes = [];
        if (c.datos) {
            partes.push(t('SL_Ind_Fuente', c.fuente) + (c.deCache ? ' ' + t('SL_Ind_DeCache') : ''));
            if (c.datos.aproximado) { partes.push(t('SL_Ind_Aproximado')); }
        } else {
            partes.push(t('SL_Ind_NoEncontrado'));
        }
        if (c.motivo && c.motivo !== 'Ninguno') {
            partes.push(t('SL_Ind_Motivo_' + c.motivo, c.reinicioEn ? fechaUtc(c.reinicioEn) : ''));
        }
        (c.avisos || []).forEach(function (a) { if (a !== 'datos_aproximados') { partes.push(t('SL_Ind_Aviso_' + a)); } });
        estado.textContent = partes.join(' ');
        if (!c.datos) { return; }
        const filas = CAMPOS.map(function (campo) {
            const v = campo === 'zonaCq' ? c.datos.zonaCq : campo === 'zonaItu' ? c.datos.zonaItu : c.datos[campo];
            return v === null || v === undefined || v === '' ? null : h('tr', {}, [h('th', { scope: 'row', texto: t('SL_Campo_' + campo) }), h('td', { texto: String(v) })]);
        }).filter(function (x) { return x !== null; });
        cont.appendChild(h('table', { class: 'sl-tabla' }, [h('tbody', {}, filas)]));
        el('sl-ind-borrar').hidden = false;
        cargarHistorial();
    }

    async function borrarDatosCorresponsal() {
        const texto = el('sl-ind-texto').value.trim();
        if (!texto) { return; }
        const r = await api('/indicativo/' + encodeURIComponent(texto) + '/datos', 'DELETE');
        if (informar(r, r.ok ? t('SL_Ind_Borrados', r.cuerpo.borradas) : '')) { vaciar(el('sl-ind-resultado')); el('sl-ind-borrar').hidden = true; }
    }

    async function cargarHistorial() {
        const r = await api('/historial');
        const cont = el('sl-historial');
        vaciar(cont);
        if (!r.ok || !r.cuerpo.length) { cont.appendChild(h('p', { class: 'sl-nota', texto: t('SL_Cfg_HistorialVacio') })); return; }
        cont.appendChild(h('ul', { class: 'sl-lista' }, r.cuerpo.slice(0, 20).map(function (x) { return h('li', { texto: x.indicativo + ' - ' + x.fuente + ' - ' + fechaUtc(x.fecha) }); })));
    }

    async function cargarEnriquecimiento() {
        const r = await api('/enriquecimiento');
        if (!r.ok) { return; }
        const p = r.cuerpo;
        el('sl-enr-estado').textContent = t('SL_Enr_Estado', t('SL_Enr_Estado_' + p.estado), p.procesados, p.total, p.enriquecidos);
    }

    async function controlEnriquecimiento(accion) {
        const r = accion === 'iniciar' ? await api('/enriquecimiento/iniciar', 'POST', { avisoAceptado: el('sl-enr-acepto').checked }) : await api('/enriquecimiento/' + accion, 'POST');
        informar(r);
        cargarEnriquecimiento();
    }

    // ---- Concursos ----
    async function cargarCalendario() {
        const filtro = '?modo=' + encodeURIComponent(el('sl-cal-modo').value.trim()) + '&banda=' + encodeURIComponent(el('sl-cal-banda').value.trim()) + '&soloFavoritos=' + el('sl-cal-favoritos').checked;
        el('sl-cal-exportar').href = API + '/calendario/exportar';
        const r = await api('/calendario' + filtro);
        const estado = el('sl-cal-estado');
        const cont = el('sl-cal-lista');
        vaciar(cont);
        if (!r.ok) { estado.textContent = r.estado === 0 ? t('SL_Sin_Conexion') : t('SL_Error_Carga'); return; }
        const e = r.cuerpo.estado;
        estado.textContent = e.deCopia && e.obtenidoEn ? t('SL_Cal_Copia', fechaUtc(e.obtenidoEn)) + (e.motivo ? ' ' + t('SL_Sin_Conexion') : '') : (r.cuerpo.concursos.length ? '' : t('SL_Cal_Vacio'));
        if (!r.cuerpo.concursos.length) { if (!estado.textContent) { estado.textContent = t('SL_Cal_Vacio'); } return; }
        const favoritos = new Set(r.cuerpo.favoritos);
        const filas = r.cuerpo.concursos.map(function (c) {
            const fav = h('input', { type: 'checkbox', 'aria-label': t('SL_Cal_Favorito') });
            fav.checked = favoritos.has(c.id);
            fav.addEventListener('change', async function () { informar(await api('/calendario/favoritos/' + encodeURIComponent(c.id), 'PUT', { favorito: fav.checked })); });
            const reglas = esHttps(c.urlReglas) ? h('a', { href: c.urlReglas, target: '_blank', rel: 'noopener noreferrer', texto: t('SL_Cal_Reglas') }) : document.createTextNode('');
            return h('tr', {}, [
                h('td', {}, [fav]), h('td', { texto: c.nombre + (c.tipoModoConcurso ? ' (' + t('SL_Cal_ModoConcurso') + ')' : '') }),
                h('td', { texto: fechaUtc(c.inicioUtc) }), h('td', { texto: fechaUtc(c.finUtc) }), h('td', { texto: fechaLocal(c.inicioUtc) }), h('td', {}, [reglas])
            ]);
        });
        cont.appendChild(h('table', { class: 'sl-tabla' }, [
            h('thead', {}, [h('tr', {}, [h('th', { scope: 'col', texto: t('SL_Cal_Favorito') }), h('th', { scope: 'col', texto: t('SL_Cal_Nombre') }), h('th', { scope: 'col', texto: t('SL_Cal_Inicio') }), h('th', { scope: 'col', texto: t('SL_Cal_Fin') }), h('th', { scope: 'col', texto: t('SL_Cal_Local') }), h('th', { scope: 'col', texto: t('SL_Cal_Reglas') })])]),
            h('tbody', {}, filas)
        ]));
    }

    // ---- Spots ----
    function consultaSpots() {
        const origenes = [['cluster', 'Cluster'], ['pota', 'Pota'], ['sota', 'Sota']].filter(function (o) { return el('sl-spt-' + o[0]).checked; }).map(function (o) { return o[1]; });
        const p = new URLSearchParams();
        if (origenes.length && origenes.length < 3) { p.set('origenes', origenes.join(',')); }
        ['banda', 'modo', 'texto'].forEach(function (k) { const v = el('sl-spt-' + k).value.trim(); if (v) { p.set(k, v); } });
        const d = parseInt(el('sl-spt-dist').value, 10);
        if (d > 0) { p.set('distanciaMaxKm', String(d)); }
        if (el('sl-spt-nuevos').checked) { p.set('soloNuevos', 'true'); }
        return p.toString();
    }

    async function cargarSpots() {
        const q = consultaSpots();
        el('sl-spt-exportar').href = API + '/spots/exportar' + (q ? '?' + q : '');
        const r = await api('/spots' + (q ? '?' + q : ''));
        const estado = el('sl-spt-estado');
        const cont = el('sl-spt-lista');
        vaciar(cont);
        if (!r.ok) { estado.textContent = r.estado === 0 ? t('SL_Sin_Conexion') : t('SL_Error_Carga'); return; }
        const e = r.cuerpo.estado;
        estado.textContent = e.deCopia && e.actualizadoEn ? t('SL_Spt_Copia', fechaUtc(e.actualizadoEn)) : (r.cuerpo.spots.length ? '' : t('SL_Spt_Vacio'));
        if (!r.cuerpo.spots.length) { if (!estado.textContent) { estado.textContent = t('SL_Spt_Vacio'); } return; }
        const filas = r.cuerpo.spots.map(function (s) {
            const nuevo = s.necesidades.length ? h('span', { class: 'sl-nuevo' }, s.necesidades.map(function (n) { return h('span', { class: 'sl-insignia sl-insignia--aviso', texto: '★ ' + t('SL_Nec_' + n) }); })) : document.createTextNode('');
            const boton = h('button', { type: 'button', class: 'btn btn-sm btn-outline-light', texto: t('SL_Spt_Sintonizar') });
            boton.addEventListener('click', function () { sintonizar(s); });
            const dist = s.distanciaKm !== null && s.distanciaKm !== undefined ? s.distanciaKm + ' km / ' + s.rumboGrados + '°' : '';
            return h('tr', {}, [
                h('td', { texto: fechaUtc(s.hora).slice(11) }), h('td', { texto: s.indicativo }), h('td', { texto: (s.frecuenciaHz / 1000).toFixed(1) }),
                h('td', { texto: s.modo || '' }), h('td', { texto: s.origenes.map(function (o) { return t('SL_Spt_Origen_' + o); }).join(' + ') }),
                h('td', { texto: s.referencia || '' }), h('td', { texto: dist }), h('td', {}, [nuevo]), h('td', {}, [boton])
            ]);
        });
        cont.appendChild(h('table', { class: 'sl-tabla' }, [
            h('thead', {}, [h('tr', {}, ['SL_Spt_Hora', 'SL_Spt_Indicativo', 'SL_Spt_Frecuencia', 'SL_Spt_Modo', 'SL_Spt_Origen', 'SL_Spt_Referencia', 'SL_Spt_Distancia', 'SL_Spt_Necesita', 'SL_Spt_Sintonizar'].map(function (k) { return h('th', { scope: 'col', texto: t(k) }); }))]),
            h('tbody', {}, filas)
        ]));
    }

    async function conectarRadio() {
        if (radio || typeof signalR === 'undefined') { return radio; }
        try {
            const conexion = new signalR.HubConnectionBuilder().withUrl('/hubs/rig').build();
            await conexion.start();
            radio = conexion;
        } catch (e) {
            radio = null;
        }
        return radio;
    }

    async function sintonizar(spot) {
        const khz = (spot.frecuenciaHz / 1000).toFixed(1);
        const conexion = await conectarRadio();
        if (conexion) {
            try {
                await conexion.invoke('CambiarFrecuencia', spot.frecuenciaHz);
                if (spot.modo) { await conexion.invoke('CambiarModo', spot.modo); }
                mensaje(t('SL_Spt_Sintonizado', khz), 'ok');
                return;
            } catch (e) {
                radio = null;
            }
        }
        mensaje(t('SL_Spt_SinRadio', khz), 'aviso');
        if (navigator.clipboard && navigator.clipboard.writeText) { navigator.clipboard.writeText(khz).catch(function () { }); }
    }

    function iniciarSpots() {
        pararSpots();
        const intervalo = Math.max(30, (cfg && cfg.intervaloSpotsSegundos) || 60) * 1000;
        temporizadorSpots = window.setInterval(function () { if (!document.hidden) { api('/spots/actualizar', 'POST').then(cargarSpots); } }, intervalo);
    }

    function pararSpots() {
        if (temporizadorSpots) { window.clearInterval(temporizadorSpots); temporizadorSpots = null; }
    }

    async function cargarFiltros() {
        const r = await api('/filtros/spots');
        const sel = el('sl-spt-filtros');
        vaciar(sel);
        sel.appendChild(h('option', { value: '', texto: '-' }));
        (r.ok ? r.cuerpo : []).forEach(function (f) { sel.appendChild(h('option', { value: f.contenidoJson, 'data-nombre': f.nombre, texto: f.nombre })); });
    }

    function aplicarFiltro() {
        const sel = el('sl-spt-filtros');
        if (!sel.value) { return; }
        try {
            const f = JSON.parse(sel.value);
            el('sl-spt-cluster').checked = f.cluster !== false;
            el('sl-spt-pota').checked = f.pota !== false;
            el('sl-spt-sota').checked = f.sota !== false;
            el('sl-spt-nuevos').checked = !!f.nuevos;
            el('sl-spt-banda').value = f.banda || '';
            el('sl-spt-modo').value = f.modo || '';
            el('sl-spt-dist').value = f.dist || '';
            el('sl-spt-texto').value = f.texto || '';
            cargarSpots();
        } catch (e) { mensaje(t('SL_Err_filtro_invalido'), 'error'); }
    }

    async function guardarFiltro() {
        const nombre = el('sl-spt-filtro-nombre').value.trim();
        const contenido = JSON.stringify({
            cluster: el('sl-spt-cluster').checked, pota: el('sl-spt-pota').checked, sota: el('sl-spt-sota').checked, nuevos: el('sl-spt-nuevos').checked,
            banda: el('sl-spt-banda').value.trim(), modo: el('sl-spt-modo').value.trim(), dist: el('sl-spt-dist').value, texto: el('sl-spt-texto').value.trim()
        });
        const r = await api('/filtros', 'PUT', { nombre: nombre, tipo: 'spots', contenidoJson: contenido });
        if (informar(r, t('SL_Spt_FiltroGuardado'))) { cargarFiltros(); }
    }

    async function borrarFiltro() {
        const sel = el('sl-spt-filtros');
        const opcion = sel.options[sel.selectedIndex];
        if (!opcion || !opcion.dataset.nombre) { return; }
        if (informar(await api('/filtros/spots/' + encodeURIComponent(opcion.dataset.nombre), 'DELETE'))) { cargarFiltros(); }
    }

    async function guardarCuadricula() {
        informar(await api('/spots/cuadricula?cuadricula=' + encodeURIComponent(el('sl-spt-grid').value.trim()), 'PUT'));
        cargarSpots();
    }

    // ---- Premios ----
    async function cargarPremios() {
        const r = await api('/premios');
        const estado = el('sl-pre-estado');
        const cont = el('sl-pre-lista');
        vaciar(cont);
        if (!r.ok) { estado.textContent = r.estado === 0 ? t('SL_Sin_Conexion') : t('SL_Error_Carga'); return; }
        estado.textContent = '';
        if (!r.cuerpo.length) { estado.textContent = t('SL_Pre_Vacio'); return; }
        r.cuerpo.forEach(function (p) { cont.appendChild(tarjetaPremio(p)); });
    }

    function tarjetaPremio(p) {
        const titulo = h('h4', { texto: p.nombre + (p.anio ? ' - ' + t('SL_Pre_Anio') + ' ' + p.anio : '') });
        const tarjeta = h('article', { class: 'sl-premio' }, [titulo]);
        tarjeta.appendChild(h('p', { texto: t('SL_Pre_Trabajados') + ': ' + p.trabajados + (p.total ? ' ' + t('SL_Pre_Total', p.total) : '') + ' | ' + t('SL_Pre_Confirmados') + ': ' + p.confirmados }));
        if (p.total) {
            const barra = h('progress', { max: String(p.total), value: String(p.trabajados), 'aria-label': p.nombre });
            tarjeta.appendChild(barra);
        }
        if (!p.verificada) {
            tarjeta.appendChild(h('p', { class: 'ra-estado ra-estado--aviso' }, ['⚠ ' + t('SL_Pre_NoVerificada') + ' ', (esHttps(p.urlReglas) ? h('a', { href: p.urlReglas, target: '_blank', rel: 'noopener noreferrer', texto: t('SL_Pre_Reglas') }) : document.createTextNode(''))]));
        } else {
            tarjeta.appendChild(h('p', { class: 'sl-nota' }, ['✔ ' + t('SL_Pre_Verificada') + ' ', (esHttps(p.urlReglas) ? h('a', { href: p.urlReglas, target: '_blank', rel: 'noopener noreferrer', texto: t('SL_Pre_Reglas') }) : document.createTextNode(''))]));
        }
        if (p.umbrales.length) {
            tarjeta.appendChild(h('p', { class: 'sl-nota', texto: t('SL_Pre_Umbrales') + ': ' + p.umbrales.map(function (u) { return u.valor + (u.confirmado ? ' ✔✔' : u.trabajado ? ' ✔' : ''); }).join(', ') }));
        }
        const bandas = Object.keys(p.porBanda || {});
        if (bandas.length) { tarjeta.appendChild(h('p', { class: 'sl-nota', texto: t('SL_Pre_PorBanda') + ': ' + bandas.map(function (b) { return b + ' ' + p.porBanda[b]; }).join(', ') })); }
        const modos = Object.keys(p.porModo || {});
        if (modos.length) { tarjeta.appendChild(h('p', { class: 'sl-nota', texto: t('SL_Pre_PorModo') + ': ' + modos.map(function (m) { return m + ' ' + p.porModo[m]; }).join(', ') })); }
        if (p.faltantes.length) {
            tarjeta.appendChild(h('details', {}, [h('summary', { texto: t('SL_Pre_Faltantes') + ' (' + p.faltantes.length + ')' }), h('p', { texto: p.faltantes.slice(0, 400).join(', ') })]));
        } else if (!p.total) {
            tarjeta.appendChild(h('p', { class: 'sl-nota', texto: t('SL_Pre_SinFaltantes') }));
        }
        return tarjeta;
    }

    async function importarAdif(ev) {
        const fichero = ev.target.files && ev.target.files[0];
        if (!fichero) { return; }
        const contenido = await fichero.text();
        ev.target.value = '';
        const r = await api('/referencias/importar-adif', 'POST', { contenido: contenido });
        if (informar(r, r.ok ? t('SL_Pre_Importado', r.cuerpo.guardadas, r.cuerpo.sinContacto, r.cuerpo.rechazadas.length) : '')) { cargarPremios(); }
    }

    // ---- Alertas ----
    async function cargarAlertas() {
        const sel = el('sl-alt-tipo');
        if (!sel.options.length) { TIPOS_ALERTA.forEach(function (tp) { sel.appendChild(h('option', { value: tp, texto: t('SL_Alt_Tipo_' + tp) })); }); }
        const [rr, re, rs] = await Promise.all([api('/alertas/reglas'), api('/alertas/eventos'), api('/alertas/resumen')]);
        pintarLista('sl-alt-reglas', rr, t('SL_Alt_Vacio'), function (r) {
            const del = h('button', { type: 'button', class: 'btn btn-sm btn-outline-light', texto: t('SL_Alt_Eliminar') });
            del.addEventListener('click', async function () { if (informar(await api('/alertas/reglas/' + r.id, 'DELETE'))) { cargarAlertas(); } });
            const canales = [['1', 'Pantalla'], ['2', 'Sonido'], ['4', 'Escritorio'], ['8', 'Movil'], ['16', 'Webhook']].filter(function (c) { return (r.canales & parseInt(c[0], 10)) !== 0; }).map(function (c) { return t('SL_Alt_Canal_' + c[1]); });
            return h('li', {}, [h('strong', { texto: r.nombre }), ' - ' + t('SL_Alt_Tipo_' + r.tipo) + ' - ' + canales.join(', ') + (r.activa ? '' : ' (off) '), del]);
        });
        pintarLista('sl-alt-eventos', re, t('SL_Alt_EventosVacio'), function (e) { return h('li', { texto: fechaUtc(e.hora) + ' [' + t('SL_Alt_Canal_' + e.canal) + '] ' + e.titulo + ' - ' + e.mensaje }); });
        pintarLista('sl-alt-resumen', rs, t('SL_Alt_ResumenVacio'), function (e) { return h('li', { texto: fechaUtc(e.hora) + ' [' + t('SL_Alt_Motivo_' + e.motivo) + '] ' + e.titulo + ' - ' + e.mensaje }); });
    }

    function pintarLista(id, r, vacio, fabrica) {
        const cont = el(id);
        vaciar(cont);
        if (!r.ok || !r.cuerpo.length) { cont.appendChild(h('p', { class: 'sl-nota', texto: r.ok ? vacio : t('SL_Error_Carga') })); return; }
        cont.appendChild(h('ul', { class: 'sl-lista' }, r.cuerpo.map(fabrica)));
    }

    async function guardarRegla(ev) {
        ev.preventDefault();
        let canales = 0;
        document.querySelectorAll('#sl-form-alt [data-canal]').forEach(function (c) { if (c.checked) { canales += parseInt(c.dataset.canal, 10); } });
        const valor = function (id) { const v = el(id).value.trim(); return v || null; };
        const r = await api('/alertas/reglas', 'PUT', {
            nombre: el('sl-alt-nombre').value.trim(), tipo: el('sl-alt-tipo').value, banda: valor('sl-alt-banda'), modo: valor('sl-alt-modo'),
            indicativo: valor('sl-alt-indicativo'), referencia: valor('sl-alt-ref'), prefijo: valor('sl-alt-prefijo'), canales: canales, activa: true
        });
        if (informar(r, t('SL_Alt_Guardada'))) { el('sl-form-alt').reset(); cargarAlertas(); }
    }

    // ---- Paquete sin conexion ----
    async function cargarPaquete() {
        const r = await api('/paquete');
        const estado = el('sl-paq-estado');
        if (!r.ok) { estado.textContent = r.estado === 0 ? t('SL_Sin_Conexion') : t('SL_Error_Carga'); return; }
        const p = r.cuerpo;
        if (!p.existe) { estado.textContent = t('SL_Paq_NoHay'); return; }
        estado.textContent = t('SL_Paq_Vigente', fechaUtc(p.generadoEn), p.concursos, p.indicativos, p.lugares, fechaUtc(p.caducaEn)) + (p.caducado ? ' ' + t('SL_Paq_Caducado') : '');
    }

    async function prepararPaquete() {
        if (informar(await api('/paquete/preparar', 'POST'), t('SL_Paq_Preparado'))) { cargarPaquete(); }
    }

    /**
     * Gancho para el panel de contactos: pide la propuesta de autocompletado. Solo rellena campos vacios y el usuario acepta campo a campo.
     * @param {string} indicativo Indicativo escrito.
     * @param {object} actuales Valores actuales del contacto (nombre, localidad, pais, cuadricula, zonaCq, zonaItu, isla, estado, gestorQsl).
     * @param {string[]|null} aceptados Campos aceptados (null = solo proponer).
     */
    async function autocompletar(indicativo, actuales, aceptados) {
        return api('/indicativo/autocompletar', 'POST', { indicativo: indicativo, actuales: actuales, aceptados: aceptados });
    }

    function iniciar() {
        cargarTextos();
        document.querySelectorAll('.sl-pestana').forEach(function (b) { b.addEventListener('click', function () { mostrarPanel(b.dataset.panel); }); });
        el('sl-form-cfg').addEventListener('submit', guardarConfiguracion);
        el('sl-vaciar-cache').addEventListener('click', async function () { const r = await api('/cache', 'DELETE'); informar(r, r.ok ? t('SL_Cfg_CacheVaciada', r.cuerpo.borradas) : ''); });
        el('sl-form-ind').addEventListener('submit', consultarIndicativo);
        el('sl-ind-borrar').addEventListener('click', borrarDatosCorresponsal);
        el('sl-borrar-historial').addEventListener('click', async function () { informar(await api('/historial', 'DELETE')); cargarHistorial(); });
        ['iniciar', 'pausar', 'reanudar', 'cancelar'].forEach(function (a) { el('sl-enr-' + a).addEventListener('click', function () { controlEnriquecimiento(a); }); });
        el('sl-cal-actualizar').addEventListener('click', async function () { informar(await api('/calendario/actualizar?forzar=true', 'POST')); cargarCalendario(); });
        ['sl-cal-modo', 'sl-cal-banda', 'sl-cal-favoritos'].forEach(function (id) { el(id).addEventListener('change', cargarCalendario); });
        el('sl-spt-actualizar').addEventListener('click', async function () { informar(await api('/spots/actualizar', 'POST')); cargarSpots(); });
        ['cluster', 'pota', 'sota', 'nuevos', 'banda', 'modo', 'dist', 'texto'].forEach(function (k) { el('sl-spt-' + k).addEventListener('change', cargarSpots); });
        el('sl-spt-grid').addEventListener('change', guardarCuadricula);
        el('sl-spt-filtro-guardar').addEventListener('click', guardarFiltro);
        el('sl-spt-filtro-borrar').addEventListener('click', borrarFiltro);
        el('sl-spt-filtros').addEventListener('change', aplicarFiltro);
        el('sl-pre-importar').addEventListener('change', importarAdif);
        el('sl-form-alt').addEventListener('submit', guardarRegla);
        el('sl-paq-preparar').addEventListener('click', prepararPaquete);
        document.addEventListener('visibilitychange', function () { if (document.hidden) { pararSpots(); } });
        mostrarPanel('sl-p-servicios');
    }

    if (document.readyState === 'loading') { document.addEventListener('DOMContentLoaded', iniciar); } else { iniciar(); }

    return { autocompletar: autocompletar };
})();
