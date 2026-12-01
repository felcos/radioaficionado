'use strict';

// Operacion en vivo del propietario: waterfall y spots del DX Cluster de su servicio local (solo lectura).
// El espectro llega como LineaEspectroRemotaDto (magnitudes comprimidas en base64, un byte por celda) y los spots como SpotDxRemotoDto.
const OperacionVivo = (function () {
    const MAX_SPOTS = 40;

    function el(id) { return document.getElementById(id); }

    function ponerEstado(clave) {
        const raiz = el('opv-raiz');
        const estado = el('opv-estado');
        if (!raiz || !estado) { return; }
        estado.textContent = raiz.getAttribute('data-estado-' + clave) || '';
    }

    let rampa = null;

    function colorCelda(valor) {
        // Devuelve [r, g, b] de la rampa del tema activo (RaTemas.rampaWaterfall); sin ella, escala de grises.
        if (rampa === null) {
            rampa = (typeof RaTemas !== 'undefined' && RaTemas.rampaWaterfall) ? RaTemas.rampaWaterfall(256) : [];
        }
        return rampa[Math.max(0, Math.min(rampa.length - 1, valor))] || [valor, valor, valor];
    }

    function pintarLinea(linea) {
        const canvas = el('opv-waterfall');
        if (!canvas || !linea || !linea.magnitudesComprimidas) { return; }
        const bin = atob(linea.magnitudesComprimidas);
        if (bin.length === 0) { return; }
        const ctx = canvas.getContext('2d');
        // Desplaza el contenido una fila hacia abajo y pinta la nueva arriba.
        ctx.drawImage(canvas, 0, 0, canvas.width, canvas.height - 1, 0, 1, canvas.width, canvas.height - 1);
        const ancho = canvas.width;
        const fila = ctx.createImageData(ancho, 1);
        for (let x = 0; x < ancho; x++) {
            const i = Math.min(bin.length - 1, Math.floor((x / ancho) * bin.length));
            const c = colorCelda(bin.charCodeAt(i));
            fila.data[x * 4] = c[0];
            fila.data[x * 4 + 1] = c[1];
            fila.data[x * 4 + 2] = c[2];
            fila.data[x * 4 + 3] = 255;
        }
        ctx.putImageData(fila, 0, 0);
    }

    function celda(texto, clase) {
        const td = document.createElement('td');
        td.textContent = texto;
        if (clase) { td.className = clase; }
        return td;
    }

    function anadirSpot(spot) {
        const cuerpo = el('opv-spots');
        if (!cuerpo || !spot) { return; }
        const sin = el('opv-sin-spots');
        const caja = el('opv-spots-caja');
        if (sin) { sin.hidden = true; }
        if (caja) { caja.hidden = false; }
        const fila = document.createElement('tr');
        const hora = new Date(spot.horaUtc);
        fila.appendChild(celda(isNaN(hora) ? '' : hora.toLocaleTimeString()));
        fila.appendChild(celda(spot.dx, 'fw-bold text-ra-acento'));
        fila.appendChild(celda((spot.frecuenciaHz / 1000).toFixed(1)));
        fila.appendChild(celda(spot.spotteador));
        cuerpo.prepend(fila);
        while (cuerpo.children.length > MAX_SPOTS) { cuerpo.removeChild(cuerpo.lastChild); }
    }

    function iniciar() {
        if (!el('opv-raiz') || typeof signalR === 'undefined') { return; }
        const conexion = new signalR.HubConnectionBuilder()
            .withUrl('/hubs/relay-rig')
            .withAutomaticReconnect()
            .build();
        conexion.on('RecibirLineaEspectro', pintarLinea);
        conexion.on('RecibirSpotDx', anadirSpot);
        conexion.on('RecibirConexionServicio', function (conectado) { ponerEstado(conectado ? 'conectado' : 'desconectado'); });
        conexion.onreconnecting(function () { ponerEstado('conectando'); });
        conexion.onreconnected(function () { ponerEstado('conectado'); });
        conexion.onclose(function () { ponerEstado('desconectado'); });
        conexion.start().then(function () { ponerEstado('conectado'); }).catch(function () { ponerEstado('desconectado'); });
    }

    document.addEventListener('DOMContentLoaded', iniciar);
    return { pintarLinea: pintarLinea, anadirSpot: anadirSpot };
})();
