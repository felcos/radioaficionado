'use strict';

/**
 * Dibuja los graficos de las paginas de paridad (DXCC, satelites, contest, activaciones y roster).
 * No lleva ningun texto: cada canvas trae su descripcion localizada en el atributo data-ra-grafico
 * ({ tipo, etiquetas, series: [{ etiqueta, datos }], paleta, apilado, horizontal }) y los colores salen de la
 * paleta del tema activo (RaTemas, ra-temas.js), que repinta los graficos al cambiar de tema.
 */
(function () {
    function crear(canvas) {
        let descripcion;
        try {
            descripcion = JSON.parse(canvas.dataset.raGrafico);
        } catch (error) {
            console.error('Descripcion de grafico no valida', error);
            return;
        }

        const circular = descripcion.tipo === 'doughnut' || descripcion.tipo === 'pie';
        const conjuntos = descripcion.series.map(function (serie, indice) {
            const conjunto = { label: serie.etiqueta, data: serie.datos, borderWidth: circular ? 2 : 1 };
            if (descripcion.paleta) {
                conjunto.raPaleta = true;
            } else {
                conjunto.raSerie = indice;
            }
            if (circular) {
                conjunto.raBordeFondo = true;
            }
            if (descripcion.tipo === 'bar') {
                conjunto.borderRadius = 4;
            }
            if (descripcion.tipo === 'line') {
                conjunto.tension = 0.25;
                conjunto.fill = true;
                conjunto.raOpacidad = 0.15;
            }
            return conjunto;
        });

        const opciones = {
            responsive: true,
            maintainAspectRatio: true,
            plugins: { legend: { display: circular || (!descripcion.paleta && conjuntos.length > 1) } }
        };
        if (!circular) {
            opciones.indexAxis = descripcion.horizontal ? 'y' : 'x';
            opciones.scales = {
                x: { stacked: descripcion.apilado === true, grid: {} },
                y: { stacked: descripcion.apilado === true, beginAtZero: true, ticks: { precision: 0 }, grid: {} }
            };
        }

        RaTemas.registrarGrafico(new Chart(canvas, {
            type: descripcion.tipo,
            data: { labels: descripcion.etiquetas, datasets: conjuntos },
            options: opciones
        }));
    }

    function iniciar() {
        if (typeof Chart === 'undefined' || typeof RaTemas === 'undefined') {
            return;
        }
        document.querySelectorAll('canvas[data-ra-grafico]').forEach(crear);
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', iniciar);
    } else {
        iniciar();
    }
})();
