'use strict';
// Script de arranque de temas. Se incrusta en la cabecera (antes del primer pintado) para evitar
// el parpadeo del tema equivocado. Resuelve la preferencia a un tema concreto y la aplica a <html>.
// No usa el almacenamiento del navegador: la fuente es el atributo data-tema-pref que escribe el servidor.
(function () {
    var raiz = document.documentElement;
    var validos = {{IDS}};
    var esquemas = {{ESQUEMAS}};

    function coincide(consulta) {
        try {
            return !!(window.matchMedia && window.matchMedia(consulta).matches);
        } catch (e) {
            return false;
        }
    }

    /**
     * Resuelve una preferencia (id de tema, "automatico" o vacio = sin elegir) a un id de tema.
     * Sin eleccion: azul claro, salvo que el sistema pida mas contraste o colores forzados.
     * Con "automatico": claro u oscuro segun el sistema. La eleccion explicita manda siempre.
     */
    function resolver(preferencia) {
        var pref = preferencia || '';
        if (pref && validos.indexOf(pref) >= 0) { return pref; }
        var oscuro = coincide('(prefers-color-scheme: dark)');
        var contraste = coincide('(prefers-contrast: more)') || coincide('(forced-colors: active)');
        if (contraste) { return oscuro ? '{{CONTRASTE_OSCURO}}' : '{{CONTRASTE_CLARO}}'; }
        if (pref === '{{AUTOMATICO}}') { return oscuro ? '{{OSCURO}}' : '{{DEFECTO}}'; }
        return '{{DEFECTO}}';
    }

    function aplicar(id) {
        raiz.setAttribute('data-tema', id);
        raiz.setAttribute('data-bs-theme', esquemas[id] || 'light');
    }

    window.RaTemasArranque = { resolver: resolver, aplicar: aplicar, validos: validos, esquemas: esquemas };

    try {
        aplicar(resolver(raiz.getAttribute('data-tema-pref')));
    } catch (e) {
        aplicar('{{DEFECTO}}');
    }
})();
