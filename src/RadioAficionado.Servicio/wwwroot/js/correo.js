'use strict';

/**
 * Correo de radio (Winlink): bandeja, redaccion con borradores automaticos, plantillas, libreta, sesiones, bitacora y ajustes.
 * Los textos salen del diccionario i18n de la pagina (cor-textos); los colores, de los tokens del tema (--tema-*).
 * Todas las peticiones llevan la cabecera del panel (X-Panel-Rig) que exige la API local, que solo atiende al propio equipo.
 * El contenido de los mensajes se pinta siempre con textContent (nunca como HTML). Lo que se transmite por radio no se cifra.
 */
const Correo = (function () {
    const CARPETAS = ['Entrada', 'Salida', 'Enviados', 'Borradores', 'Archivo', 'Papelera'];
    let textos = {};
    let configuracion = null;
    let estado = null;
    let carpeta = 'Entrada';
    let seleccionado = null;
    let plantillas = [];
    let plantillaActual = null;
    let borradorId = null;
    let adjuntos = [];
    let sucio = false;
    let temporizadorAutoguardado = null;
    let temporizadorEstimacion = null;
    let temporizadorSugerencias = null;
    let temporizadorBusqueda = null;
    let huellaPendiente = null;
    let conexionHub = null;
    let toastTemporizador = null;

    function el(id) { return document.getElementById(id); }

    function cargarTextos() {
        const nodo = el('cor-textos');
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
        const nodo = el('cor-mensaje');
        nodo.textContent = texto;
        nodo.dataset.tipo = tipo || 'info';
        nodo.hidden = !texto;
    }

    function toast(texto) {
        const nodo = el('cor-toast');
        nodo.textContent = texto;
        nodo.hidden = false;
        window.clearTimeout(toastTemporizador);
        toastTemporizador = window.setTimeout(function () { nodo.hidden = true; }, 6000);
    }

    /** Texto de un error de la API: que paso y que hacer. */
    function textoDeError(datos) {
        const codigo = datos && datos.codigoMensaje ? datos.codigoMensaje : 'error_interno';
        let texto = traducir('Cor_Err_', codigo);
        const accion = traducir('Cor_Accion_', codigo);
        if (accion && accion !== codigo) { texto += ' ' + accion; }
        if (codigo === 'mensaje_demasiado_grande' && datos.detalle) {
            const partes = String(datos.detalle).split('|');
            texto += ' ' + t('Cor_Detalle_Tamano', formatoBytes(Number(partes[0])), formatoBytes(Number(partes[1])));
        }
        return texto;
    }

    function formatoBytes(n) {
        if (!isFinite(n)) { return ''; }
        return n >= 1024 ? (n / 1024).toFixed(1) + ' KB' : n + ' B';
    }

    function formatoDuracion(segundos) {
        if (segundos < 60) { return t('Cor_Dur_Segundos', segundos); }
        if (segundos < 3600) { return t('Cor_Dur_Minutos', Math.ceil(segundos / 60)); }
        return t('Cor_Dur_Horas', (segundos / 3600).toFixed(1));
    }

    function formatoFecha(iso) {
        const f = new Date(iso);
        return isNaN(f.getTime()) ? '' : f.toLocaleString(document.documentElement.lang || undefined);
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
            if (tipo.indexOf('application/json') >= 0) {
                try { datos = await respuesta.json(); } catch (e) { datos = null; }
            }
            return { ok: respuesta.ok, estado: respuesta.status, datos: datos };
        } catch (e) {
            return { ok: false, estado: 0, datos: { codigoMensaje: 'sin_conexion_local' } };
        }
    }

    /** Descarga un fichero de la API (con la cabecera del panel) y lo entrega al navegador como descarga. */
    async function descargar(metodo, url, cuerpo, nombreSugerido) {
        const opciones = { method: metodo, headers: { 'X-Panel-Rig': '1' } };
        if (cuerpo !== undefined) {
            opciones.headers['Content-Type'] = 'application/json';
            opciones.body = JSON.stringify(cuerpo);
        }
        try {
            const respuesta = await fetch(url, opciones);
            if (!respuesta.ok) {
                let datos = null;
                try { datos = await respuesta.json(); } catch (e) { datos = null; }
                mensaje(textoDeError(datos), 'error');
                return false;
            }
            const blob = await respuesta.blob();
            const disposicion = respuesta.headers.get('content-disposition') || '';
            const coincidencia = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(disposicion);
            const nombre = coincidencia ? decodeURIComponent(coincidencia[1]) : nombreSugerido;
            const enlace = document.createElement('a');
            enlace.href = URL.createObjectURL(blob);
            enlace.download = nombre;
            document.body.appendChild(enlace);
            enlace.click();
            enlace.remove();
            window.setTimeout(function () { URL.revokeObjectURL(enlace.href); }, 2000);
            return true;
        } catch (e) {
            mensaje(textoDeError({ codigoMensaje: 'sin_conexion_local' }), 'error');
            return false;
        }
    }

    function vaciar(nodo) {
        while (nodo.firstChild) { nodo.removeChild(nodo.firstChild); }
    }

    function crear(etiqueta, clase, texto) {
        const nodo = document.createElement(etiqueta);
        if (clase) { nodo.className = clase; }
        if (texto !== undefined && texto !== null) { nodo.textContent = texto; }
        return nodo;
    }

    function boton(texto, clase, accion) {
        const b = crear('button', 'btn btn-sm ' + (clase || 'btn-outline-light'), texto);
        b.type = 'button';
        b.addEventListener('click', accion);
        return b;
    }

    // ------------------------------------------------------------------ Pestanas

    function mostrarPanel(nombre) {
        document.querySelectorAll('.cor-pestana').forEach(function (p) {
            p.setAttribute('aria-selected', p.dataset.panel === nombre ? 'true' : 'false');
        });
        document.querySelectorAll('.cor-panel').forEach(function (panel) {
            panel.hidden = panel.id !== 'cor-pan-' + nombre;
        });
        if (nombre === 'plantillas') { cargarPlantillas(); }
        if (nombre === 'libreta') { cargarContactos(); }
        if (nombre === 'sesiones') { cargarSesiones(); }
        if (nombre === 'ajustes') { pintarAjustes(); }
        if (nombre === 'bandeja') { cargarEstado(); listar(); }
    }

    // ------------------------------------------------------------------ Estado

    async function cargarEstado() {
        const r = await api('GET', '/api/correo/estado');
        el('cor-aviso-modulo').hidden = r.ok || !(r.datos && r.datos.codigoMensaje === 'modulo_no_disponible');
        if (!r.ok) { return; }
        estado = r.datos;
        el('cor-aviso-demo').hidden = !estado.demostracion;
        const sinPasarela = !estado.demostracion && (estado.pasarela.estado === 'NoExiste' || estado.pasarela.estado === 'NoEsperado');
        el('cor-aviso-sinpasarela').hidden = !sinPasarela;
        el('cor-resumen-cuenta').textContent = estado.indicativo ? t('Cor_Res_Cuenta', estado.indicativo) : t('Cor_Res_SinCuenta');
        el('cor-resumen-transporte').textContent = t('Cor_Res_Transporte', traducir('Cor_Transporte_', estado.transporte));
        el('cor-resumen-pasarela').textContent = t('Cor_Res_Pasarela', traducir('Cor_Pasarela_', estado.pasarela.estado));
        el('cor-resumen-sesion').textContent = estado.sesionEnCurso ? t('Cor_Res_SesionEnCurso') : '';
        el('cor-btn-sesion').disabled = !!estado.sesionEnCurso;
        el('cor-btn-cancelar').hidden = !estado.sesionEnCurso;
        CARPETAS.forEach(function (c) {
            const nodo = document.querySelector('[data-cuenta="' + c + '"]');
            const cuenta = estado.carpetas[c] || { total: 0, noLeidos: 0 };
            if (nodo) { nodo.textContent = cuenta.noLeidos > 0 && c === 'Entrada' ? cuenta.noLeidos + '/' + cuenta.total : String(cuenta.total); }
        });
        const nota = el('cor-a-transporte-nota');
        const transporte = el('cor-a-transporte').value;
        const info = transporte === 'Packet' ? estado.transportes.packet : transporte === 'Ardop' ? estado.transportes.ardop : null;
        if (info && !info.disponible) {
            nota.textContent = t('Cor_Transp_NoDisponible', traducir('Cor_Causa_', info.causa));
            nota.hidden = false;
        } else {
            nota.hidden = true;
        }
    }

    // ------------------------------------------------------------------ Bandeja

    async function listar() {
        const caja = el('cor-lista-estado');
        const lista = el('cor-lista');
        const texto = el('cor-buscar').value.trim();
        caja.hidden = false;
        caja.textContent = t('Cor_Cargando');
        let r;
        if (texto) {
            const consulta = '?q=' + encodeURIComponent(texto) + '&carpeta=' + encodeURIComponent(carpeta) + '&cuerpo=' + (el('cor-buscar-cuerpo').checked ? 'true' : 'false');
            r = await api('GET', '/api/correo/mensajes/buscar' + consulta);
            if (r.ok) {
                el('cor-busqueda-nota').hidden = !(el('cor-buscar-cuerpo').checked && !r.datos.busquedaEnCuerpoDisponible);
                r = { ok: true, datos: r.datos.resultados };
            }
        } else {
            el('cor-busqueda-nota').hidden = true;
            r = await api('GET', '/api/correo/mensajes?carpeta=' + encodeURIComponent(carpeta) + '&tomar=200');
        }
        vaciar(lista);
        el('cor-btn-vaciar').hidden = carpeta !== 'Papelera';
        if (!r.ok) {
            caja.textContent = textoDeError(r.datos);
            caja.dataset.tipo = 'error';
            const reintentar = boton(t('Cor_Reintentar'), 'btn-outline-light', listar);
            lista.appendChild(crear('li')).appendChild(reintentar);
            return;
        }
        if (r.datos.length === 0) {
            caja.textContent = texto ? t('Cor_Vacio_Busqueda') : t('Cor_Vacio_' + carpeta);
            caja.dataset.tipo = 'vacio';
            return;
        }
        caja.hidden = true;
        r.datos.forEach(function (m) { lista.appendChild(itemLista(m)); });
    }

    function itemLista(m) {
        const li = crear('li', 'cor-item');
        li.dataset.leido = m.leido ? 'true' : 'false';
        if (seleccionado === m.id) { li.setAttribute('aria-current', 'true'); }
        const b = crear('button', 'cor-item-boton');
        b.type = 'button';
        const quien = carpeta === 'Entrada' || carpeta === 'Archivo' || carpeta === 'Papelera' ? m.origen : m.destinos;
        b.appendChild(crear('span', 'cor-item-meta', '[' + traducir('Cor_Estado_', m.estado) + '] ' + quien + ' - ' + formatoFecha(m.fecha)));
        b.appendChild(crear('span', 'cor-item-asunto', (m.tieneAdjuntos ? '+ ' : '') + (m.asunto || t('Cor_SinAsunto'))));
        if (m.motivo) { b.appendChild(crear('span', 'cor-item-meta', m.motivo)); }
        b.addEventListener('click', function () { abrir(m.id); });
        li.appendChild(b);
        return li;
    }

    async function abrir(id) {
        seleccionado = id;
        const lector = el('cor-lector');
        vaciar(lector);
        lector.appendChild(crear('p', 'cor-nota', t('Cor_Cargando')));
        const r = await api('GET', '/api/correo/mensajes/' + id);
        vaciar(lector);
        if (!r.ok) {
            lector.appendChild(crear('p', 'ra-estado ra-estado--error', textoDeError(r.datos)));
            return;
        }
        pintarLector(r.datos);
        document.querySelectorAll('.cor-item').forEach(function (n) { n.removeAttribute('aria-current'); });
        cargarEstado();
    }

    function pintarLector(m) {
        const lector = el('cor-lector');
        const cab = crear('div', 'cor-lector-cabecera');
        cab.appendChild(crear('div', null, t('Cor_L_De', m.origen)));
        cab.appendChild(crear('div', null, t('Cor_L_Para', m.destinos.join('; '))));
        if (m.copia.length > 0) { cab.appendChild(crear('div', null, t('Cor_L_Copia', m.copia.join('; ')))); }
        cab.appendChild(crear('div', null, t('Cor_L_Fecha', formatoFecha(m.fecha))));
        cab.appendChild(crear('div', null, t('Cor_L_Estado', traducir('Cor_Estado_', m.estado))));
        if (m.motivo) { cab.appendChild(crear('div', null, t('Cor_L_Motivo', m.motivo))); }
        if (m.origenModulo) { cab.appendChild(crear('div', null, t('Cor_L_Modulo', m.origenModulo))); }
        lector.appendChild(cab);
        lector.appendChild(crear('h3', null, m.asunto || t('Cor_SinAsunto')));
        if (m.contenidoIlegible) {
            lector.appendChild(crear('p', 'ra-estado ra-estado--error', t('Cor_Err_clave_no_disponible') + ' ' + t('Cor_Accion_clave_no_disponible')));
        } else {
            lector.appendChild(crear('pre', 'cor-lector-cuerpo', m.cuerpo));
        }
        if (m.adjuntos.length > 0) {
            lector.appendChild(crear('h4', null, t('Cor_L_Adjuntos')));
            const ul = crear('ul', 'cor-adjuntos');
            m.adjuntos.forEach(function (a) {
                const li = crear('li');
                li.appendChild(crear('span', null, a.nombre + ' (' + formatoBytes(a.tamano) + ')'));
                li.appendChild(boton(t('Cor_Btn_Descargar'), 'btn-outline-light', function () {
                    descargar('GET', '/api/correo/mensajes/' + m.id + '/adjuntos/' + a.id, undefined, a.nombre);
                }));
                ul.appendChild(li);
            });
            lector.appendChild(ul);
        }
        const acciones = crear('div', 'cor-botones');
        const enPapelera = m.carpeta === 'Papelera';
        if (m.carpeta === 'Borradores' || m.carpeta === 'Salida') {
            acciones.appendChild(boton(t('Cor_Btn_Editar'), 'btn-primary', function () { editar(m); }));
        }
        if (m.carpeta === 'Entrada' || m.carpeta === 'Archivo' || m.carpeta === 'Enviados') {
            acciones.appendChild(boton(t('Cor_Btn_Responder'), 'btn-primary', function () { prepararRespuesta(m.id, false); }));
            acciones.appendChild(boton(t('Cor_Btn_ResponderTodos'), 'btn-outline-light', function () { prepararRespuesta(m.id, true); }));
            acciones.appendChild(boton(t('Cor_Btn_Reenviar'), 'btn-outline-light', function () { prepararReenvio(m.id); }));
        }
        if (m.carpeta === 'Entrada') {
            acciones.appendChild(boton(t('Cor_Btn_Archivar'), 'btn-outline-light', function () { accionMensaje(m.id, 'archivar'); }));
            acciones.appendChild(boton(t('Cor_Btn_NoLeido'), 'btn-outline-light', function () { marcarLeido(m.id, false); }));
            acciones.appendChild(boton(t('Cor_Btn_GuardarContacto'), 'btn-outline-light', function () { guardarComoContacto(m.origen); }));
        }
        if (enPapelera) {
            acciones.appendChild(boton(t('Cor_Btn_Recuperar'), 'btn-primary', function () { accionMensaje(m.id, 'recuperar'); }));
        } else {
            acciones.appendChild(boton(t('Cor_Btn_Borrar'), 'btn-outline-light', function () { accionMensaje(m.id, 'borrar'); }));
        }
        acciones.appendChild(boton(t('Cor_Btn_ExportarB2f'), 'btn-outline-light', function () { descargar('GET', '/api/correo/mensajes/' + m.id + '/exportar?formato=b2f', undefined, 'mensaje.b2f'); }));
        acciones.appendChild(boton(t('Cor_Btn_ExportarTxt'), 'btn-outline-light', function () { descargar('GET', '/api/correo/mensajes/' + m.id + '/exportar?formato=txt', undefined, 'mensaje.txt'); }));
        lector.appendChild(acciones);
    }

    async function accionMensaje(id, accion) {
        const r = await api('POST', '/api/correo/mensajes/' + id + '/' + accion);
        if (!r.ok) { mensaje(textoDeError(r.datos), 'error'); return; }
        seleccionado = null;
        vaciar(el('cor-lector'));
        el('cor-lector').appendChild(crear('p', 'cor-nota', t('Cor_Lector_Vacio')));
        mensaje(t('Cor_Msg_' + accion), 'ok');
        cargarEstado();
        listar();
    }

    async function marcarLeido(id, leido) {
        await api('POST', '/api/correo/mensajes/' + id + '/leido', { leido: leido });
        cargarEstado();
        listar();
    }

    async function guardarComoContacto(direccion) {
        const r = await api('POST', '/api/correo/contactos', { nombre: direccion, direccion: direccion });
        mensaje(r.ok ? t('Cor_Msg_ContactoGuardado') : textoDeError(r.datos), r.ok ? 'ok' : 'error');
    }

    async function vaciarPapelera() {
        const r = await api('DELETE', '/api/correo/papelera');
        mensaje(r.ok ? t('Cor_Msg_PapeleraVaciada', r.datos.eliminados) : textoDeError(r.datos), r.ok ? 'ok' : 'error');
        cargarEstado();
        listar();
    }

    async function importarFichero(fichero) {
        if (!fichero) { return; }
        const base64 = await leerBase64(fichero);
        const r = await api('POST', '/api/correo/importar', { contenidoBase64: base64, carpeta: carpeta === 'Papelera' ? 'Entrada' : carpeta });
        if (!r.ok) { mensaje(textoDeError(r.datos), 'error'); return; }
        mensaje(r.datos.duplicado ? t('Cor_Msg_ImportadoDuplicado') : t('Cor_Msg_Importado'), r.datos.duplicado ? 'aviso' : 'ok');
        cargarEstado();
        listar();
    }

    // ------------------------------------------------------------------ Redaccion

    function separar(texto) {
        return String(texto || '').split(/[;,]/).map(function (s) { return s.trim(); }).filter(function (s) { return s.length > 0; });
    }

    function leerFormulario() {
        return {
            id: borradorId,
            destinos: separar(el('cor-r-para').value),
            copia: separar(el('cor-r-copia').value),
            asunto: el('cor-r-asunto').value,
            cuerpo: el('cor-r-cuerpo').value,
            adjuntos: adjuntos.map(function (a) { return { nombre: a.nombre, contenidoBase64: a.base64 }; })
        };
    }

    function hayContenido() {
        const f = leerFormulario();
        return f.destinos.length > 0 || f.asunto.trim() !== '' || f.cuerpo.trim() !== '' || f.adjuntos.length > 0;
    }

    function marcarSucio() {
        sucio = true;
        el('cor-r-autoguardado').textContent = t('Cor_R_SinGuardar');
        window.clearTimeout(temporizadorEstimacion);
        temporizadorEstimacion = window.setTimeout(estimar, 400);
    }

    async function autoguardar() {
        if (!sucio || !hayContenido()) { return; }
        sucio = false;
        await completarAdjuntosGuardados();
        const r = await api('POST', '/api/correo/mensajes', leerFormulario());
        if (r.ok) {
            borradorId = r.datos.id;
            el('cor-r-autoguardado').textContent = t('Cor_R_Guardado', new Date().toLocaleTimeString(document.documentElement.lang || undefined));
        } else {
            sucio = true;
            el('cor-r-autoguardado').textContent = textoDeError(r.datos);
        }
    }

    function programarAutoguardado() {
        window.clearInterval(temporizadorAutoguardado);
        const segundos = configuracion && configuracion.autoguardadoSegundos ? configuracion.autoguardadoSegundos : 5;
        temporizadorAutoguardado = window.setInterval(autoguardar, segundos * 1000);
    }

    async function estimar() {
        const caja = el('cor-r-estimacion');
        const f = leerFormulario();
        const r = await api('POST', '/api/correo/estimar', { cuerpo: f.cuerpo, adjuntos: f.adjuntos });
        if (!r.ok) { caja.textContent = textoDeError(r.datos); return; }
        const d = r.datos;
        const partes = d.estimaciones.map(function (e) { return e.modo + ': ' + formatoDuracion(e.segundos); });
        let texto = t('Cor_Estim_Tamano', formatoBytes(d.tamano), formatoBytes(d.tamanoMaximo)) + ' ' + partes.join(' | ');
        if (d.superaMaximo) { texto = t('Cor_Err_mensaje_demasiado_grande') + ' ' + texto; }
        else if (d.superaUmbralAviso) { texto = t('Cor_Estim_Aviso') + ' ' + texto; }
        caja.textContent = texto;
        caja.dataset.tipo = d.superaMaximo ? 'error' : d.superaUmbralAviso ? 'aviso' : 'info';
        el('cor-r-encolar').disabled = !!d.superaMaximo;
    }

    function leerBase64(fichero) {
        return new Promise(function (resolver) {
            const lector = new FileReader();
            lector.onload = function () {
                const bytes = new Uint8Array(lector.result);
                let binario = '';
                for (let i = 0; i < bytes.length; i += 8192) {
                    binario += String.fromCharCode.apply(null, bytes.subarray(i, i + 8192));
                }
                resolver(window.btoa(binario));
            };
            lector.onerror = function () { resolver(''); };
            lector.readAsArrayBuffer(fichero);
        });
    }

    async function anadirAdjuntos(ficheros) {
        for (const fichero of ficheros) {
            const base64 = await leerBase64(fichero);
            adjuntos.push({ nombre: fichero.name, base64: base64, tamano: fichero.size });
        }
        el('cor-r-adjunto').value = '';
        pintarAdjuntos();
        marcarSucio();
    }

    function pintarAdjuntos() {
        const ul = el('cor-r-adjuntos');
        vaciar(ul);
        adjuntos.forEach(function (a, indice) {
            const li = crear('li');
            li.appendChild(crear('span', null, a.nombre + ' (' + formatoBytes(a.tamano) + ')'));
            li.appendChild(boton(t('Cor_Btn_Quitar'), 'btn-outline-light', function () {
                adjuntos.splice(indice, 1);
                pintarAdjuntos();
                marcarSucio();
            }));
            ul.appendChild(li);
        });
    }

    function nuevoMensaje() {
        borradorId = null;
        adjuntos = [];
        plantillaActual = null;
        el('cor-r-plantilla').value = '';
        vaciar(el('cor-r-campos'));
        el('cor-r-campos').hidden = true;
        ['cor-r-para', 'cor-r-copia', 'cor-r-asunto', 'cor-r-cuerpo'].forEach(function (id) { el(id).value = ''; });
        pintarAdjuntos();
        sucio = false;
        el('cor-r-autoguardado').textContent = '';
        el('cor-r-confirmar').hidden = true;
        estimar();
    }

    function cargarEnFormulario(m) {
        borradorId = m.id;
        el('cor-r-para').value = m.destinos.join('; ');
        el('cor-r-copia').value = m.copia.join('; ');
        el('cor-r-asunto').value = m.asunto;
        el('cor-r-cuerpo').value = m.cuerpo;
        adjuntos = [];
        pintarAdjuntos();
        sucio = false;
        estimar();
    }

    async function editar(m) {
        cargarEnFormulario(m);
        for (const a of m.adjuntos) {
            adjuntos.push({ nombre: a.nombre, base64: null, tamano: a.tamano, id: a.id, mensajeId: m.id });
        }
        await completarAdjuntosGuardados();
        pintarAdjuntos();
        mostrarPanel('redactar');
    }

    async function prepararRespuesta(id, aTodos) {
        const r = await api('POST', '/api/correo/mensajes/' + id + '/responder', { aTodos: aTodos });
        if (!r.ok) { mensaje(textoDeError(r.datos), 'error'); return; }
        cargarEnFormulario(r.datos);
        mostrarPanel('redactar');
    }

    async function prepararReenvio(id) {
        const r = await api('POST', '/api/correo/mensajes/' + id + '/reenviar');
        if (!r.ok) { mensaje(textoDeError(r.datos), 'error'); return; }
        cargarEnFormulario(r.datos);
        const original = await api('GET', '/api/correo/mensajes/' + r.datos.id);
        if (original.ok) {
            adjuntos = [];
            for (const a of original.datos.adjuntos) {
                adjuntos.push({ nombre: a.nombre, base64: null, tamano: a.tamano, id: a.id, mensajeId: original.datos.id });
            }
            await completarAdjuntosGuardados();
            pintarAdjuntos();
        }
        mostrarPanel('redactar');
    }

    /** Completa el contenido de los adjuntos que ya estaban guardados en el borrador (para no perderlos al guardar de nuevo). */
    async function completarAdjuntosGuardados() {
        for (const a of adjuntos) {
            if (a.base64 === null && a.mensajeId) {
                const respuesta = await fetch('/api/correo/mensajes/' + a.mensajeId + '/adjuntos/' + a.id, { headers: { 'X-Panel-Rig': '1' } });
                if (respuesta.ok) {
                    const blob = await respuesta.blob();
                    a.base64 = await leerBase64(new File([blob], a.nombre));
                }
            }
        }
    }

    async function guardarBorrador() {
        await completarAdjuntosGuardados();
        const r = await api('POST', '/api/correo/mensajes', leerFormulario());
        if (!r.ok) { mensaje(textoDeError(r.datos), 'error'); return; }
        borradorId = r.datos.id;
        sucio = false;
        mensaje(t('Cor_Msg_BorradorGuardado'), 'ok');
        cargarEstado();
    }

    async function encolar(confirmar) {
        await completarAdjuntosGuardados();
        const r = await api('POST', '/api/correo/mensajes/encolar?confirmarAviso=' + (confirmar ? 'true' : 'false'), leerFormulario());
        if (!r.ok) { mensaje(textoDeError(r.datos), 'error'); return; }
        if (r.datos.requiereConfirmacion) {
            borradorId = r.datos.id;
            el('cor-r-confirmar-texto').textContent = t('Cor_Confirmar_Tamano', formatoBytes(r.datos.tamano));
            const ul = el('cor-r-confirmar-modos');
            vaciar(ul);
            r.datos.estimaciones.forEach(function (e) { ul.appendChild(crear('li', null, e.modo + ': ' + formatoDuracion(e.segundos))); });
            el('cor-r-confirmar').hidden = false;
            return;
        }
        el('cor-r-confirmar').hidden = true;
        nuevoMensaje();
        mensaje(t('Cor_Msg_Encolado'), 'ok');
        cargarEstado();
        mostrarPanel('bandeja');
    }

    async function sugerir() {
        const campo = document.activeElement;
        if (!campo || (campo.id !== 'cor-r-para' && campo.id !== 'cor-r-copia')) { return; }
        const valor = campo.value;
        const corte = Math.max(valor.lastIndexOf(';'), valor.lastIndexOf(','));
        const prefijo = corte >= 0 ? valor.substring(0, corte + 1) + ' ' : '';
        const consulta = valor.substring(corte + 1).trim();
        const r = await api('GET', '/api/correo/contactos?q=' + encodeURIComponent(consulta));
        const lista = el('cor-sugerencias');
        vaciar(lista);
        if (!r.ok) { return; }
        r.datos.forEach(function (c) {
            const o = document.createElement('option');
            o.value = prefijo + c.direccion;
            o.label = c.nombre;
            lista.appendChild(o);
        });
    }

    // ------------------------------------------------------------------ Plantillas

    function sustituir(texto, valores) {
        return String(texto || '').replace(/\{\{\s*([^{}]*?)\s*\}\}/g, function (m, campo) {
            const v = valores[campo.toLowerCase()];
            return v ? v : m;
        });
    }

    function aplicarPlantillaLocal() {
        if (!plantillaActual) { return; }
        const valores = {};
        el('cor-r-campos').querySelectorAll('input').forEach(function (i) { valores[i.dataset.campo.toLowerCase()] = i.value; });
        el('cor-r-asunto').value = sustituir(plantillaActual.asunto, valores);
        el('cor-r-cuerpo').value = sustituir(plantillaActual.cuerpo, valores);
        marcarSucio();
    }

    function elegirPlantilla(id) {
        plantillaActual = plantillas.find(function (p) { return p.id === id; }) || null;
        const cont = el('cor-r-campos');
        vaciar(cont);
        if (!plantillaActual) { cont.hidden = true; return; }
        plantillaActual.campos.forEach(function (campo) {
            const etiqueta = crear('label', null, campo);
            const entrada = document.createElement('input');
            entrada.type = 'text';
            entrada.className = 'form-control form-control-sm';
            entrada.dataset.campo = campo;
            entrada.id = 'cor-campo-' + campo.replace(/[^a-z0-9]/gi, '_');
            etiqueta.htmlFor = entrada.id;
            entrada.addEventListener('input', aplicarPlantillaLocal);
            cont.appendChild(etiqueta);
            cont.appendChild(entrada);
        });
        cont.hidden = plantillaActual.campos.length === 0;
        aplicarPlantillaLocal();
    }

    async function cargarPlantillas() {
        const caja = el('cor-pl-estado');
        const r = await api('GET', '/api/correo/plantillas');
        const select = el('cor-r-plantilla');
        const lista = el('cor-pl-lista');
        vaciar(lista);
        vaciar(select);
        select.appendChild(new Option(t('Cor_R_SinPlantilla'), ''));
        if (!r.ok) { caja.hidden = false; caja.textContent = textoDeError(r.datos); return; }
        plantillas = r.datos;
        if (plantillas.length === 0) { caja.hidden = false; caja.textContent = t('Cor_Vacio_Plantillas'); } else { caja.hidden = true; }
        plantillas.forEach(function (p) {
            select.appendChild(new Option(p.nombre + (p.categoria ? ' (' + p.categoria + ')' : ''), p.id));
            const li = crear('li', 'cor-item');
            const fila = crear('div', 'cor-item-fila');
            const info = crear('div');
            info.appendChild(crear('span', 'cor-item-asunto', p.nombre + (p.deFabrica ? ' [' + t('Cor_Pl_DeFabrica') + ']' : '')));
            info.appendChild(crear('span', 'cor-item-meta', p.categoria));
            fila.appendChild(info);
            const acciones = crear('div', 'cor-botones');
            acciones.appendChild(boton(t('Cor_Btn_Usar'), 'btn-primary', function () { select.value = p.id; elegirPlantilla(p.id); nuevoDesdePlantilla(p.id); mostrarPanel('redactar'); }));
            acciones.appendChild(boton(p.deFabrica ? t('Cor_Btn_Ocultar') : t('Cor_Btn_Borrar'), 'btn-outline-light', function () { borrarPlantilla(p.id); }));
            fila.appendChild(acciones);
            li.appendChild(fila);
            lista.appendChild(li);
        });
        select.value = plantillaActual ? plantillaActual.id : '';
    }

    function nuevoDesdePlantilla(id) {
        borradorId = null;
        adjuntos = [];
        pintarAdjuntos();
        elegirPlantilla(id);
    }

    async function borrarPlantilla(id) {
        const r = await api('DELETE', '/api/correo/plantillas/' + id);
        if (!r.ok) { mensaje(textoDeError(r.datos), 'error'); return; }
        mensaje(r.datos.resultado === 'Ocultada' ? t('Cor_Msg_PlantillaOculta') : t('Cor_Msg_PlantillaBorrada'), 'ok');
        cargarPlantillas();
    }

    async function guardarPlantilla() {
        const r = await api('POST', '/api/correo/plantillas', {
            nombre: el('cor-pl-nombre').value,
            categoria: el('cor-pl-categoria').value,
            asunto: el('cor-pl-asunto').value,
            cuerpo: el('cor-pl-cuerpo').value
        });
        if (!r.ok) { mensaje(textoDeError(r.datos), 'error'); return; }
        ['cor-pl-nombre', 'cor-pl-categoria', 'cor-pl-asunto', 'cor-pl-cuerpo'].forEach(function (id) { el(id).value = ''; });
        mensaje(t('Cor_Msg_PlantillaGuardada'), 'ok');
        cargarPlantillas();
    }

    // ------------------------------------------------------------------ Libreta

    async function cargarContactos() {
        const caja = el('cor-li-estado');
        const lista = el('cor-li-lista');
        const r = await api('GET', '/api/correo/contactos?todos=true');
        vaciar(lista);
        if (!r.ok) { caja.hidden = false; caja.textContent = textoDeError(r.datos); return; }
        if (r.datos.length === 0) { caja.hidden = false; caja.textContent = t('Cor_Vacio_Libreta'); return; }
        caja.hidden = true;
        r.datos.forEach(function (c) {
            const li = crear('li', 'cor-item');
            const fila = crear('div', 'cor-item-fila');
            const info = crear('div');
            info.appendChild(crear('span', 'cor-item-asunto', c.nombre));
            info.appendChild(crear('span', 'cor-item-meta', c.direccion));
            fila.appendChild(info);
            const acciones = crear('div', 'cor-botones');
            acciones.appendChild(boton(t('Cor_Btn_Escribir'), 'btn-primary', function () {
                nuevoMensaje();
                el('cor-r-para').value = c.direccion;
                mostrarPanel('redactar');
            }));
            acciones.appendChild(boton(t('Cor_Btn_Borrar'), 'btn-outline-light', async function () {
                await api('DELETE', '/api/correo/contactos/' + c.id);
                cargarContactos();
            }));
            fila.appendChild(acciones);
            li.appendChild(fila);
            lista.appendChild(li);
        });
    }

    async function guardarContacto() {
        const r = await api('POST', '/api/correo/contactos', { nombre: el('cor-li-nombre').value, direccion: el('cor-li-direccion').value });
        if (!r.ok) { mensaje(textoDeError(r.datos), 'error'); return; }
        el('cor-li-nombre').value = '';
        el('cor-li-direccion').value = '';
        mensaje(t('Cor_Msg_ContactoGuardado'), 'ok');
        cargarContactos();
    }

    // ------------------------------------------------------------------ Sesiones

    async function iniciarSesion() {
        const pass = el('cor-a-pass').value;
        el('cor-btn-sesion').disabled = true;
        el('cor-btn-cancelar').hidden = false;
        const progreso = el('cor-sesion-progreso');
        progreso.hidden = false;
        progreso.textContent = t('Cor_Sesion_Iniciando');
        const r = await api('POST', '/api/correo/sesion/iniciar', { contrasena: pass || null });
        el('cor-btn-sesion').disabled = false;
        el('cor-btn-cancelar').hidden = true;
        if (r.ok) {
            progreso.textContent = t('Cor_Sesion_Fin', r.datos.enviados, r.datos.recibidos, traducir('Cor_Resultado_', r.datos.resultado));
            progreso.dataset.tipo = 'ok';
        } else {
            const datos = r.datos || {};
            const sesion = datos.sesion;
            progreso.textContent = textoDeError(datos) + (sesion ? ' ' + t('Cor_Sesion_Fin', sesion.enviados, sesion.recibidos, traducir('Cor_Resultado_', sesion.resultado)) : '');
            progreso.dataset.tipo = 'error';
            if (datos.codigoMensaje === 'huella_cambiada' || datos.codigoMensaje === 'pasarela_ausente' || datos.codigoMensaje === 'pasarela_no_esperada') {
                mostrarPanel('ajustes');
                probar();
            } else if (datos.codigoMensaje === 'aviso_legal_pendiente' || datos.codigoMensaje === 'falta_contrasena' || datos.codigoMensaje === 'sin_indicativo') {
                mostrarPanel('ajustes');
            }
        }
        cargarEstado();
        listar();
    }

    async function cancelarSesion() {
        await api('POST', '/api/correo/sesion/cancelar');
    }

    async function cargarSesiones() {
        const caja = el('cor-se-estado');
        const lista = el('cor-se-lista');
        const r = await api('GET', '/api/correo/sesiones?tomar=100');
        vaciar(lista);
        if (!r.ok) { caja.hidden = false; caja.textContent = textoDeError(r.datos); return; }
        if (r.datos.length === 0) { caja.hidden = false; caja.textContent = t('Cor_Vacio_Sesiones'); return; }
        caja.hidden = true;
        r.datos.forEach(function (s) {
            const li = crear('li', 'cor-item');
            const cuerpo = crear('div', 'cor-item-fila');
            const info = crear('div');
            info.appendChild(crear('span', 'cor-item-asunto', '[' + traducir('Cor_Resultado_', s.resultado) + '] ' + traducir('Cor_Transporte_', s.transporte) + ' - ' + formatoFecha(s.inicio)));
            info.appendChild(crear('span', 'cor-item-meta', t('Cor_Se_Detalle', s.enviados, s.recibidos, formatoBytes(s.bytesEnviados), formatoBytes(s.bytesRecibidos))));
            if (s.causa && s.causa !== 'ninguna') {
                info.appendChild(crear('span', 'cor-item-meta', traducir('Cor_Err_', s.causa) + ' ' + traducir('Cor_Accion_', s.causa)));
            }
            cuerpo.appendChild(info);
            li.appendChild(cuerpo);
            lista.appendChild(li);
        });
    }

    // ------------------------------------------------------------------ Ajustes

    async function pintarAjustes() {
        const r = await api('GET', '/api/correo/configuracion');
        if (!r.ok) { mensaje(textoDeError(r.datos), 'error'); return; }
        configuracion = r.datos;
        el('cor-a-indicativo').value = configuracion.indicativo;
        el('cor-a-transporte').value = configuracion.transporte;
        el('cor-a-ruta').value = configuracion.rutaPasarela;
        el('cor-a-destino').value = configuracion.destino;
        el('cor-a-demo').checked = configuracion.modoDemostracion;
        el('cor-a-guardarpass').checked = configuracion.guardarContrasena;
        el('cor-a-cifrar').checked = configuracion.cifrarBuzon;
        el('cor-a-umbral').value = configuracion.umbralAvisoBytes;
        el('cor-a-maximo').value = configuracion.tamanoMaximoBytes;
        el('cor-a-tiempo').value = configuracion.tiempoMaximoSesionMinutos;
        el('cor-a-programadas').checked = configuracion.sesionesProgramadas;
        el('cor-a-intervalo').value = configuracion.intervaloProgramadoMinutos;
        el('cor-a-notif').checked = configuracion.notificaciones;
        el('cor-a-sonido').checked = configuracion.notificacionSonido;
        el('cor-a-autoguardado').value = configuracion.autoguardadoSegundos;
        el('cor-a-backup').checked = configuracion.incluirBuzonEnBackup;
        el('cor-a-ardop').value = configuracion.puertoModemArdop;
        el('cor-legal-estado').textContent = configuracion.avisoLegalAceptado ? t('Cor_Legal_Aceptado') : t('Cor_Legal_Pendiente');
        programarAutoguardado();
        await cargarEstado();
    }

    async function guardarAjustes() {
        const cifrarAntes = configuracion ? configuracion.cifrarBuzon : true;
        const cifrarAhora = el('cor-a-cifrar').checked;
        if (cifrarAntes && !cifrarAhora && !window.confirm(t('Cor_Confirmar_SinCifrado'))) {
            el('cor-a-cifrar').checked = true;
            return;
        }
        const cuerpo = {
            indicativo: el('cor-a-indicativo').value,
            transporte: el('cor-a-transporte').value,
            rutaPasarela: el('cor-a-ruta').value,
            destino: el('cor-a-destino').value,
            guardarContrasena: el('cor-a-guardarpass').checked,
            modoDemostracion: el('cor-a-demo').checked,
            cifrarBuzon: cifrarAhora,
            umbralAvisoBytes: Number(el('cor-a-umbral').value),
            tamanoMaximoBytes: Number(el('cor-a-maximo').value),
            tiempoMaximoSesionMinutos: Number(el('cor-a-tiempo').value),
            sesionesProgramadas: el('cor-a-programadas').checked,
            intervaloProgramadoMinutos: Number(el('cor-a-intervalo').value),
            notificaciones: el('cor-a-notif').checked,
            notificacionSonido: el('cor-a-sonido').checked,
            autoguardadoSegundos: Number(el('cor-a-autoguardado').value),
            incluirBuzonEnBackup: el('cor-a-backup').checked,
            puertoModemArdop: Number(el('cor-a-ardop').value)
        };
        const r = await api('PUT', '/api/correo/configuracion', cuerpo);
        if (!r.ok) { mensaje(textoDeError(r.datos), 'error'); return; }
        const pass = el('cor-a-pass').value;
        if (pass && cuerpo.guardarContrasena) {
            const rp = await api('POST', '/api/correo/contrasena', { contrasena: pass });
            if (!rp.ok) { mensaje(textoDeError(rp.datos), 'error'); return; }
            el('cor-a-pass').value = '';
        }
        configuracion = r.datos.configuracion;
        let texto = t('Cor_Msg_AjustesGuardados');
        if (r.datos.avisos.indexOf('intervalo_minimo') >= 0) { texto += ' ' + t('Cor_Aviso_IntervaloMinimo', configuracion.intervaloMinimoMinutos); }
        if (cifrarAntes !== cifrarAhora) { texto += ' ' + (cifrarAhora ? t('Cor_Aviso_CifradoActivo') : t('Cor_Aviso_CifradoInactivo')); }
        mensaje(texto, r.datos.avisos.length > 0 ? 'aviso' : 'ok');
        pintarAjustes();
    }

    async function probar() {
        const caja = el('cor-a-prueba');
        caja.hidden = false;
        caja.textContent = t('Cor_Cargando');
        const r = await api('POST', '/api/correo/pasarela/probar');
        if (!r.ok) { caja.textContent = textoDeError(r.datos); caja.dataset.tipo = 'error'; return; }
        const d = r.datos;
        const lineas = [];
        lineas.push(d.causa === 'ninguna' ? t('Cor_Prueba_Pasarela_Ok', d.detalle || '') : traducir('Cor_Err_', d.causa) + ' ' + traducir('Cor_Accion_', d.causa));
        lineas.push(d.transporte.disponible ? t('Cor_Prueba_Transporte_Ok') : t('Cor_Transp_NoDisponible', traducir('Cor_Causa_', d.transporte.causa)));
        lineas.push(d.contrasena ? t('Cor_Prueba_Pass_Guardada') : t('Cor_Prueba_Pass_Sesion'));
        caja.textContent = lineas.join(' ');
        caja.dataset.tipo = d.causa === 'ninguna' && d.transporte.disponible ? 'ok' : 'aviso';
        const aviso = el('cor-a-huella');
        if (d.ejecutable && (d.ejecutable.estado === 'PrimerUso' || d.ejecutable.estado === 'Cambiado')) {
            huellaPendiente = d.ejecutable.huella;
            el('cor-a-huella-texto').textContent = (d.ejecutable.estado === 'Cambiado' ? t('Cor_Huella_Cambiada') : t('Cor_Huella_Primera')) + ' ' + t('Cor_Huella_Datos', d.ejecutable.version || t('Cor_Huella_SinVersion'), d.ejecutable.huella);
            aviso.hidden = false;
        } else {
            aviso.hidden = true;
        }
    }

    async function confirmarEjecutable() {
        const r = await api('POST', '/api/correo/pasarela/confirmar', { huella: huellaPendiente });
        if (!r.ok) { mensaje(textoDeError(r.datos), 'error'); return; }
        el('cor-a-huella').hidden = true;
        mensaje(t('Cor_Msg_EjecutableConfirmado'), 'ok');
        cargarEstado();
    }

    async function borrarContrasena() {
        const r = await api('DELETE', '/api/correo/contrasena');
        mensaje(r.ok ? t('Cor_Msg_PassBorrada') : textoDeError(r.datos), r.ok ? 'ok' : 'error');
        cargarEstado();
    }

    async function aceptarAviso() {
        const r = await api('POST', '/api/correo/aviso-legal');
        if (r.ok) { el('cor-legal-estado').textContent = t('Cor_Legal_Aceptado'); mensaje(t('Cor_Msg_AvisoAceptado'), 'ok'); cargarEstado(); }
    }

    async function exportarClave() {
        const ok = await descargar('POST', '/api/correo/clave/exportar', { frase: el('cor-clave-frase').value }, 'winlink-clave-buzon.clave');
        if (ok) { mensaje(t('Cor_Msg_ClaveExportada'), 'ok'); }
    }

    async function importarClave() {
        const fichero = el('cor-clave-fichero').files[0];
        if (!fichero) { mensaje(t('Cor_Msg_FaltaFichero'), 'error'); return; }
        const base64 = await leerBase64(fichero);
        const r = await api('POST', '/api/correo/clave/importar', { frase: el('cor-clave-frase').value, copiaBase64: base64 });
        mensaje(r.ok ? t('Cor_Msg_ClaveImportada') : textoDeError(r.datos), r.ok ? 'ok' : 'error');
    }

    async function diagnostico() {
        const ok = await descargar('GET', '/api/correo/diagnostico', undefined, 'winlink-diagnostico.txt');
        if (ok) { mensaje(t('Cor_Msg_DiagnosticoExportado'), 'ok'); }
    }

    // ------------------------------------------------------------------ Notificaciones y hub

    function pitido() {
        try {
            const Contexto = window.AudioContext || window.webkitAudioContext;
            if (!Contexto) { return; }
            const contexto = new Contexto();
            const oscilador = contexto.createOscillator();
            const ganancia = contexto.createGain();
            oscilador.frequency.value = 880;
            ganancia.gain.value = 0.05;
            oscilador.connect(ganancia);
            ganancia.connect(contexto.destination);
            oscilador.start();
            oscilador.stop(contexto.currentTime + 0.18);
            oscilador.onended = function () { contexto.close(); };
        } catch (e) { /* sin audio: el aviso visual basta */ }
    }

    function conectarHub() {
        if (typeof signalR === 'undefined') { return; }
        conexionHub = new signalR.HubConnectionBuilder().withUrl('/hubs/correo').withAutomaticReconnect().build();
        conexionHub.on('Sesion', function (p) {
            const nodo = el('cor-sesion-progreso');
            nodo.hidden = false;
            if (p.fase === 'inicio') { nodo.textContent = t('Cor_Sesion_Cola', p.texto); }
            else if (p.fase === 'mensaje') { nodo.textContent = p.texto; }
            else if (p.fase === 'fin') { nodo.textContent = t('Cor_Sesion_Fin', p.enviados, p.recibidos, traducir('Cor_Resultado_', p.resultado)); }
        });
        conexionHub.on('MensajesNuevos', function (p) {
            if (configuracion && configuracion.notificaciones === false) { return; }
            toast(t('Cor_Notif_Nuevos', p.cantidad));
            if (!configuracion || configuracion.notificacionSonido) { pitido(); }
            cargarEstado();
            if (carpeta === 'Entrada') { listar(); }
        });
        conexionHub.start().catch(function () { /* sin hub: la pagina se refresca al interactuar */ });
    }

    // ------------------------------------------------------------------ Arranque

    async function recuperarBorrador() {
        const r = await api('GET', '/api/correo/mensajes?carpeta=Borradores&tomar=1');
        if (!r.ok || r.datos.length === 0 || hayContenido()) { return; }
        const m = await api('GET', '/api/correo/mensajes/' + r.datos[0].id);
        if (m.ok && !m.datos.contenidoIlegible) {
            await editar(m.datos);
            mostrarPanel('bandeja');
            mensaje(t('Cor_Msg_BorradorRecuperado'), 'aviso');
        }
    }

    function enlazar() {
        document.querySelectorAll('.cor-pestana').forEach(function (p) {
            p.addEventListener('click', function () { mostrarPanel(p.dataset.panel); });
        });
        document.querySelectorAll('.cor-carpeta').forEach(function (b) {
            b.addEventListener('click', function () {
                carpeta = b.dataset.carpeta;
                document.querySelectorAll('.cor-carpeta').forEach(function (o) { o.setAttribute('aria-pressed', o === b ? 'true' : 'false'); });
                listar();
            });
        });
        el('cor-btn-sesion').addEventListener('click', iniciarSesion);
        el('cor-btn-cancelar').addEventListener('click', cancelarSesion);
        el('cor-btn-vaciar').addEventListener('click', vaciarPapelera);
        el('cor-btn-importar').addEventListener('click', function () { el('cor-fichero-importar').click(); });
        el('cor-fichero-importar').addEventListener('change', function (e) { importarFichero(e.target.files[0]); e.target.value = ''; });
        el('cor-buscar').addEventListener('input', function () { window.clearTimeout(temporizadorBusqueda); temporizadorBusqueda = window.setTimeout(listar, 300); });
        el('cor-buscar-cuerpo').addEventListener('change', listar);
        ['cor-r-para', 'cor-r-copia', 'cor-r-asunto', 'cor-r-cuerpo'].forEach(function (id) { el(id).addEventListener('input', marcarSucio); });
        ['cor-r-para', 'cor-r-copia'].forEach(function (id) {
            el(id).addEventListener('input', function () { window.clearTimeout(temporizadorSugerencias); temporizadorSugerencias = window.setTimeout(sugerir, 250); });
        });
        el('cor-r-adjunto').addEventListener('change', function (e) { anadirAdjuntos(Array.from(e.target.files)); });
        el('cor-r-plantilla').addEventListener('change', function (e) { nuevoDesdePlantilla(e.target.value); });
        el('cor-r-guardar').addEventListener('click', guardarBorrador);
        el('cor-r-encolar').addEventListener('click', function () { encolar(false); });
        el('cor-r-nuevo').addEventListener('click', nuevoMensaje);
        el('cor-r-confirmar-si').addEventListener('click', function () { encolar(true); });
        el('cor-r-confirmar-no').addEventListener('click', function () { el('cor-r-confirmar').hidden = true; });
        el('cor-pl-guardar').addEventListener('click', guardarPlantilla);
        el('cor-li-guardar').addEventListener('click', guardarContacto);
        el('cor-se-diagnostico').addEventListener('click', diagnostico);
        el('cor-se-refrescar').addEventListener('click', cargarSesiones);
        el('cor-a-guardar').addEventListener('click', guardarAjustes);
        el('cor-a-probar').addEventListener('click', probar);
        el('cor-a-borrarpass').addEventListener('click', borrarContrasena);
        el('cor-a-huella-si').addEventListener('click', confirmarEjecutable);
        el('cor-a-transporte').addEventListener('change', cargarEstado);
        el('cor-legal-aceptar').addEventListener('click', aceptarAviso);
        el('cor-clave-exportar').addEventListener('click', exportarClave);
        el('cor-clave-importar').addEventListener('click', importarClave);
        window.addEventListener('beforeunload', function () { if (sucio && hayContenido()) { autoguardar(); } });
    }

    async function iniciar() {
        cargarTextos();
        enlazar();
        await pintarAjustes();
        await cargarEstado();
        await cargarPlantillas();
        await listar();
        await recuperarBorrador();
        estimar();
        conectarHub();
    }

    document.addEventListener('DOMContentLoaded', iniciar);

    return { t: t };
})();
