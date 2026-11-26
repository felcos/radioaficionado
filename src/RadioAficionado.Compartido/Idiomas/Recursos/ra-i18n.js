'use strict';

/**
 * ra-i18n.js: textos de los scripts por idioma (PRP i18n-web).
 *
 * El servidor entrega el diccionario en window.RA_I18N ({ cultura, textos, legado }) por un canal seguro
 * (JSON serializado por el framework, nunca texto concatenado en la pagina). Este script:
 *  - RA.i18n.t(clave, valores): texto con marcadores {nombre} sustituidos.
 *  - RA.i18n.plural(clave, n, valores): usa clave.one / clave.other segun la regla del idioma.
 *  - RA.i18n.numero / fecha / frecuencia: formatos con Intl segun el idioma.
 *  - Si el diccionario no llega, usa un conjunto minimo embebido en espanol y avisa en la consola.
 *  - Nunca devuelve una clave tecnica: cae al conjunto minimo y, en ultimo extremo, a un texto neutro.
 *  - Mantiene window.i18n (nombres antiguos del Servicio) a partir de datos.legado.
 *  - Conserva los formularios a medias al cambiar de idioma (selector con data-ra-idioma).
 */
(function () {
    const MINIMO = {
        'js.comun.error': 'No se pudo completar la operación.',
        'js.comun.cargando': 'Cargando…',
        'js.comun.sinDatos': 'Sin datos.',
        'js.comun.reintentar': 'Reintentar',
        'js.comun.cerrar': 'Cerrar'
    };

    const datos = (typeof window.RA_I18N === 'object' && window.RA_I18N) ? window.RA_I18N : null;
    const cultura = (datos && datos.cultura) || document.documentElement.lang || 'es';
    const textos = (datos && datos.textos) || {};
    const claveFormularios = 'ra_i18n_formularios:' + window.location.pathname + window.location.search;

    if (!datos) {
        console.warn('ra-i18n: el diccionario de textos no ha llegado; se usa el conjunto minimo en espanol.');
    }

    function sustituir(texto, valores) {
        if (!valores) { return texto; }
        return texto.replace(/\{([A-Za-z0-9_]+)\}/g, function (coincidencia, nombre) {
            return Object.prototype.hasOwnProperty.call(valores, nombre) ? String(valores[nombre]) : coincidencia;
        });
    }

    function buscar(clave) {
        if (Object.prototype.hasOwnProperty.call(textos, clave) && textos[clave]) { return textos[clave]; }
        if (Object.prototype.hasOwnProperty.call(MINIMO, clave)) { return MINIMO[clave]; }
        return null;
    }

    function t(clave, valores) {
        const texto = buscar(clave);
        if (texto === null) {
            console.warn('ra-i18n: falta el texto "' + clave + '".');
            return sustituir(MINIMO['js.comun.error'], null);
        }
        return sustituir(texto, valores);
    }

    /** Categoria de plural: portugues trata 0 y 1 como singular; el resto, solo 1. */
    function categoriaPlural(n) {
        const abs = Math.abs(Number(n));
        if (cultura.indexOf('pt') === 0) { return abs < 2 ? 'one' : 'other'; }
        return abs === 1 ? 'one' : 'other';
    }

    function plural(clave, n, valores) {
        const categoria = categoriaPlural(n);
        const combinados = Object.assign({ n: n, cantidad: n }, valores || {});
        const especifica = buscar(clave + '.' + categoria) !== null ? clave + '.' + categoria : clave + '.other';
        return t(especifica, combinados);
    }

    function numero(valor, decimales) {
        const d = typeof decimales === 'number' ? decimales : 0;
        return new Intl.NumberFormat(cultura, { minimumFractionDigits: d, maximumFractionDigits: d }).format(valor);
    }

    function fecha(valor, opciones) {
        const f = valor instanceof Date ? valor : new Date(valor);
        if (isNaN(f.getTime())) { return ''; }
        return new Intl.DateTimeFormat(cultura, Object.assign({ dateStyle: 'short', timeStyle: 'short', timeZone: 'UTC' }, opciones || {})).format(f);
    }

    /** Frecuencia en hercios como MHz (los indicativos y localizadores nunca pasan por aqui). */
    function frecuencia(hercios) {
        return new Intl.NumberFormat(cultura, { minimumFractionDigits: 3, maximumFractionDigits: 3 }).format(Number(hercios) / 1e6) + ' MHz';
    }

    function guardarFormularios() {
        try {
            const salida = [];
            document.querySelectorAll('form:not([data-ra-idioma])').forEach(function (form, indice) {
                const campos = [];
                form.querySelectorAll('input, textarea, select').forEach(function (campo) {
                    const tipo = (campo.type || '').toLowerCase();
                    if (!campo.name || tipo === 'password' || tipo === 'hidden' || tipo === 'file' || tipo === 'submit' || tipo === 'button') { return; }
                    if (tipo === 'checkbox' || tipo === 'radio') {
                        campos.push([campo.name, campo.value, campo.checked]);
                    } else {
                        campos.push([campo.name, campo.value, null]);
                    }
                });
                salida.push({ indice: indice, campos: campos });
            });
            window.sessionStorage.setItem(claveFormularios, JSON.stringify(salida));
        } catch (e) { /* almacenamiento no disponible: se pierde solo la comodidad */ }
    }

    function restaurarFormularios() {
        try {
            const bruto = window.sessionStorage.getItem(claveFormularios);
            if (!bruto) { return; }
            window.sessionStorage.removeItem(claveFormularios);
            const formularios = document.querySelectorAll('form:not([data-ra-idioma])');
            JSON.parse(bruto).forEach(function (guardado) {
                const form = formularios[guardado.indice];
                if (!form) { return; }
                guardado.campos.forEach(function (c) {
                    form.querySelectorAll('[name="' + c[0].replace(/"/g, '\\"') + '"]').forEach(function (campo) {
                        const tipo = (campo.type || '').toLowerCase();
                        if (tipo === 'checkbox' || tipo === 'radio') {
                            if (campo.value === c[1] && c[2] !== null) { campo.checked = c[2]; }
                        } else if (!campo.value) {
                            campo.value = c[1];
                        }
                    });
                });
            });
        } catch (e) { /* ignorar */ }
    }

    function iniciarSelector() {
        document.querySelectorAll('form[data-ra-idioma]').forEach(function (form) {
            const select = form.querySelector('select');
            if (!select) { return; }
            select.addEventListener('change', function () {
                guardarFormularios();
                form.submit();
            });
            // Con JavaScript el boton de respaldo sobra.
            form.querySelectorAll('[data-ra-idioma-boton]').forEach(function (b) { b.hidden = true; });
        });
    }

    window.RA = window.RA || {};
    window.RA.i18n = { cultura: cultura, t: t, plural: plural, numero: numero, fecha: fecha, frecuencia: frecuencia, categoriaPlural: categoriaPlural };

    // Compatibilidad: window.i18n con los nombres antiguos del Servicio (sin perder claves actuales).
    const legado = (datos && datos.legado) || {};
    window.i18n = Object.assign({ cultura: cultura }, window.i18n || {}, legado);

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', function () { restaurarFormularios(); iniciarSelector(); });
    } else {
        restaurarFormularios();
        iniciarSelector();
    }
})();
