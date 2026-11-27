'use strict';

// Marca la seccion activa de la cabecera con aria-current="page" (comparando el primer segmento de la ruta).
(function () {
    const primerSegmento = function (ruta) {
        const partes = ruta.split('/').filter(function (parte) { return parte.length > 0; });
        return partes.length > 0 ? partes[0].toLowerCase() : '';
    };

    const iniciar = function () {
        const enlaces = document.querySelectorAll('.ra-cabecera .navbar-nav .nav-link[href]');
        const actual = primerSegmento(window.location.pathname);
        enlaces.forEach(function (enlace) {
            const href = enlace.getAttribute('href');
            if (!href || href.charAt(0) === '#') {
                return;
            }

            if (primerSegmento(new URL(href, window.location.origin).pathname) === actual) {
                enlace.setAttribute('aria-current', 'page');
            }
        });
    };

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', iniciar);
    } else {
        iniciar();
    }
})();
