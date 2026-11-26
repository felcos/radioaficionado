// ra-componentes.js: biblioteca de componentes comunes (estados vacio, carga y error), vista previa de tema con deshacer,
// programacion de tema por hora o puesta de sol y simulador de daltonismo. Se sirve unido a ra-temas.js (mismo fichero)
// para la app de casa y la Web publica. Sin dependencias; todo el texto se inserta con textContent (nunca innerHTML).

/**
 * Estados de pantalla (Art. 12): vacio con explicacion y accion, carga sin saltos de diseno y error con causa y reintento.
 * Textos por defecto: <script id="ra-textos-componentes" type="application/json"> (los escribe el servidor localizado).
 */
const RaEstados = (function () {
    let textosCache = null;

    function textos() {
        if (textosCache) { return textosCache; }
        textosCache = {};
        try {
            const nodo = document.getElementById('ra-textos-componentes');
            if (nodo) { textosCache = JSON.parse(nodo.textContent) || {}; }
        } catch (e) { textosCache = {}; }
        return textosCache;
    }

    function texto(clave, respaldo) {
        const valor = textos()[clave];
        return typeof valor === 'string' && valor.length > 0 ? valor : respaldo;
    }

    function elemento(etiqueta, clase, contenido) {
        const nodo = document.createElement(etiqueta);
        if (clase) { nodo.className = clase; }
        if (contenido !== undefined && contenido !== null) { nodo.textContent = contenido; }
        return nodo;
    }

    function resolverContenedor(contenedor) {
        return typeof contenedor === 'string' ? document.getElementById(contenedor) : contenedor;
    }

    function construir(tipo, icono, opciones, rol) {
        const caja = elemento('div', 'ra-estado ra-estado-' + tipo);
        caja.setAttribute('role', rol);
        caja.setAttribute('data-ra-estado', tipo);
        const marca = elemento('span', 'ra-estado-icono', icono);
        marca.setAttribute('aria-hidden', 'true');
        caja.appendChild(marca);
        if (opciones.titulo) { caja.appendChild(elemento('h3', 'ra-estado-titulo', opciones.titulo)); }
        if (opciones.mensaje) { caja.appendChild(elemento('p', 'ra-estado-mensaje', opciones.mensaje)); }
        return caja;
    }

    function colocar(contenedor, caja) {
        const destino = resolverContenedor(contenedor);
        if (!destino) { return null; }
        destino.replaceChildren(caja);
        return caja;
    }

    /** Estado vacio: explica por que no hay datos y ofrece una accion. opciones: {titulo, mensaje, accionTexto, alPulsar}. */
    function vacio(contenedor, opciones) {
        const o = opciones || {};
        const caja = construir('vacio', 'i', {
            titulo: o.titulo || texto('vacioTitulo', 'Todavia no hay nada aqui'),
            mensaje: o.mensaje || texto('vacioMensaje', 'Cuando haya datos, apareceran en esta zona.')
        }, 'status');
        if (o.accionTexto && typeof o.alPulsar === 'function') {
            const boton = elemento('button', 'ra-estado-accion', o.accionTexto);
            boton.type = 'button';
            boton.addEventListener('click', o.alPulsar);
            caja.appendChild(boton);
        }
        return colocar(contenedor, caja);
    }

    /** Estado de carga: altura minima fija (sin saltos) y aria-busy. opciones: {mensaje}. */
    function cargando(contenedor, opciones) {
        const o = opciones || {};
        const caja = construir('carga', '…', { mensaje: o.mensaje || texto('cargando', 'Cargando...') }, 'status');
        caja.setAttribute('aria-busy', 'true');
        caja.appendChild(elemento('span', 'ra-esqueleto'));
        caja.appendChild(elemento('span', 'ra-esqueleto'));
        return colocar(contenedor, caja);
    }

    /** Estado de error con la causa y boton de reintento. opciones: {titulo, mensaje (causa), reintentarTexto, alReintentar}. */
    function error(contenedor, opciones) {
        const o = opciones || {};
        const caja = construir('error', '×', {
            titulo: o.titulo || texto('errorTitulo', 'No se pudo cargar'),
            mensaje: o.mensaje || texto('errorMensaje', 'Ocurrio un error inesperado.')
        }, 'alert');
        if (typeof o.alReintentar === 'function') {
            const boton = elemento('button', 'ra-estado-accion', o.reintentarTexto || texto('reintentar', 'Reintentar'));
            boton.type = 'button';
            boton.addEventListener('click', o.alReintentar);
            caja.appendChild(boton);
        }
        return colocar(contenedor, caja);
    }

    /** Quita el estado mostrado en el contenedor. */
    function limpiar(contenedor) {
        const destino = resolverContenedor(contenedor);
        if (destino) { destino.replaceChildren(); }
    }

    return { vacio: vacio, cargando: cargando, error: error, limpiar: limpiar };
})();

/** Vista previa de un tema con "deshacer": aplica sin guardar y deja confirmar o volver al tema anterior. */
const RaVistaPrevia = (function () {
    let anterior = null;
    let franja = null;

    function textoDe(clave, respaldo) {
        const nodo = document.getElementById('ra-textos-componentes');
        try {
            const valor = nodo ? JSON.parse(nodo.textContent)[clave] : null;
            return typeof valor === 'string' && valor.length > 0 ? valor : respaldo;
        } catch (e) { return respaldo; }
    }

    function cerrarFranja() {
        if (franja && franja.parentNode) { franja.parentNode.removeChild(franja); }
        franja = null;
    }

    function boton(texto, clase, accion) {
        const b = document.createElement('button');
        b.type = 'button';
        b.textContent = texto;
        if (clase) { b.className = clase; }
        b.addEventListener('click', accion);
        return b;
    }

    /** Aplica el tema solo para verlo (sin guardar) y muestra la franja con Confirmar y Deshacer. */
    function previsualizar(valor) {
        if (anterior === null) { anterior = RaTemas.preferenciaActual(); }
        RaTemas.aplicar(valor, 'vista-previa');
        cerrarFranja();
        franja = document.createElement('div');
        franja.className = 'ra-vista-previa';
        franja.setAttribute('role', 'group');
        franja.setAttribute('aria-label', textoDe('vistaPreviaEtiqueta', 'Vista previa del tema'));
        const mensaje = document.createElement('span');
        mensaje.textContent = textoDe('vistaPreviaMensaje', 'Estas viendo una vista previa del tema.');
        franja.appendChild(mensaje);
        franja.appendChild(boton(textoDe('vistaPreviaConfirmar', 'Confirmar'), 'ra-primario', confirmar));
        franja.appendChild(boton(textoDe('vistaPreviaDeshacer', 'Deshacer'), '', deshacer));
        document.body.appendChild(franja);
        const primero = franja.querySelector('button');
        if (primero) { primero.focus(); }
    }

    /** Confirma el tema en vista previa: lo guarda con la misma ruta que el selector. */
    function confirmar() {
        const elegido = RaTemas.preferenciaActual();
        anterior = null;
        cerrarFranja();
        return RaTemas.elegir(elegido);
    }

    /** Vuelve al tema que habia antes de la vista previa. */
    function deshacer() {
        if (anterior !== null) { RaTemas.aplicar(anterior, 'deshacer'); }
        anterior = null;
        cerrarFranja();
    }

    return { previsualizar: previsualizar, confirmar: confirmar, deshacer: deshacer, activa: function () { return anterior !== null; } };
})();

/** Simulador de daltonismo sobre la pantalla actual (protanopia, deuteranopia, tritanopia). Los filtros los genera el servidor. */
const RaSimulador = (function () {
    const CLAVE = 'ra-simulador';
    const VALIDOS = ['protanopia', 'deuteranopia', 'tritanopia'];

    function inyectarFiltros() {
        if (document.getElementById('ra-simulador-filtros')) { return; }
        const contenedor = document.createElement('div');
        contenedor.id = 'ra-simulador-filtros';
        contenedor.innerHTML = '{{SIMULADOR_SVG}}';
        document.body.appendChild(contenedor);
    }

    function guardar(valor) {
        try {
            if (valor) { window.sessionStorage.setItem(CLAVE, valor); } else { window.sessionStorage.removeItem(CLAVE); }
        } catch (e) { /* sin almacenamiento: la simulacion solo dura en esta pagina */ }
    }

    /** Activa una simulacion ("protanopia", "deuteranopia", "tritanopia") o la desactiva con cadena vacia. */
    function aplicar(valor) {
        const raiz = document.documentElement;
        if (VALIDOS.indexOf(valor) < 0) {
            raiz.removeAttribute('data-simulador');
            guardar('');
            return '';
        }
        inyectarFiltros();
        raiz.setAttribute('data-simulador', valor);
        guardar(valor);
        return valor;
    }

    function activo() { return document.documentElement.getAttribute('data-simulador') || ''; }

    function restaurar() {
        try {
            const guardado = window.sessionStorage.getItem(CLAVE);
            if (guardado && VALIDOS.indexOf(guardado) >= 0) { aplicar(guardado); }
        } catch (e) { /* sin almacenamiento */ }
    }

    return { aplicar: aplicar, activo: activo, restaurar: restaurar, validos: VALIDOS };
})();

/** Programacion del tema: pregunta al servidor que tema toca ahora y cambia sin recargar. */
const RaProgramacion = (function () {
    const INTERVALO_MS = 60000;
    let temporizador = null;

    function consultar(url) {
        return fetch(url, { credentials: 'same-origin', headers: { 'Accept': 'application/json' } })
            .then(function (r) { return r.ok ? r.json() : null; })
            .then(function (datos) {
                if (datos && datos.activa === true && typeof datos.tema === 'string' && datos.tema !== RaTemas.temaActivo()) {
                    RaTemas.aplicar(datos.tema, 'programacion');
                }
            })
            .catch(function () { /* sin servidor: se mantiene el tema actual (Art. 19) */ });
    }

    /** Arranca la consulta periodica (cada minuto) si la pagina declara data-tema-programado con la URL. */
    function iniciar(url) {
        if (!url || temporizador !== null) { return; }
        consultar(url);
        temporizador = window.setInterval(function () { consultar(url); }, INTERVALO_MS);
    }

    return { iniciar: iniciar, consultar: consultar };
})();

document.addEventListener('DOMContentLoaded', function () {
    RaSimulador.restaurar();
    const url = document.documentElement.getAttribute('data-tema-programado');
    if (url && url.indexOf('/') === 0 && url.indexOf('//') !== 0) { RaProgramacion.iniciar(url); }
});
