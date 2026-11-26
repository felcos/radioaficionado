'use strict';
// muestrario.js: pinta los tres estados de pantalla (vacio, carga y error) del muestrario de componentes con la biblioteca comun RaEstados.
const Muestrario = (function () {
    function leerTextos() {
        try {
            const nodo = document.getElementById('mue-textos');
            return nodo ? JSON.parse(nodo.textContent) : {};
        } catch (error) {
            return {};
        }
    }

    function iniciar() {
        if (typeof RaEstados === 'undefined') { return; }
        const t = leerTextos();
        RaEstados.vacio('mue-estado-vacio', { titulo: t.vacioTitulo, mensaje: t.vacioMensaje });
        RaEstados.cargando('mue-estado-carga', { mensaje: t.cargando });
        RaEstados.error('mue-estado-error', {
            titulo: t.errorTitulo,
            mensaje: t.errorMensaje,
            reintentarTexto: t.reintentar,
            alReintentar: function () { iniciar(); }
        });
    }

    document.addEventListener('DOMContentLoaded', iniciar);
    return { iniciar: iniciar };
})();
