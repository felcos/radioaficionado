'use strict';

/**
 * Emergencias (EmComm): formularios, mensajes con cola y reenvio, registro de red, canales, intercambio y ajustes.
 * Los textos salen del diccionario i18n de la pagina (emg-textos); los colores, de los tokens del tema (--tema-*).
 * Todas las peticiones llevan la cabecera del panel (X-Panel-Rig). Todo contenido se pinta con textContent (nunca como HTML).
 * Lo que se transmite por radio no se cifra; el cifrado solo protege el almacenamiento local.
 */
const Emergencias = (function () {
    const PANELES = ['mensajes', 'red', 'canales', 'intercambio', 'ajustes'];
    const ESTADOS = ['Borrador', 'Pendiente', 'Enviando', 'Entregado', 'Fallido', 'Cancelado', 'Recibido'];
    let textos = {};
    let idioma = 'es';
    let estado = null;
    let formularios = [];
    let definicionActual = null;
    let mensajeActual = null;
    let borradorId = null;
    let sucio = false;
    let guardando = false;
    let temporizadorGuardado = null;
    let temporizadorEstado = null;
    let temporizadorRefresco = null;
    let sesion = null;
    let propuestaLogbook = null;
    let temaPrevio = null;
    let wakeLock = null;
    let conexionHub = null;
    let configuracion = null;
    let recuentoPurga = null;

    function el(id) { return document.getElementById(id); }

    function cargarTextos() {
        const nodo = el('emg-textos');
        if (nodo) {
            try { textos = JSON.parse(nodo.textContent || '{}'); } catch (e) { textos = {}; }
        }
        idioma = (document.documentElement.getAttribute('lang') || 'es').split('-')[0];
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
        const nodo = el('emg-mensaje');
        nodo.textContent = texto;
        nodo.dataset.tipo = tipo || 'info';
        nodo.hidden = !texto;
    }

    function limpiar(nodo) { while (nodo.firstChild) { nodo.removeChild(nodo.firstChild); } }

    function crear(etiqueta, clase, texto) {
        const nodo = document.createElement(etiqueta);
        if (clase) { nodo.className = clase; }
        if (texto !== undefined && texto !== null) { nodo.textContent = texto; }
        return nodo;
    }

    function boton(texto, clase, alPulsar) {
        const b = crear('button', 'btn emg-boton ' + (clase || ''), texto);
        b.type = 'button';
        b.addEventListener('click', alPulsar);
        return b;
    }

    function hora(valor) {
        if (!valor) { return ''; }
        const d = new Date(valor);
        return isNaN(d.getTime()) ? String(valor) : d.toISOString().replace('T', ' ').slice(0, 16) + ' UTC';
    }

    /** Llama a la API local. Lanza un objeto con status, codigo, mensaje, detalle y errores si la respuesta no es correcta. */
    async function api(metodo, ruta, cuerpo, opciones) {
        const cabeceras = { 'X-Panel-Rig': '1' };
        const init = { method: metodo, headers: cabeceras, credentials: 'same-origin' };
        if (cuerpo !== undefined && cuerpo !== null) {
            if (cuerpo instanceof Blob || cuerpo instanceof ArrayBuffer) {
                init.body = cuerpo;
                cabeceras['Content-Type'] = 'application/json';
            } else {
                init.body = JSON.stringify(cuerpo);
                cabeceras['Content-Type'] = 'application/json';
            }
        }
        if (opciones && opciones.keepalive) { init.keepalive = true; }
        const respuesta = await fetch('/api/emergencias/' + ruta, init);
        if (!respuesta.ok) {
            let datos = {};
            try { datos = await respuesta.json(); } catch (e) { datos = {}; }
            const error = new Error(datos.mensaje || String(respuesta.status));
            error.status = respuesta.status;
            error.codigo = datos.codigoMensaje || '';
            error.detalle = datos.detalle || '';
            error.errores = datos.errores || null;
            error.esperar = respuesta.headers.get('Retry-After');
            throw error;
        }
        if (opciones && opciones.blob) {
            return { blob: await respuesta.blob(), nombre: nombreDeCabecera(respuesta.headers.get('Content-Disposition')) };
        }
        if (respuesta.status === 204) { return null; }
        const tipo = respuesta.headers.get('Content-Type') || '';
        return tipo.indexOf('json') >= 0 ? respuesta.json() : respuesta.text();
    }

    function nombreDeCabecera(cabecera) {
        if (!cabecera) { return 'emergencia.txt'; }
        const m = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(cabecera);
        return m ? decodeURIComponent(m[1]) : 'emergencia.txt';
    }

    function textoError(e) {
        if (e && e.codigo && tiene('Emg_Err_' + e.codigo)) {
            let texto = t('Emg_Err_' + e.codigo);
            if (e.detalle && (e.codigo === 'campos_obligatorios' || e.codigo === 'campos_invalidos')) {
                texto += ' ' + describirCampos(e.detalle);
            } else if (e.detalle && e.codigo !== 'canal_fallo') {
                texto += ' (' + e.detalle + ')';
            }
            return texto;
        }
        return (e && e.message) ? e.message : t('Emg_Err_generico');
    }

    function describirCampos(detalle) {
        return String(detalle).split(',').map(function (par) {
            const partes = par.split(':');
            const campo = definicionActual ? definicionActual.campos.find(function (c) { return c.id === partes[0]; }) : null;
            const nombre = campo ? etiqueta(campo.etiqueta, partes[0]) : partes[0];
            return partes[1] && tiene('Emg_Campo_' + partes[1]) ? nombre + ' (' + t('Emg_Campo_' + partes[1]) + ')' : nombre;
        }).join('; ');
    }

    function etiqueta(mapa, respaldo) {
        if (!mapa) { return respaldo || ''; }
        return mapa[idioma] || mapa.es || mapa[Object.keys(mapa)[0]] || respaldo || '';
    }

    // ------------------------------------------------------------------ estado general

    async function cargarEstado() {
        try {
            estado = await api('GET', 'estado');
        } catch (e) {
            if (e.status === 401) { mostrarPin(); return false; }
            if (e.status === 403) { mostrarPin(); return false; }
            mensaje(textoError(e), 'error');
            return false;
        }
        el('emg-aviso-modulo').hidden = !!estado.listo;
        if (!estado.listo) { return false; }
        el('emg-pin').hidden = true;
        el('emg-contenido').hidden = false;
        pintarModos();
        pintarCola();
        pintarCanales();
        pintarRetencion();
        pintarSesionResumen();
        return true;
    }

    function mostrarPin() {
        el('emg-contenido').hidden = true;
        el('emg-pin').hidden = false;
    }

    async function entrarConPin() {
        const pin = el('emg-pin-valor').value;
        try {
            await api('POST', 'acceso/entrar', { pin: pin });
            el('emg-pin-valor').value = '';
            mensaje('', 'info');
            await iniciarContenido();
        } catch (e) {
            if (e.status === 429) {
                mensaje(t('Emg_Err_demasiados_intentos'), 'error');
            } else if (e.status === 403) {
                mensaje(t('Emg_Err_acceso_red_desactivado'), 'error');
            } else {
                mensaje(t('Emg_Err_pin_invalido'), 'error');
            }
        }
    }

    function pintarModos() {
        const modos = estado.modos;
        el('emg-banner-ejercicio').hidden = !modos.ejercicio;
        el('emg-banner-emergencia').hidden = !modos.emergencia;
        const be = el('emg-btn-emergencia');
        be.textContent = modos.emergencia ? t('Emg_Modo_Desactivar') : t('Emg_Modo_Activar');
        be.setAttribute('aria-pressed', modos.emergencia ? 'true' : 'false');
        const bj = el('emg-btn-ejercicio');
        bj.textContent = modos.ejercicio ? t('Emg_Ejercicio_Desactivar') : t('Emg_Ejercicio_Activar');
        bj.setAttribute('aria-pressed', modos.ejercicio ? 'true' : 'false');
        aplicarModoEmergencia(modos);
        [be, bj].forEach(function (b) { b.disabled = estado.local === false; });
    }

    function aplicarModoEmergencia(modos) {
        const raiz = document.documentElement;
        if (modos.emergencia) {
            if (temaPrevio === null) {
                temaPrevio = { tema: raiz.getAttribute('data-tema') || '', esquema: raiz.getAttribute('data-bs-theme') || '' };
            }
            raiz.setAttribute('data-tema', modos.temaModoEmergencia);
            raiz.setAttribute('data-bs-theme', modos.temaModoEmergencia === 'contraste-claro' ? 'light' : 'dark');
            raiz.setAttribute('data-modo-emergencia', '1');
            pedirPantallaEncendida(modos.mantenerPantallaEncendida);
        } else {
            raiz.removeAttribute('data-modo-emergencia');
            if (temaPrevio !== null) {
                raiz.setAttribute('data-tema', temaPrevio.tema);
                raiz.setAttribute('data-bs-theme', temaPrevio.esquema);
                temaPrevio = null;
            }
            soltarPantallaEncendida();
        }
    }

    async function pedirPantallaEncendida(quiere) {
        if (!quiere || !('wakeLock' in navigator) || wakeLock) { return; }
        try {
            wakeLock = await navigator.wakeLock.request('screen');
            wakeLock.addEventListener('release', function () { wakeLock = null; });
        } catch (e) {
            // Sin contexto seguro o sin permiso: el modo funciona igual (degradacion elegante).
            wakeLock = null;
            mensaje(t('Emg_Modo_PantallaNoDisponible'), 'aviso');
        }
    }

    function soltarPantallaEncendida() {
        if (wakeLock) { wakeLock.release().catch(function () { }); wakeLock = null; }
    }

    async function alternarModoEmergencia() {
        if (!estado.modos.emergencia && !estado.modos.avisoAceptado) {
            abrirAviso();
            return;
        }
        await cambiarModoEmergencia(!estado.modos.emergencia);
    }

    async function cambiarModoEmergencia(activo) {
        try {
            await api('POST', 'modo/emergencia', { activo: activo });
            await cargarEstado();
            mensaje(activo ? t('Emg_Modo_Activado') : t('Emg_Modo_Desactivado'), 'ok');
        } catch (e) { mensaje(textoError(e), 'error'); }
    }

    function abrirAviso() {
        const d = el('emg-aviso-dialogo');
        if (typeof d.showModal === 'function') { d.showModal(); } else { d.setAttribute('open', ''); }
    }

    function cerrarAviso() {
        const d = el('emg-aviso-dialogo');
        if (typeof d.close === 'function') { d.close(); } else { d.removeAttribute('open'); }
    }

    async function aceptarAviso() {
        try {
            await api('POST', 'aviso/aceptar');
            cerrarAviso();
            await cambiarModoEmergencia(true);
        } catch (e) { mensaje(textoError(e), 'error'); }
    }

    async function alternarEjercicio() {
        try {
            await api('POST', 'modo/ejercicio', { activo: !estado.modos.ejercicio });
            await cargarEstado();
            await refrescarSesion();
        } catch (e) { mensaje(textoError(e), 'error'); }
    }

    function pintarCola() {
        const caja = el('emg-cola-cuentas');
        limpiar(caja);
        ESTADOS.forEach(function (e) {
            const n = estado.cola && estado.cola[e] ? estado.cola[e] : 0;
            const chip = crear('span', 'emg-etiqueta', t('Emg_Estado_' + e) + ': ' + n);
            caja.appendChild(chip);
        });
        const filtro = el('emg-filtro-estado');
        if (filtro.options.length === 0) {
            const todos = document.createElement('option');
            todos.value = '';
            todos.textContent = t('Emg_Filtro_Todos');
            filtro.appendChild(todos);
            ESTADOS.forEach(function (e) {
                const o = document.createElement('option');
                o.value = e;
                o.textContent = t('Emg_Estado_' + e);
                filtro.appendChild(o);
            });
        }
    }

    function pintarCanales() {
        const lista = el('emg-lista-canales');
        limpiar(lista);
        (estado.canales || []).forEach(function (c) {
            const li = crear('li', 'emg-item');
            li.appendChild(crear('strong', '', t('Emg_Canal_' + c.id)));
            const tipo = c.tipo === 'Manual' ? t('Emg_Canal_TipoManual') : t('Emg_Canal_TipoAutomatico');
            let situacion;
            if (c.tipo === 'Manual') { situacion = t('Emg_Canal_Disponible'); }
            else if (c.pausado) { situacion = t('Emg_Canal_Pausado'); }
            else if (!c.activo) { situacion = t('Emg_Canal_Desactivado'); }
            else if (c.disponible) { situacion = t('Emg_Canal_Disponible'); }
            else { situacion = t('Emg_Canal_NoDisponible'); }
            li.appendChild(crear('span', 'emg-etiqueta', '[' + situacion + '] ' + tipo));
            if (!c.disponible && c.causa) {
                li.appendChild(crear('p', 'emg-nota', traducir('Emg_Causa_', c.causa) + ' ' + traducir('Emg_Accion_', c.accion)));
            }
            if (c.pausado) {
                li.appendChild(boton(t('Emg_Canal_Reanudar'), '', async function () {
                    try { await api('POST', 'canales/' + encodeURIComponent(c.id) + '/reanudar'); await cargarEstado(); } catch (e) { mensaje(textoError(e), 'error'); }
                }));
            }
            lista.appendChild(li);
        });
    }

    function pintarRetencion() {
        const aviso = el('emg-aviso-retencion');
        const lista = estado.retencion || [];
        if (lista.length === 0) { aviso.hidden = true; return; }
        aviso.textContent = t('Emg_Retencion_Aviso', lista.length, lista.map(function (a) { return a.incidente; }).join(', '));
        aviso.hidden = false;
    }

    function pintarSesionResumen() {
        const nodo = el('emg-estado-sesion');
        nodo.textContent = estado.sesionAbierta ? t('Emg_Red_Abierta', estado.sesionAbierta.nombre) : t('Emg_Red_SinSesion');
    }

    // ------------------------------------------------------------------ formularios y editor

    async function cargarFormularios() {
        try {
            formularios = await api('GET', 'formularios?idioma=' + encodeURIComponent(idioma));
        } catch (e) { mensaje(textoError(e), 'error'); formularios = []; }
        const lista = el('emg-lista-formularios');
        limpiar(lista);
        el('emg-formularios-vacio').hidden = formularios.length > 0;
        formularios.forEach(function (f) {
            const li = crear('li', 'emg-item');
            const b = boton(f.titulo, 'emg-boton-formulario', function () { nuevoMensaje(f.codigo); });
            li.appendChild(b);
            li.appendChild(crear('p', 'emg-nota', f.descripcion));
            li.appendChild(crear('p', 'emg-fuente', t('Emg_Formulario_Fuente', f.fuente) + (f.deFabrica ? '' : ' - ' + t('Emg_Formulario_Propio'))));
            lista.appendChild(li);
        });
        const exp = el('emg-form');
        exp.hidden = true;
    }

    async function nuevoMensaje(codigo) {
        await guardarSiHaceFalta();
        mensajeActual = null;
        borradorId = null;
        sucio = false;
        await abrirFormulario(codigo, {});
        configurarAcciones();
    }

    async function abrirFormulario(codigo, valores, soloLectura) {
        try {
            const texto = await api('GET', 'formularios/' + encodeURIComponent(codigo));
            definicionActual = typeof texto === 'string' ? JSON.parse(texto) : texto;
        } catch (e) { mensaje(textoError(e), 'error'); return; }
        const form = el('emg-form');
        limpiar(form);
        el('emg-editor-vacio').hidden = true;
        el('emg-editor-titulo').textContent = etiqueta(definicionActual.titulo, codigo) + (mensajeActual ? ' #' + mensajeActual.numero : '');
        let grupoActual = null;
        let contenedor = form;
        definicionActual.campos.forEach(function (campo) {
            if ((campo.grupo || null) !== grupoActual) {
                grupoActual = campo.grupo || null;
                contenedor = grupoActual ? crear('div', 'emg-grupo') : form;
                if (grupoActual) { form.appendChild(contenedor); }
            }
            contenedor.appendChild(crearCampo(campo, valores[campo.id], !!soloLectura));
        });
        form.hidden = false;
        form.dataset.codigo = codigo;
        el('emg-errores-form').hidden = true;
    }

    function crearCampo(campo, valor, soloLectura) {
        const envoltorio = crear('div', 'emg-campo');
        const id = 'emg-c-' + campo.id;
        const etiquetaCampo = crear('label', '', etiqueta(campo.etiqueta, campo.id) + (campo.obligatorio ? ' *' : ''));
        etiquetaCampo.htmlFor = id;
        let entrada;
        switch (campo.tipo) {
            case 'textoLargo':
                entrada = document.createElement('textarea');
                entrada.rows = 5;
                break;
            case 'numero':
                entrada = document.createElement('input');
                entrada.type = 'number';
                entrada.step = 'any';
                if (campo.minimo !== undefined && campo.minimo !== null) { entrada.min = campo.minimo; }
                if (campo.maximo !== undefined && campo.maximo !== null) { entrada.max = campo.maximo; }
                break;
            case 'fecha': entrada = document.createElement('input'); entrada.type = 'date'; break;
            case 'hora': entrada = document.createElement('input'); entrada.type = 'time'; break;
            case 'fechaHora': entrada = document.createElement('input'); entrada.type = 'datetime-local'; break;
            case 'telefono': entrada = document.createElement('input'); entrada.type = 'tel'; break;
            case 'casilla':
                entrada = document.createElement('input');
                entrada.type = 'checkbox';
                break;
            case 'seleccion':
                entrada = document.createElement('select');
                {
                    const vacia = document.createElement('option');
                    vacia.value = '';
                    vacia.textContent = t('Emg_Campo_Elegir');
                    entrada.appendChild(vacia);
                    (campo.opciones || []).forEach(function (o) {
                        const op = document.createElement('option');
                        op.value = o.valor;
                        op.textContent = etiqueta(o.etiqueta, o.valor);
                        entrada.appendChild(op);
                    });
                }
                break;
            default:
                entrada = document.createElement('input');
                entrada.type = 'text';
                if (campo.tipo === 'indicativo') { entrada.setAttribute('autocapitalize', 'characters'); entrada.autocomplete = 'off'; }
        }
        entrada.id = id;
        entrada.name = campo.id;
        entrada.dataset.campo = campo.id;
        entrada.className = campo.tipo === 'casilla' ? 'emg-casilla-entrada' : 'form-control emg-entrada';
        if (campo.longitudMaxima && campo.tipo !== 'casilla') { entrada.maxLength = campo.longitudMaxima; }
        if (campo.obligatorio) { entrada.setAttribute('aria-required', 'true'); }
        let inicial = valor;
        if ((inicial === undefined || inicial === null) && campo.predeterminado) { inicial = campo.predeterminado; }
        if (inicial !== undefined && inicial !== null) {
            if (campo.tipo === 'casilla') { entrada.checked = String(inicial) === 'true'; } else { entrada.value = inicial; }
        }
        if (soloLectura) { entrada.disabled = true; }
        entrada.addEventListener('input', function () { sucio = true; marcarGuardado(t('Emg_Guardado_Pendiente')); });
        entrada.addEventListener('change', function () { sucio = true; });
        if (campo.ayuda) {
            const ayuda = crear('small', 'emg-ayuda', etiqueta(campo.ayuda, ''));
            ayuda.id = id + '-ayuda';
            entrada.setAttribute('aria-describedby', ayuda.id);
            envoltorio.appendChild(etiquetaCampo);
            envoltorio.appendChild(entrada);
            envoltorio.appendChild(ayuda);
            return envoltorio;
        }
        envoltorio.appendChild(etiquetaCampo);
        envoltorio.appendChild(entrada);
        return envoltorio;
    }

    function leerCampos() {
        const valores = {};
        el('emg-form').querySelectorAll('[data-campo]').forEach(function (entrada) {
            if (entrada.type === 'checkbox') {
                if (entrada.checked) { valores[entrada.dataset.campo] = 'true'; }
            } else if (entrada.value.trim() !== '') {
                valores[entrada.dataset.campo] = entrada.value.trim();
            }
        });
        return valores;
    }

    function marcarGuardado(texto) { el('emg-estado-guardado').textContent = texto; }

    async function guardarBorrador() {
        const form = el('emg-form');
        if (form.hidden || guardando || (mensajeActual && mensajeActual.estado !== 'Borrador')) { return mensajeActual; }
        const campos = leerCampos();
        if (!borradorId && Object.keys(campos).length === 0) { return null; }
        guardando = true;
        marcarGuardado(t('Emg_Guardando'));
        try {
            const m = await api('POST', 'mensajes', { id: borradorId, formulario: form.dataset.codigo, campos: campos });
            borradorId = m.id;
            mensajeActual = m;
            sucio = false;
            el('emg-editor-titulo').textContent = etiqueta(definicionActual.titulo, m.formulario) + ' #' + m.numero;
            marcarGuardado(t('Emg_Guardado_A', new Date().toISOString().slice(11, 19) + ' UTC'));
            return m;
        } catch (e) {
            marcarGuardado(t('Emg_Guardado_Error'));
            const caja = el('emg-errores-form');
            caja.textContent = textoError(e);
            caja.hidden = false;
            return null;
        } finally {
            guardando = false;
        }
    }

    async function guardarSiHaceFalta() { if (sucio) { await guardarBorrador(); } }

    function iniciarAutoguardado() {
        if (temporizadorGuardado) { clearInterval(temporizadorGuardado); }
        const segundos = Math.max(1, (estado && estado.autoguardadoSegundos) || 5);
        temporizadorGuardado = setInterval(function () { if (sucio) { guardarBorrador(); } }, segundos * 1000);
    }

    async function marcarListo() {
        const guardado = await guardarBorrador();
        const id = guardado ? guardado.id : borradorId;
        if (!id) { return; }
        const caja = el('emg-errores-form');
        try {
            const m = await api('POST', 'mensajes/' + id + '/listo');
            caja.hidden = true;
            mensaje(t('Emg_Mensaje_EnCola', m.numero), 'ok');
            await abrirMensaje(m.id);
            await refrescarLista();
            await cargarEstado();
        } catch (e) {
            caja.textContent = textoError(e);
            caja.hidden = false;
        }
    }

    function configurarAcciones() {
        const caja = el('emg-acciones');
        limpiar(caja);
        el('emg-entregas').hidden = true;
        el('emg-voz').hidden = true;
        caja.hidden = false;
        caja.appendChild(boton(t('Emg_Btn_GuardarBorrador'), '', function () { guardarBorrador(); }));
        caja.appendChild(boton(t('Emg_Btn_Listo'), 'btn-primary', marcarListo));
        caja.appendChild(boton(t('Emg_Btn_Descartar'), '', descartarEditor));
    }

    async function descartarEditor() {
        if (borradorId) {
            try { await api('POST', 'mensajes/' + borradorId + '/cancelar'); } catch (e) { mensaje(textoError(e), 'error'); }
        }
        cerrarEditor();
        await refrescarLista();
        await cargarEstado();
    }

    function cerrarEditor() {
        borradorId = null;
        mensajeActual = null;
        sucio = false;
        el('emg-form').hidden = true;
        el('emg-acciones').hidden = true;
        el('emg-entregas').hidden = true;
        el('emg-voz').hidden = true;
        el('emg-editor-vacio').hidden = false;
        el('emg-editor-titulo').textContent = t('Emg_Editor_Titulo');
        marcarGuardado('');
    }

    async function abrirMensaje(id) {
        await guardarSiHaceFalta();
        let datos;
        try { datos = await api('GET', 'mensajes/' + id); } catch (e) { mensaje(textoError(e), 'error'); return; }
        const m = datos.mensaje;
        mensajeActual = m;
        borradorId = m.estado === 'Borrador' ? m.id : null;
        sucio = false;
        if (m.contenidoIlegible) {
            cerrarEditor();
            mensaje(t('Emg_Err_contenido_ilegible'), 'error');
            return;
        }
        await abrirFormulario(m.formulario, m.campos, m.estado !== 'Borrador');
        borradorId = m.estado === 'Borrador' ? m.id : null;
        configurarAccionesMensaje(m, datos.entregas);
    }

    function configurarAccionesMensaje(m, entregas) {
        const caja = el('emg-acciones');
        limpiar(caja);
        caja.hidden = false;
        el('emg-voz').hidden = true;
        const resumen = crear('p', 'emg-nota', '[' + t('Emg_Estado_' + m.estado) + '] ' + (m.ejercicio ? t('Emg_Ejercicio_Marca') + ' ' : '') + (m.confirmadoPorOperador ? t('Emg_ConfirmadoOperador') : ''));
        caja.appendChild(resumen);
        const accion = function (texto, ruta, clase, alTerminar) {
            return boton(texto, clase || '', async function () {
                try {
                    await api('POST', 'mensajes/' + m.id + '/' + ruta);
                    await refrescarLista();
                    await cargarEstado();
                    if (alTerminar) { alTerminar(); } else { await abrirMensaje(m.id); }
                } catch (e) { mensaje(textoError(e), 'error'); }
            });
        };
        if (m.estado === 'Borrador') {
            caja.appendChild(boton(t('Emg_Btn_GuardarBorrador'), '', function () { guardarBorrador(); }));
            caja.appendChild(boton(t('Emg_Btn_Listo'), 'btn-primary', marcarListo));
            caja.appendChild(accion(t('Emg_Btn_Cancelar'), 'cancelar', '', cerrarEditor));
        }
        if (m.estado === 'Pendiente' || m.estado === 'Fallido') {
            caja.appendChild(accion(t('Emg_Btn_Reabrir'), 'reabrir'));
            caja.appendChild(accion(t('Emg_Btn_Cancelar'), 'cancelar', '', cerrarEditor));
        }
        if (m.estado === 'Fallido') {
            caja.appendChild(accion(t('Emg_Btn_Reintentar'), 'reintentar'));
        }
        if (m.estado === 'Pendiente' || m.estado === 'Fallido' || m.estado === 'Enviando') {
            anadirSalidasManuales(caja, m);
        }
        if (m.estado === 'Pendiente' && m.ejercicio) {
            (estado.canales || []).filter(function (c) { return c.tipo === 'Automatico' && c.esReal && c.activo; }).forEach(function (c) {
                caja.appendChild(boton(t('Emg_Ejercicio_PermitirReal', t('Emg_Canal_' + c.id)), '', async function () {
                    if (!window.confirm(t('Emg_Ejercicio_ConfirmarReal', t('Emg_Canal_' + c.id)))) { return; }
                    try { await api('POST', 'mensajes/' + m.id + '/confirmar-envio-real', { canal: c.id }); mensaje(t('Emg_Ejercicio_RealConfirmado'), 'aviso'); } catch (e) { mensaje(textoError(e), 'error'); }
                }));
            });
        }
        if (m.direccion === 'Entrante') {
            caja.appendChild(crear('p', 'emg-nota', t('Emg_Responder_Ayuda')));
        }
        const cajaEntregas = el('emg-entregas');
        limpiar(cajaEntregas);
        if (entregas && entregas.length > 0) {
            cajaEntregas.appendChild(crear('h4', '', t('Emg_Entregas_Titulo')));
            entregas.forEach(function (e) {
                const texto = hora(e.fecha) + ' ' + (e.canal ? t('Emg_Canal_' + e.canal) + ' ' : '') + traducir('Emg_Entrega_', e.estado)
                    + (e.motivo ? ' (' + traducir('Emg_Motivo_', e.motivo) + ')' : '');
                cajaEntregas.appendChild(crear('p', 'emg-nota', texto));
            });
            cajaEntregas.hidden = false;
        } else {
            cajaEntregas.hidden = true;
        }
    }

    function anadirSalidasManuales(caja, m) {
        caja.appendChild(crear('h4', '', t('Emg_Manual_Titulo')));
        caja.appendChild(crear('p', 'emg-nota', t('Emg_Manual_Ayuda')));
        ['fichero', 'impresion', 'voz'].forEach(function (canal) {
            caja.appendChild(boton(t('Emg_Manual_Preparar_' + canal), '', function () { prepararSalida(m, canal); }));
        });
        const etiquetaSel = crear('label', '', t('Emg_Manual_CanalEntrega'));
        etiquetaSel.htmlFor = 'emg-manual-canal';
        const sel = document.createElement('select');
        sel.id = 'emg-manual-canal';
        sel.className = 'form-select';
        ['fichero', 'impresion', 'voz'].forEach(function (c) {
            const o = document.createElement('option');
            o.value = c;
            o.textContent = t('Emg_Canal_' + c);
            sel.appendChild(o);
        });
        caja.appendChild(etiquetaSel);
        caja.appendChild(sel);
        caja.appendChild(boton(t('Emg_Manual_Confirmar'), 'btn-primary', async function () {
            try {
                await api('POST', 'mensajes/' + m.id + '/confirmar', { canal: sel.value });
                mensaje(t('Emg_Manual_Confirmado'), 'ok');
                await refrescarLista();
                await cargarEstado();
                await abrirMensaje(m.id);
            } catch (e) { mensaje(textoError(e), 'error'); }
        }));
    }

    async function prepararSalida(m, canal) {
        try {
            const r = await api('POST', 'mensajes/' + m.id + '/salida/' + canal + '?idioma=' + encodeURIComponent(idioma), null, { blob: true });
            if (canal === 'voz') {
                const texto = await r.blob.text();
                const caja = el('emg-voz');
                caja.textContent = texto;
                caja.hidden = false;
                caja.focus();
                return;
            }
            const url = URL.createObjectURL(r.blob);
            if (canal === 'impresion') {
                window.open(url, '_blank', 'noopener');
                mensaje(t('Emg_Manual_ImpresionAbierta'), 'info');
            } else {
                const a = document.createElement('a');
                a.href = url;
                a.download = r.nombre;
                document.body.appendChild(a);
                a.click();
                document.body.removeChild(a);
                mensaje(t('Emg_Manual_FicheroListo'), 'info');
            }
            setTimeout(function () { URL.revokeObjectURL(url); }, 60000);
        } catch (e) { mensaje(textoError(e), 'error'); }
    }

    async function refrescarLista() {
        const lista = el('emg-lista-mensajes');
        el('emg-mensajes-cargando').hidden = false;
        const params = [];
        if (el('emg-filtro-estado').value) { params.push('estado=' + encodeURIComponent(el('emg-filtro-estado').value)); }
        if (el('emg-filtro-sentido').value) { params.push('direccion=' + encodeURIComponent(el('emg-filtro-sentido').value)); }
        let resumenes = [];
        try { resumenes = await api('GET', 'mensajes' + (params.length ? '?' + params.join('&') : '')); } catch (e) { mensaje(textoError(e), 'error'); }
        el('emg-mensajes-cargando').hidden = true;
        limpiar(lista);
        el('emg-mensajes-vacio').hidden = resumenes.length > 0;
        resumenes.forEach(function (r) {
            const li = crear('li', 'emg-item');
            const texto = '[' + t('Emg_Estado_' + r.estado) + '] #' + r.numero + ' ' + r.formulario + ' - ' + hora(r.actualizado)
                + (r.ejercicio ? ' ' + t('Emg_Ejercicio_Marca') : '') + (r.direccion === 'Entrante' && !r.leido ? ' ' + t('Emg_NoLeido') : '');
            li.appendChild(boton(texto, 'emg-boton-fila', function () { abrirMensaje(r.id); }));
            lista.appendChild(li);
        });
    }

    // ------------------------------------------------------------------ red

    async function refrescarSesion() {
        sesion = estado && estado.sesionAbierta ? estado.sesionAbierta : null;
        el('emg-red-abrir').hidden = !!sesion;
        el('emg-red-activa').hidden = !sesion;
        if (!sesion) { return; }
        el('emg-red-titulo').textContent = t('Emg_Red_Abierta', sesion.nombre) + ' - ' + (sesion.canal || '') + ' ' + (sesion.modo || '') + (sesion.ejercicio ? ' ' + t('Emg_Ejercicio_Marca') : '');
        try {
            const datos = await api('GET', 'sesiones/' + sesion.id);
            const e = datos.estadisticas;
            const caja = el('emg-red-estadisticas');
            limpiar(caja);
            [t('Emg_Stats_Estaciones', e.estaciones), t('Emg_Stats_ConTrafico', e.conTrafico), t('Emg_Stats_Salientes', e.mensajesSalientes), t('Emg_Stats_Entrantes', e.mensajesEntrantes),
                t('Emg_Stats_Entregados', e.entregados), t('Emg_Stats_Anotaciones', e.anotaciones), t('Emg_Stats_Duracion', Math.floor(e.duracionSegundos / 60))].forEach(function (texto) {
                caja.appendChild(crear('span', 'emg-etiqueta', texto));
            });
        } catch (e) { mensaje(textoError(e), 'error'); }
        await pintarCheckIns();
        await pintarTrafico();
    }

    async function abrirSesion() {
        try {
            await api('POST', 'sesiones', {
                nombre: el('emg-red-nombre').value, canal: el('emg-red-canal').value, modo: el('emg-red-modo').value,
                estacionControl: el('emg-red-control').value, incidente: el('emg-red-incidente').value
            });
            mensaje(t('Emg_Red_Abierta_Ok'), 'ok');
            await cargarEstado();
            await refrescarSesion();
        } catch (e) { mensaje(textoError(e), 'error'); }
    }

    async function cerrarSesion() {
        if (!sesion || !window.confirm(t('Emg_Red_ConfirmarCerrar'))) { return; }
        try {
            const r = await api('POST', 'sesiones/' + sesion.id + '/cerrar');
            mensaje(t('Emg_Red_Cerrada', r.estadisticas.estaciones, r.estadisticas.mensajesSalientes + r.estadisticas.mensajesEntrantes), 'ok');
            await cargarEstado();
            await refrescarSesion();
            await cargarSesionesExportables();
        } catch (e) { mensaje(textoError(e), 'error'); }
    }

    async function registrarCheckIn() {
        if (!sesion) { return; }
        try {
            const r = await api('POST', 'sesiones/' + sesion.id + '/checkins', {
                indicativo: el('emg-ci-indicativo').value, nombre: el('emg-ci-nombre').value, lugar: el('emg-ci-lugar').value,
                estado: el('emg-ci-estado').value, traeTrafico: el('emg-ci-trafico').checked, notas: el('emg-ci-notas').value
            });
            mensaje(r.esNuevo ? t('Emg_CheckIn_Registrado', r.checkIn.indicativo) : t('Emg_CheckIn_Actualizado', r.checkIn.indicativo), 'ok');
            ['emg-ci-indicativo', 'emg-ci-nombre', 'emg-ci-lugar', 'emg-ci-notas'].forEach(function (id) { el(id).value = ''; });
            el('emg-ci-trafico').checked = false;
            el('emg-ci-indicativo').focus();
            propuestaLogbook = r.propuestaLogbook;
            el('emg-logbook-propuesta').hidden = !propuestaLogbook;
            if (propuestaLogbook) { el('emg-logbook-texto').textContent = t('Emg_Logbook_Propuesta', propuestaLogbook.indicativo, propuestaLogbook.frecuencia, propuestaLogbook.modo); }
            await refrescarSesion();
        } catch (e) { mensaje(textoError(e), 'error'); }
    }

    async function confirmarLogbook() {
        if (!propuestaLogbook) { return; }
        try {
            await api('POST', 'logbook/confirmar', propuestaLogbook);
            mensaje(t('Emg_Logbook_Registrado'), 'ok');
        } catch (e) { mensaje(e.codigo && tiene('Emg_Err_' + e.codigo) ? t('Emg_Err_' + e.codigo) : textoError(e), 'error'); }
        propuestaLogbook = null;
        el('emg-logbook-propuesta').hidden = true;
    }

    async function pintarCheckIns() {
        const lista = el('emg-lista-checkins');
        limpiar(lista);
        let datos = [];
        try { datos = await api('GET', 'sesiones/' + sesion.id + '/checkins'); } catch (e) { mensaje(textoError(e), 'error'); }
        el('emg-checkins-vacio').hidden = datos.length > 0;
        datos.forEach(function (c) {
            const li = crear('li', 'emg-item');
            li.textContent = hora(c.hora) + ' - ' + c.indicativo + (c.nombre ? ' (' + c.nombre + ')' : '') + (c.lugar ? ' - ' + c.lugar : '') + ' - [' + t('Emg_Estado_' + c.estado) + ']'
                + (c.traeTrafico ? ' - ' + t('Emg_CheckIn_TraeTrafico') : '') + (c.historialHoras.length > 1 ? ' - ' + t('Emg_CheckIn_Veces', c.historialHoras.length) : '');
            lista.appendChild(li);
        });
    }

    async function anotarTrafico() {
        if (!sesion) { return; }
        try {
            await api('POST', 'sesiones/' + sesion.id + '/trafico', { descripcion: el('emg-tr-descripcion').value });
            el('emg-tr-descripcion').value = '';
            await pintarTrafico();
        } catch (e) { mensaje(textoError(e), 'error'); }
    }

    async function pintarTrafico() {
        const lista = el('emg-lista-trafico');
        limpiar(lista);
        let datos = [];
        try { datos = await api('GET', 'sesiones/' + sesion.id + '/trafico'); } catch (e) { mensaje(textoError(e), 'error'); }
        el('emg-trafico-vacio').hidden = datos.length > 0;
        datos.forEach(function (x) { lista.appendChild(crear('li', 'emg-item', hora(x.hora) + ' - ' + x.descripcion)); });
    }

    async function verIcs309() {
        if (!sesion) { return; }
        const lista = el('emg-lista-ics309');
        limpiar(lista);
        try {
            const lineas = await api('GET', 'sesiones/' + sesion.id + '/registro-comunicaciones?idioma=' + encodeURIComponent(idioma));
            lineas.forEach(function (l) { lista.appendChild(crear('li', 'emg-item', hora(l.hora) + ' [' + traducir('Emg_Ics309_', l.tipo) + '] ' + l.descripcion)); });
            lista.hidden = false;
        } catch (e) { mensaje(textoError(e), 'error'); }
    }

    // ------------------------------------------------------------------ intercambio

    async function cargarSesionesExportables() {
        const sel = el('emg-exp-sesion');
        limpiar(sel);
        let lista = [];
        try { lista = await api('GET', 'sesiones'); } catch (e) { lista = []; }
        el('emg-exp-vacio').hidden = lista.length > 0;
        lista.forEach(function (s) {
            const o = document.createElement('option');
            o.value = s.id;
            o.textContent = s.nombre + ' - ' + hora(s.inicio) + (s.ejercicio ? ' ' + t('Emg_Ejercicio_Marca') : '') + (s.fin ? '' : ' (' + t('Emg_Red_AbiertaEtiqueta') + ')');
            sel.appendChild(o);
        });
    }

    async function exportar(formato) {
        const id = el('emg-exp-sesion').value;
        if (!id) { mensaje(t('Emg_Exportar_SinSesiones'), 'aviso'); return; }
        if (!window.confirm(t('Emg_Exportar_Confirmar'))) { return; }
        try {
            const r = await api('GET', 'sesiones/' + id + '/exportar?formato=' + formato + '&idioma=' + encodeURIComponent(idioma), null, { blob: true });
            const url = URL.createObjectURL(r.blob);
            if (formato === 'html') {
                window.open(url, '_blank', 'noopener');
            } else {
                const a = document.createElement('a');
                a.href = url;
                a.download = r.nombre;
                document.body.appendChild(a);
                a.click();
                document.body.removeChild(a);
            }
            setTimeout(function () { URL.revokeObjectURL(url); }, 60000);
        } catch (e) { mensaje(textoError(e), 'error'); }
    }

    async function importar() {
        const fichero = el('emg-imp-fichero').files[0];
        const salida = el('emg-imp-resultado');
        if (!fichero) { salida.textContent = t('Emg_Importar_SinFichero'); return; }
        if (fichero.size > 5 * 1024 * 1024) { salida.textContent = t('Emg_Err_paquete_demasiado_grande'); return; }
        try {
            const r = await api('POST', 'importar', fichero);
            salida.textContent = t('Emg_Importar_Resultado', r.mensajesNuevos, r.mensajesDuplicados, r.checkIns);
            await refrescarLista();
            await cargarEstado();
            await cargarSesionesExportables();
        } catch (e) { salida.textContent = textoError(e); }
    }

    // ------------------------------------------------------------------ ajustes

    async function cargarAjustes() {
        const solo = el('emg-ajustes-solo-local');
        const contenido = el('emg-ajustes-contenido');
        try {
            configuracion = await api('GET', 'configuracion');
        } catch (e) {
            solo.hidden = false;
            contenido.hidden = true;
            return;
        }
        solo.hidden = true;
        contenido.hidden = false;
        el('emg-aj-winlink').checked = !!configuracion.canalesActivos.winlink;
        el('emg-aj-aprs').checked = !!configuracion.canalesActivos.aprs;
        el('emg-aj-destinos-winlink').value = (configuracion.destinosWinlink || []).join('; ');
        el('emg-aj-destino-aprs').value = configuracion.destinoAprs || '';
        el('emg-aj-cifrar').checked = !!configuracion.cifrarContenido;
        el('emg-aj-retencion').value = configuracion.retencionDias;
        el('emg-aj-incidente').value = configuracion.incidentePredeterminado;
        el('emg-aj-backup').checked = !!configuracion.incluirEnBackup;
        el('emg-aj-logbook').checked = !!configuracion.checkInsEnLogbook;
        el('emg-aj-suspender').checked = !!configuracion.suspenderTareasSecundarias;
        el('emg-aj-pantalla').checked = !!configuracion.mantenerPantallaEncendida;
        el('emg-aj-tema').value = configuracion.temaModoEmergencia;
        el('emg-aj-autoguardado').value = configuracion.autoguardadoSegundos;
        el('emg-aj-enviando-max').value = configuracion.tiempoMaximoEnviandoSegundos || 1800;
        el('emg-aj-red').checked = !!configuracion.accesoRedLocalActivo;
        el('emg-aj-caducidad').value = configuracion.caducidadPinHoras;
        await pintarDispositivos();
    }

    async function guardarAjustes() {
        if (!configuracion) { return; }
        const nueva = JSON.parse(JSON.stringify(configuracion));
        nueva.canalesActivos.winlink = el('emg-aj-winlink').checked;
        nueva.canalesActivos.aprs = el('emg-aj-aprs').checked;
        nueva.destinosWinlink = el('emg-aj-destinos-winlink').value.split(/[;,]/).map(function (x) { return x.trim(); }).filter(function (x) { return x.length > 0; });
        nueva.destinoAprs = el('emg-aj-destino-aprs').value;
        nueva.cifrarContenido = el('emg-aj-cifrar').checked;
        nueva.retencionDias = parseInt(el('emg-aj-retencion').value, 10) || 90;
        nueva.incidentePredeterminado = el('emg-aj-incidente').value;
        nueva.incluirEnBackup = el('emg-aj-backup').checked;
        nueva.checkInsEnLogbook = el('emg-aj-logbook').checked;
        nueva.suspenderTareasSecundarias = el('emg-aj-suspender').checked;
        nueva.mantenerPantallaEncendida = el('emg-aj-pantalla').checked;
        nueva.temaModoEmergencia = el('emg-aj-tema').value;
        nueva.autoguardadoSegundos = parseInt(el('emg-aj-autoguardado').value, 10) || 5;
        nueva.tiempoMaximoEnviandoSegundos = parseInt(el('emg-aj-enviando-max').value, 10) || 1800;
        nueva.accesoRedLocalActivo = el('emg-aj-red').checked;
        nueva.caducidadPinHoras = parseInt(el('emg-aj-caducidad').value, 10) || 12;
        try {
            const r = await api('PUT', 'configuracion', nueva);
            configuracion = r.configuracion;
            mensaje(t('Emg_Ajustes_Guardado'), 'ok');
            await cargarEstado();
            iniciarAutoguardado();
        } catch (e) { mensaje(textoError(e), 'error'); }
    }

    async function pintarDispositivos() {
        const lista = el('emg-lista-dispositivos');
        limpiar(lista);
        let datos = [];
        try { datos = await api('GET', 'dispositivos'); } catch (e) { datos = []; }
        el('emg-dispositivos-vacio').hidden = datos.length > 0;
        datos.forEach(function (d) {
            const li = crear('li', 'emg-item');
            const vigente = !d.revocado && new Date(d.caduca) > new Date();
            li.appendChild(crear('span', '', d.nombre + ' - ' + t('Emg_Dispositivos_Caduca', hora(d.caduca)) + ' [' + (d.revocado ? t('Emg_Dispositivos_Revocado') : vigente ? t('Emg_Dispositivos_Vigente') : t('Emg_Dispositivos_Caducado')) + ']'));
            if (!d.revocado) {
                li.appendChild(boton(t('Emg_Dispositivos_Revocar'), '', async function () {
                    try { await api('POST', 'dispositivos/' + d.id + '/revocar'); await pintarDispositivos(); } catch (e) { mensaje(textoError(e), 'error'); }
                }));
            }
            lista.appendChild(li);
        });
    }

    async function crearDispositivo() {
        try {
            const r = await api('POST', 'dispositivos', { nombre: el('emg-dis-nombre').value, digitos: 6 });
            el('emg-dis-pin-valor').textContent = r.pin;
            el('emg-dis-pin').hidden = false;
            el('emg-dis-nombre').value = '';
            await pintarDispositivos();
        } catch (e) { mensaje(textoError(e), 'error'); }
    }

    function criterioPurga() {
        const alcance = el('emg-pur-alcance').value;
        const c = { ejercicio: alcance === 'ejercicio' ? true : alcance === 'real' ? false : null, antes: null };
        if (el('emg-pur-antes').value) { c.antes = new Date(el('emg-pur-antes').value + 'T00:00:00Z').toISOString(); }
        return c;
    }

    async function contarPurga() {
        const c = criterioPurga();
        const params = [];
        if (c.ejercicio !== null) { params.push('ejercicio=' + c.ejercicio); }
        if (c.antes) { params.push('antes=' + encodeURIComponent(c.antes)); }
        try {
            recuentoPurga = await api('GET', 'retencion/recuento' + (params.length ? '?' + params.join('&') : ''));
            el('emg-pur-recuento').textContent = t('Emg_Retencion_Recuento', recuentoPurga.mensajes, recuentoPurga.sesiones, recuentoPurga.checkIns, recuentoPurga.trafico);
            el('emg-pur-purgar').disabled = recuentoPurga.total === 0;
        } catch (e) { mensaje(textoError(e), 'error'); }
    }

    async function purgar() {
        if (!recuentoPurga || !window.confirm(t('Emg_Retencion_Confirmar', recuentoPurga.total))) { return; }
        const c = criterioPurga();
        try {
            const r = await api('POST', 'retencion/purgar', { ejercicio: c.ejercicio, antes: c.antes, totalConfirmado: recuentoPurga.total });
            mensaje(t('Emg_Retencion_Purgado', r.total), 'ok');
            recuentoPurga = null;
            el('emg-pur-purgar').disabled = true;
            el('emg-pur-recuento').textContent = '';
            await refrescarLista();
            await cargarEstado();
        } catch (e) { mensaje(textoError(e), 'error'); }
    }

    async function exportarClave() {
        try {
            const r = await api('POST', 'clave/exportar', { frase: el('emg-clave-frase').value }, { blob: true });
            const url = URL.createObjectURL(r.blob);
            const a = document.createElement('a');
            a.href = url;
            a.download = r.nombre;
            document.body.appendChild(a);
            a.click();
            document.body.removeChild(a);
            setTimeout(function () { URL.revokeObjectURL(url); }, 60000);
            mensaje(t('Emg_Clave_Exportada'), 'ok');
        } catch (e) { mensaje(textoError(e), 'error'); }
    }

    async function importarClave() {
        const fichero = el('emg-clave-fichero').files[0];
        if (!fichero) { mensaje(t('Emg_Clave_SinFichero'), 'aviso'); return; }
        const bytes = new Uint8Array(await fichero.arrayBuffer());
        let binario = '';
        bytes.forEach(function (b) { binario += String.fromCharCode(b); });
        try {
            await api('POST', 'clave/importar', { frase: el('emg-clave-frase').value, copiaBase64: btoa(binario) });
            mensaje(t('Emg_Clave_Importada'), 'ok');
        } catch (e) { mensaje(e.codigo === 'frase_incorrecta' ? t('Emg_Err_frase_incorrecta') : textoError(e), 'error'); }
    }

    // ------------------------------------------------------------------ pestanas, hub y arranque

    function mostrarPanel(nombre) {
        PANELES.forEach(function (p) {
            const visible = p === nombre;
            el('emg-pan-' + p).hidden = !visible;
            el('emg-tab-' + p).setAttribute('aria-selected', visible ? 'true' : 'false');
        });
        if (nombre === 'red') { refrescarSesion(); }
        if (nombre === 'canales') { cargarEstado(); }
        if (nombre === 'intercambio') { cargarSesionesExportables(); }
        if (nombre === 'ajustes') { cargarAjustes(); }
    }

    function conectarHub() {
        if (typeof signalR === 'undefined' || conexionHub) { return; }
        conexionHub = new signalR.HubConnectionBuilder().withUrl('/hubs/emergencias').withAutomaticReconnect().build();
        conexionHub.on('Aviso', function () {
            clearTimeout(temporizadorRefresco);
            temporizadorRefresco = setTimeout(function () { cargarEstado().then(refrescarLista); }, 400);
        });
        conexionHub.start().catch(function () { /* Sin hub: el sondeo periodico mantiene la pantalla al dia. */ });
    }

    function enlazar() {
        PANELES.forEach(function (p) { el('emg-tab-' + p).addEventListener('click', function () { mostrarPanel(p); }); });
        el('emg-btn-emergencia').addEventListener('click', alternarModoEmergencia);
        el('emg-btn-ejercicio').addEventListener('click', alternarEjercicio);
        el('emg-aviso-aceptar').addEventListener('click', aceptarAviso);
        el('emg-aviso-cancelar').addEventListener('click', cerrarAviso);
        el('emg-pin-entrar').addEventListener('click', entrarConPin);
        el('emg-pin-valor').addEventListener('keydown', function (ev) { if (ev.key === 'Enter') { entrarConPin(); } });
        el('emg-filtro-estado').addEventListener('change', refrescarLista);
        el('emg-filtro-sentido').addEventListener('change', refrescarLista);
        el('emg-red-btn-abrir').addEventListener('click', abrirSesion);
        el('emg-red-btn-cerrar').addEventListener('click', cerrarSesion);
        el('emg-ci-btn').addEventListener('click', registrarCheckIn);
        el('emg-ci-indicativo').addEventListener('keydown', function (ev) { if (ev.key === 'Enter') { registrarCheckIn(); } });
        el('emg-logbook-confirmar').addEventListener('click', confirmarLogbook);
        el('emg-logbook-descartar').addEventListener('click', function () { propuestaLogbook = null; el('emg-logbook-propuesta').hidden = true; });
        el('emg-tr-btn').addEventListener('click', anotarTrafico);
        el('emg-btn-ics309').addEventListener('click', verIcs309);
        document.querySelectorAll('[data-exportar]').forEach(function (b) { b.addEventListener('click', function () { exportar(b.dataset.exportar); }); });
        el('emg-imp-btn').addEventListener('click', importar);
        el('emg-aj-guardar').addEventListener('click', guardarAjustes);
        el('emg-dis-crear').addEventListener('click', crearDispositivo);
        el('emg-pur-contar').addEventListener('click', contarPurga);
        el('emg-pur-purgar').addEventListener('click', purgar);
        el('emg-clave-exportar').addEventListener('click', exportarClave);
        el('emg-clave-importar').addEventListener('click', importarClave);
        window.addEventListener('pagehide', function () {
            if (sucio && borradorId) {
                api('POST', 'mensajes', { id: borradorId, formulario: el('emg-form').dataset.codigo, campos: leerCampos() }, { keepalive: true }).catch(function () { });
            }
        });
        document.addEventListener('visibilitychange', function () {
            if (document.visibilityState === 'visible' && estado && estado.modos && estado.modos.emergencia) { pedirPantallaEncendida(estado.modos.mantenerPantallaEncendida); }
        });
    }

    async function iniciarContenido() {
        const listo = await cargarEstado();
        if (!listo) { return; }
        await cargarFormularios();
        await refrescarLista();
        await refrescarSesion();
        iniciarAutoguardado();
        conectarHub();
        if (temporizadorEstado) { clearInterval(temporizadorEstado); }
        temporizadorEstado = setInterval(function () { cargarEstado(); }, 15000);
    }

    async function iniciar() {
        cargarTextos();
        enlazar();
        await iniciarContenido();
    }

    document.addEventListener('DOMContentLoaded', iniciar);
    return { iniciar: iniciar };
})();
