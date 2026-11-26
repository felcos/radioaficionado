'use strict';

/**
 * Utilidades comunes de las herramientas extra (calculadoras, memorias y herramientas externas).
 * Los textos salen del diccionario i18n de la pagina (hx-textos); los colores, de los tokens del tema (--tema-*).
 * Todas las peticiones llevan la cabecera del panel (X-Panel-Rig) que exige la API local.
 */
const HX = (function () {
    let textos = {};
    let base = null;

    function el(id) { return document.getElementById(id); }

    function cargarTextos() {
        const nodo = el('hx-textos');
        if (nodo) {
            try { textos = JSON.parse(nodo.textContent || '{}'); } catch (e) { textos = {}; }
        }
    }

    function tiene(clave) { return Object.prototype.hasOwnProperty.call(textos, clave); }

    /** Devuelve el texto de la clave sustituyendo {0}, {1}... por los argumentos. */
    function t(clave) {
        let texto = tiene(clave) ? textos[clave] : clave;
        for (let i = 1; i < arguments.length; i++) {
            texto = texto.split('{' + (i - 1) + '}').join(String(arguments[i]));
        }
        return texto;
    }

    /** Traduce un codigo del servidor (Calc_Err_*, Mem_Err_*, Sat_Err_*...) con el prefijo del diccionario. */
    function codigo(cod) {
        if (cod === null || cod === undefined || cod === '') { return ''; }
        const clave = 'HX_' + cod;
        return tiene(clave) ? t(clave) : String(cod);
    }

    /** Base de la API: la de las herramientas locales o la que indique data-api en la raiz (la Web publica usa la suya). */
    function rutaApi(ruta) {
        if (base === null) {
            const raiz = el('hx-raiz');
            base = (raiz && raiz.getAttribute('data-api')) || '/api/herramientas/';
        }
        return base + ruta;
    }

    /** Peticion a la API local. Devuelve { ok, estado, datos } y nunca lanza por un error HTTP. */
    async function api(metodo, ruta, cuerpo) {
        const opciones = { method: metodo, headers: { 'X-Panel-Rig': '1' } };
        if (cuerpo !== undefined) {
            opciones.headers['Content-Type'] = 'application/json';
            opciones.body = JSON.stringify(cuerpo);
        }
        try {
            const resp = await fetch(rutaApi(ruta), opciones);
            let datos = null;
            const tipo = resp.headers.get('content-type') || '';
            if (tipo.indexOf('json') >= 0) { datos = await resp.json(); }
            return { ok: resp.ok, estado: resp.status, datos: datos };
        } catch (e) {
            return { ok: false, estado: 0, datos: { codigoMensaje: 'ErrorCarga' } };
        }
    }

    /** Descarga un fichero de la API (las cabeceras exigidas impiden usar un enlace directo). */
    async function descargar(metodo, ruta, nombre, cuerpo) {
        const opciones = { method: metodo, headers: { 'X-Panel-Rig': '1' } };
        if (cuerpo !== undefined) {
            opciones.headers['Content-Type'] = 'application/json';
            opciones.body = JSON.stringify(cuerpo);
        }
        const resp = await fetch(rutaApi(ruta), opciones);
        if (!resp.ok) {
            let datos = null;
            try { datos = await resp.json(); } catch (e) { datos = null; }
            return { ok: false, estado: resp.status, datos: datos };
        }
        const blob = await resp.blob();
        const url = URL.createObjectURL(blob);
        const enlace = document.createElement('a');
        enlace.href = url;
        enlace.download = nombre;
        document.body.appendChild(enlace);
        enlace.click();
        enlace.remove();
        setTimeout(function () { URL.revokeObjectURL(url); }, 2000);
        return { ok: true, estado: resp.status, datos: null };
    }

    /** Obtiene una imagen de la API como URL de objeto. */
    async function imagen(ruta) {
        const resp = await fetch(rutaApi(ruta), { headers: { 'X-Panel-Rig': '1' } });
        if (!resp.ok) { return null; }
        return URL.createObjectURL(await resp.blob());
    }

    /** Crea un elemento con atributos y texto o hijos. */
    function nodo(etiqueta, atributos, contenido) {
        const n = document.createElement(etiqueta);
        if (atributos) {
            Object.keys(atributos).forEach(function (k) {
                if (k === 'clase') { n.className = atributos[k]; } else { n.setAttribute(k, atributos[k]); }
            });
        }
        if (Array.isArray(contenido)) {
            contenido.forEach(function (h) { n.appendChild(h); });
        } else if (contenido !== undefined && contenido !== null) {
            n.textContent = String(contenido);
        }
        return n;
    }

    function vaciar(n) { while (n && n.firstChild) { n.removeChild(n.firstChild); } }

    function numero(valor, decimales) {
        if (valor === null || valor === undefined || !Number.isFinite(Number(valor))) { return ''; }
        const lengua = document.documentElement.lang || undefined;
        return new Intl.NumberFormat(lengua, { maximumFractionDigits: decimales === undefined ? 3 : decimales }).format(Number(valor));
    }

    /** Lee un numero con coma o punto decimal. Devuelve null si esta vacio o no es un numero. */
    function leerNumero(texto) {
        const limpio = String(texto === undefined || texto === null ? '' : texto).trim().replace(',', '.');
        if (limpio === '') { return null; }
        const n = Number(limpio);
        return Number.isFinite(n) ? n : null;
    }

    /** Muestra un mensaje de estado en el contenedor hx-mensaje. */
    function mensaje(texto, tipo) {
        const c = el('hx-mensaje');
        if (!c) { return; }
        c.textContent = texto || '';
        c.hidden = !texto;
        c.className = 'ra-estado hx-mensaje ' + (tipo === 'error' ? 'ra-estado--error' : (tipo === 'ok' ? 'ra-estado--ok' : 'ra-estado--info'));
    }

    cargarTextos();

    return { el: el, t: t, codigo: codigo, api: api, descargar: descargar, imagen: imagen, nodo: nodo, vaciar: vaciar, numero: numero, leerNumero: leerNumero, mensaje: mensaje, tiene: tiene };
})();
