'use strict';

/**
 * Aviso permanente de simulacion. El servidor lo pinta al servir la pagina; este script lo mantiene al dia sin recargar
 * (sondea /api/demo/estado) para que, al entrar o salir de la demo, todas las pantallas abiertas muestren o quiten el aviso.
 * Los textos salen de los atributos data-* que escribe el servidor en el idioma activo.
 */
const DemoAviso = (function () {
    const INTERVALO_MS = 5000;

    function actualizar(estado) {
        const aviso = document.getElementById('aviso-simulacion');
        if (!aviso || !estado || !estado.demo) { return; }
        const modo = estado.demo.modo;
        const simulado = modo === 'demo' || modo === 'reproduccion';
        aviso.setAttribute('data-modo', modo);
        const texto = document.getElementById('aviso-simulacion-texto');
        if (texto) {
            let mensaje = modo === 'reproduccion' ? aviso.getAttribute('data-texto-reproduccion') : aviso.getAttribute('data-texto-demo');
            if (simulado && estado.demo.demostracionRemota) {
                mensaje += ' ' + aviso.getAttribute('data-texto-remota');
            }
            texto.textContent = mensaje || '';
        }
        if (simulado) { aviso.removeAttribute('hidden'); } else { aviso.setAttribute('hidden', ''); }
    }

    async function sondear() {
        try {
            const resp = await fetch('/api/demo/estado', { headers: { 'X-Panel-Rig': '1' } });
            if (resp.ok) { actualizar(await resp.json()); }
        } catch (e) {
            // Sin conexion con el servicio local: se deja el aviso como esta.
        }
    }

    function iniciar() {
        if (!document.getElementById('aviso-simulacion')) { return; }
        sondear();
        window.setInterval(sondear, INTERVALO_MS);
    }

    if (document.readyState === 'loading') { document.addEventListener('DOMContentLoaded', iniciar); } else { iniciar(); }
    return { actualizar: actualizar };
})();
