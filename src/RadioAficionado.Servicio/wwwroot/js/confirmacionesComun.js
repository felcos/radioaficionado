'use strict';

/**
 * Utilidades compartidas del panel de confirmaciones y del logbook:
 * textos i18n, llamadas a la API con la cabecera del panel y chips de estado
 * (el estado nunca va solo por color: icono + texto + borde).
 */
const ConfComun = (function () {
    let textos = null;

    const iconos = {
        Confirmado: '✓',
        Enviado: '➤',
        Rechazado: '✖',
        SinEnviar: '○'
    };

    function cargarTextos() {
        if (textos !== null) { return textos; }
        textos = {};
        const nodo = document.getElementById('conf-textos');
        if (nodo) {
            try { textos = JSON.parse(nodo.textContent || '{}'); } catch (e) { textos = {}; }
        }
        return textos;
    }

    /** Devuelve el texto de la clave sustituyendo {0}, {1}... por los argumentos. */
    function t(clave) {
        const mapa = cargarTextos();
        let texto = Object.prototype.hasOwnProperty.call(mapa, clave) ? mapa[clave] : clave;
        for (let i = 1; i < arguments.length; i++) {
            texto = texto.split('{' + (i - 1) + '}').join(String(arguments[i]));
        }
        return texto;
    }

    function cabeceras(conCuerpo) {
        const h = { 'X-Panel-Confirmaciones': '1' };
        if (conCuerpo) { h['Content-Type'] = 'application/json'; }
        return h;
    }

    /** Llama a la API y devuelve { ok, status, datos } sin lanzar por errores HTTP. */
    function pedir(url, metodo, cuerpo) {
        const opciones = { method: metodo || 'GET', headers: cabeceras(cuerpo !== undefined) };
        if (cuerpo !== undefined) { opciones.body = JSON.stringify(cuerpo); }
        return fetch(url, opciones).then(function (resp) {
            return resp.text().then(function (texto) {
                let datos = null;
                try { datos = texto ? JSON.parse(texto) : null; } catch (e) { datos = null; }
                return { ok: resp.ok, status: resp.status, datos: datos };
            });
        });
    }

    function mensajeDe(respuesta) {
        if (respuesta && respuesta.datos && respuesta.datos.mensaje) { return respuesta.datos.mensaje; }
        return 'HTTP ' + (respuesta ? respuesta.status : '?');
    }

    /** Chip de estado: icono + texto + clase de borde. Se construye con DOM (sin innerHTML). */
    function chip(servicio, estado, titulo) {
        const span = document.createElement('span');
        span.className = 'conf-chip conf-chip-' + String(estado).toLowerCase();
        const icono = document.createElement('span');
        icono.className = 'conf-chip-icono';
        icono.setAttribute('aria-hidden', 'true');
        icono.textContent = iconos[estado] || iconos.SinEnviar;
        span.appendChild(icono);
        span.appendChild(document.createTextNode(t('Conf_Servicio_' + servicio) + ': ' + t('Conf_Estado_' + estado)));
        if (titulo) { span.title = titulo; }
        return span;
    }

    function tituloDeEstado(e) {
        const partes = [];
        if (e.fechaEnvio) { partes.push(t('Conf_FechaEnvio') + ' ' + e.fechaEnvio + ' UTC'); }
        if (e.fechaConfirmacion) { partes.push(t('Conf_FechaConfirmacion') + ' ' + e.fechaConfirmacion + ' UTC'); }
        if (e.motivo) { partes.push(t('Conf_Motivo') + ': ' + e.motivo); }
        return partes.join(' · ');
    }

    return {
        t: t,
        pedir: pedir,
        mensajeDe: mensajeDe,
        chip: chip,
        tituloDeEstado: tituloDeEstado
    };
})();
