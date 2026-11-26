'use strict';

/**
 * Utilidades compartidas de las pantallas de interoperabilidad (roster, mapa en vivo y ajustes):
 * textos i18n, llamadas a la API con la cabecera del panel, conexion SignalR con reconexion y
 * etiquetas de necesidad (el estado nunca va solo por color: icono + texto + borde).
 */
const IntComun = (function () {
    let textos = null;

    // Icono y clase de cada categoria de necesidad. Los colores salen de los temas (hojas de estilo).
    const categorias = {
        EntidadNueva: { clase: 'entidad-nueva', icono: '★' },
        EntidadNuevaEnBanda: { clase: 'entidad-banda', icono: '◆' },
        EntidadNuevaEnModo: { clase: 'entidad-modo', icono: '◇' },
        ZonaCqNueva: { clase: 'zona-nueva', icono: '▣' },
        CuadriculaNueva: { clase: 'grid-nueva', icono: '▦' },
        CuadriculaNuevaEnBanda: { clase: 'grid-banda', icono: '▩' },
        ContinenteNuevo: { clase: 'continente-nuevo', icono: '◉' },
        YaTrabajado: { clase: 'trabajado', icono: '✓' },
        YaConfirmado: { clase: 'confirmado', icono: '✔' }
    };

    function cargarTextos() {
        if (textos !== null) { return textos; }
        textos = {};
        const nodo = document.getElementById('int-textos');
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

    function escapar(valor) {
        return String(valor === null || valor === undefined ? '' : valor)
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    }

    /** Llama a la API y devuelve { ok, status, datos } sin lanzar por errores HTTP. */
    function pedir(url, metodo, cuerpo) {
        const cabeceras = { 'X-Panel-Interop': '1' };
        const opciones = { method: metodo || 'GET', headers: cabeceras };
        if (cuerpo !== undefined && !(cuerpo instanceof FormData)) {
            cabeceras['Content-Type'] = 'application/json';
            opciones.body = JSON.stringify(cuerpo);
        } else if (cuerpo instanceof FormData) {
            opciones.body = cuerpo;
        }
        return fetch(url, opciones).then(function (resp) {
            return resp.text().then(function (texto) {
                let datos = null;
                try { datos = texto ? JSON.parse(texto) : null; } catch (e) { datos = null; }
                return { ok: resp.ok, status: resp.status, datos: datos, texto: texto };
            });
        });
    }

    function mensajeDe(respuesta) {
        if (respuesta && respuesta.datos && respuesta.datos.mensaje) { return respuesta.datos.mensaje; }
        return 'HTTP ' + (respuesta ? respuesta.status : '?');
    }

    /** Muestra un mensaje de estado en un contenedor con role="status" (icono + texto). */
    function mostrarMensaje(id, texto, tipo) {
        const nodo = document.getElementById(id);
        if (!nodo) { return; }
        nodo.className = 'int-mensaje ra-estado ra-estado--' + (tipo || 'info');
        nodo.textContent = texto;
        nodo.hidden = !texto;
    }

    /** Crea la conexion SignalR con reconexion automatica y avisa del estado (en vivo, reconectando, sin conexion). */
    function conectarHub(ruta, manejadores, alEstado) {
        if (typeof signalR === 'undefined') {
            if (alEstado) { alEstado('desconectado'); }
            return null;
        }
        const conexion = new signalR.HubConnectionBuilder()
            .withUrl(ruta)
            .withAutomaticReconnect([0, 1000, 3000, 5000, 10000, 15000])
            .build();
        Object.keys(manejadores).forEach(function (nombre) { conexion.on(nombre, manejadores[nombre]); });
        conexion.onreconnecting(function () { if (alEstado) { alEstado('reconectando'); } });
        conexion.onreconnected(function () { if (alEstado) { alEstado('conectado', true); } });
        conexion.onclose(function () {
            if (alEstado) { alEstado('desconectado'); }
            setTimeout(function () { iniciar(); }, 5000);
        });
        function iniciar() {
            conexion.start().then(function () {
                if (alEstado) { alEstado('conectado', true); }
            }).catch(function () {
                if (alEstado) { alEstado('desconectado'); }
                setTimeout(iniciar, 5000);
            });
        }
        iniciar();
        return conexion;
    }

    /** Aplica el estado de conexion al indicador (icono + texto, no solo color). */
    function pintarConexion(id, estado) {
        const nodo = document.getElementById(id);
        if (!nodo) { return; }
        const claves = {
            conectado: ['Int_Conexion_Conectado', 'correcto'],
            reconectando: ['Int_Conexion_Reconectando', 'aviso'],
            desconectado: ['Int_Conexion_Desconectado', 'error']
        };
        const par = claves[estado] || claves.desconectado;
        nodo.className = 'int-conexion ra-estado ra-estado--' + par[1];
        nodo.textContent = t(par[0]);
    }

    /** HTML de una etiqueta de necesidad: icono, texto y borde ademas del color. */
    function etiqueta(nombreCategoria) {
        const def = categorias[nombreCategoria];
        if (!def) { return ''; }
        return '<span class="ra-nec ra-nec--' + def.clase + '"><span class="ra-nec-icono" aria-hidden="true">' + def.icono + '</span> ' +
            escapar(t('Int_Cat_' + nombreCategoria)) + '</span>';
    }

    /** Edad legible a partir de segundos. */
    function edad(segundos) {
        if (segundos < 90) { return t('Int_Edad_Seg', Math.max(0, Math.round(segundos))); }
        return t('Int_Edad_Min', Math.round(segundos / 60));
    }

    /** Pitido corto con WebAudio (sin ficheros de audio). */
    function pitar() {
        try {
            const Contexto = window.AudioContext || window.webkitAudioContext;
            if (!Contexto) { return; }
            const contexto = new Contexto();
            const oscilador = contexto.createOscillator();
            const ganancia = contexto.createGain();
            oscilador.type = 'sine';
            oscilador.frequency.value = 880;
            ganancia.gain.value = 0.08;
            oscilador.connect(ganancia);
            ganancia.connect(contexto.destination);
            oscilador.start();
            oscilador.stop(contexto.currentTime + 0.18);
            oscilador.onended = function () { contexto.close(); };
        } catch (e) { /* sin audio: el aviso visual sigue funcionando */ }
    }

    return {
        t: t,
        escapar: escapar,
        pedir: pedir,
        mensajeDe: mensajeDe,
        mostrarMensaje: mostrarMensaje,
        conectarHub: conectarHub,
        pintarConexion: pintarConexion,
        etiqueta: etiqueta,
        edad: edad,
        pitar: pitar,
        categorias: categorias
    };
})();
