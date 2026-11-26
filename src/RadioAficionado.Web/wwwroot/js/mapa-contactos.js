'use strict';

/**
 * mapa-contactos.js
 * Inicializa un mapa Leaflet con los QSOs del logbook que tienen localizador Maidenhead.
 * Muestra marcadores con popups informativos y líneas desde la ubicación del operador.
 */

(function () {
    // Ubicación por defecto del operador (centro de España como fallback).
    // Se actualizará si hay QSOs con localizador propio.
    const UBICACION_OPERADOR_DEFECTO = [40.4168, -3.7038];
    const ZOOM_INICIAL = 3;
    let capasLinea = [];
    const URL_DATOS = '/Logbook/MapaDatos';

    const elementoMapa = document.getElementById('mapa-contactos');
    const elementoInfo = document.getElementById('mapa-info');

    if (!elementoMapa) {
        console.error('No se encontró el elemento #mapa-contactos');
        return;
    }

    // Inicializar el mapa centrado en vista mundial.
    const mapa = L.map('mapa-contactos', {
        center: UBICACION_OPERADOR_DEFECTO,
        zoom: ZOOM_INICIAL,
        scrollWheelZoom: true
    });

    // Tiles de OpenStreetMap (gratuito, sin API key).
    L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
        attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>',
        maxZoom: 19,
        className: 'ra-teselas-tema'
    }).addTo(mapa);

    // Cambio de tema en caliente: las lineas toman el color de aviso del tema nuevo.
    RaTemas.alCambiar(function () {
        capasLinea.forEach(function (linea) { linea.setStyle({ color: RaTemas.paleta().aviso }); });
    });

    /**
     * Crea el contenido HTML del popup para un marcador.
     * @param {Object} contacto - Datos del contacto.
     * @returns {string} HTML del popup.
     */
    function crearPopup(contacto) {
        let html = '<div>';
        html += '<div class="popup-indicativo">' + escaparHtml(contacto.indicativo) + '</div>';
        html += '<table class="popup-tabla">';
        html += '<tr><td>Fecha</td><td>' + escaparHtml(contacto.fecha) + '</td></tr>';
        html += '<tr><td>Modo</td><td>' + escaparHtml(contacto.modo) + '</td></tr>';

        if (contacto.banda) {
            html += '<tr><td>Banda</td><td>' + escaparHtml(contacto.banda) + '</td></tr>';
        }

        html += '<tr><td>Grid</td><td>' + escaparHtml(contacto.localizador) + '</td></tr>';
        html += '</table>';
        html += '</div>';

        return html;
    }

    /**
     * Escapa caracteres HTML para prevenir XSS.
     * @param {string} texto - Texto a escapar.
     * @returns {string} Texto escapado.
     */
    function escaparHtml(texto) {
        if (!texto) return '';
        const div = document.createElement('div');
        div.appendChild(document.createTextNode(texto));
        return div.innerHTML;
    }

    /**
     * Carga los datos de contactos del servidor y los muestra en el mapa.
     */
    async function cargarContactos() {
        try {
            const respuesta = await fetch(URL_DATOS);

            if (!respuesta.ok) {
                throw new Error('Error al obtener datos: ' + respuesta.status);
            }

            const contactos = await respuesta.json();

            if (!contactos || contactos.length === 0) {
                elementoInfo.textContent = RA.i18n.t('js.mapa.sinContactos');
                return;
            }

            const limites = [];
            const marcadores = [];

            contactos.forEach(function (contacto) {
                const posicion = [contacto.latitud, contacto.longitud];
                limites.push(posicion);

                // Crear marcador con popup.
                const marcador = L.marker(posicion)
                    .bindPopup(crearPopup(contacto))
                    .addTo(mapa);

                marcadores.push(marcador);

                // Dibujar línea desde el operador al contacto.
                capasLinea.push(L.polyline(
                    [UBICACION_OPERADOR_DEFECTO, posicion],
                    {
                        color: RaTemas.paleta().aviso,
                        weight: 1,
                        opacity: 0.4,
                        dashArray: '5, 10'
                    }
                ).addTo(mapa));
            });

            // Ajustar la vista para mostrar todos los marcadores.
            if (limites.length > 0) {
                // Incluir también la ubicación del operador en los límites.
                limites.push(UBICACION_OPERADOR_DEFECTO);
                mapa.fitBounds(limites, { padding: [30, 30] });
            }

            // Marcador especial para la ubicación del operador.
            const iconoOperador = L.divIcon({
                className: 'marcador-operador',
                html: '<div style="background:var(--tema-aviso);width:12px;height:12px;border-radius:50%;border:2px solid var(--tema-fondo-elevado);box-shadow:0 0 6px color-mix(in srgb, var(--tema-aviso) 70%, transparent);"></div>',
                iconSize: [12, 12],
                iconAnchor: [6, 6]
            });

            L.marker(UBICACION_OPERADOR_DEFECTO, { icon: iconoOperador })
                .bindPopup('<strong style="color:var(--tema-aviso);">' + RA.i18n.t('js.mapa.miEstacion') + '</strong>')
                .addTo(mapa);

            elementoInfo.textContent = RA.i18n.plural('js.mapa.contactosMostrados', contactos.length);

        } catch (error) {
            console.error('Error cargando contactos del mapa:', error);
            elementoInfo.textContent = RA.i18n.t('js.mapa.errorContactos');
        }
    }

    // Cargar contactos al iniciar.
    cargarContactos();
})();
