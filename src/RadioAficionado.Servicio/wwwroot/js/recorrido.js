'use strict';
// recorrido.js: recorrido inicial saltable (PRP sistema-temas-ux, Fase 6). Dialogo nativo (<dialog>): foco atrapado y devuelto al cerrar,
// Escape lo salta. Se ofrece solo la primera vez: al terminar o saltar se guarda OnboardingCompletado y no vuelve a aparecer salvo que se
// pida desde Apariencia. Los textos llegan localizados en <script id="ra-textos-recorrido">. Todo el texto se inserta con textContent.
const RaRecorrido = (function () {
    const URL_PREFERENCIAS = '/api/configuracion/preferencias';
    const configuracion = leerConfiguracion();
    let dialogo = null;
    let paso = 0;
    let elementoPrevio = null;

    function leerConfiguracion() {
        try {
            const nodo = document.getElementById('ra-textos-recorrido');
            return nodo ? JSON.parse(nodo.textContent) : { pendiente: false, pasos: [] };
        } catch (error) {
            return { pendiente: false, pasos: [] };
        }
    }

    function elemento(etiqueta, clase, texto) {
        const nodo = document.createElement(etiqueta);
        if (clase) { nodo.className = clase; }
        if (texto !== undefined) { nodo.textContent = texto; }
        return nodo;
    }

    function boton(texto, clase, alPulsar) {
        const b = elemento('button', clase || '', texto);
        b.type = 'button';
        b.addEventListener('click', alPulsar);
        return b;
    }

    function marcarCompletado() {
        // Degradacion elegante: si no se puede guardar, el recorrido volvera a ofrecerse en la proxima visita.
        return fetch(URL_PREFERENCIAS, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ onboardingCompletado: true })
        }).catch(function () { /* sin red */ });
    }

    function cerrar(completado) {
        if (dialogo) {
            if (dialogo.open) { dialogo.close(); }
            if (dialogo.parentNode) { dialogo.parentNode.removeChild(dialogo); }
            dialogo = null;
        }
        if (completado) { marcarCompletado(); }
        if (elementoPrevio && typeof elementoPrevio.focus === 'function') { elementoPrevio.focus(); }
        elementoPrevio = null;
    }

    function pintar() {
        const pasos = configuracion.pasos || [];
        if (!dialogo || pasos.length === 0) { return; }
        const actual = pasos[paso];
        dialogo.replaceChildren();
        const titulo = elemento('h2', '', actual.titulo);
        titulo.id = 'ra-recorrido-titulo';
        dialogo.appendChild(titulo);
        dialogo.appendChild(elemento('p', '', actual.texto));
        const pie = elemento('div', 'ra-recorrido-pie');
        const progreso = elemento('span', 'ra-recorrido-progreso',
            (configuracion.progreso || '{0}/{1}').replace('{0}', String(paso + 1)).replace('{1}', String(pasos.length)));
        pie.appendChild(progreso);
        const acciones = elemento('span');
        acciones.appendChild(boton(configuracion.saltar, '', function () { cerrar(true); }));
        if (paso > 0) { acciones.appendChild(boton(configuracion.anterior, '', function () { paso -= 1; pintar(); })); }
        const ultimo = paso === pasos.length - 1;
        const principal = boton(ultimo ? configuracion.terminar : configuracion.siguiente, 'ra-primario', function () {
            if (ultimo) { cerrar(true); } else { paso += 1; pintar(); }
        });
        acciones.appendChild(principal);
        pie.appendChild(acciones);
        dialogo.appendChild(pie);
        principal.focus();
    }

    /** Abre el recorrido desde el primer paso (tambien lo usa Apariencia para repetirlo). */
    function abrir() {
        if (dialogo || typeof HTMLDialogElement === 'undefined' || !(configuracion.pasos || []).length) { return; }
        elementoPrevio = document.activeElement;
        paso = 0;
        dialogo = document.createElement('dialog');
        dialogo.className = 'ra-recorrido';
        dialogo.setAttribute('aria-labelledby', 'ra-recorrido-titulo');
        dialogo.addEventListener('cancel', function (evento) { evento.preventDefault(); cerrar(true); });
        document.body.appendChild(dialogo);
        pintar();
        dialogo.showModal();
    }

    document.addEventListener('DOMContentLoaded', function () {
        if (configuracion.pendiente === true && window.top === window) {
            window.setTimeout(abrir, 500);
        }
    });

    return { abrir: abrir };
})();
