'use strict';

// Panel de administracion: marca el boton de envio como ocupado (estado "cargando") para evitar dobles envios.
// Sin manejadores en linea: la CSP no permite scripts sin nonce.
document.addEventListener('submit', function (evento) {
    const formulario = evento.target;
    if (!(formulario instanceof HTMLFormElement) || evento.defaultPrevented) {
        return;
    }

    const boton = formulario.querySelector('button[type="submit"][data-ocupado]');
    if (boton instanceof HTMLButtonElement) {
        boton.setAttribute('aria-busy', 'true');
        boton.textContent = boton.dataset.ocupado || boton.textContent;
        window.setTimeout(function () { boton.disabled = true; }, 0);
    }
});
