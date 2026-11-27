// Please see documentation at https://learn.microsoft.com/aspnet/core/client-side/bundling-and-minification
// for details on configuring this project to bundle and minify static web assets.

// Write your JavaScript code.

// Confirmacion de formularios sin manejadores en linea (CSP sin 'unsafe-inline' en scripts): <form data-confirmar="texto">.
document.addEventListener('submit', function (evento) {
    'use strict';
    const formulario = evento.target;
    if (formulario instanceof HTMLFormElement && formulario.dataset.confirmar && !window.confirm(formulario.dataset.confirmar)) {
        evento.preventDefault();
    }
});
