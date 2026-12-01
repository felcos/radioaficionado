'use strict';

/**
 * Panadapter interactivo del SDR (espectro + waterfall) para la pagina SDR del Servicio y para la pagina de invitado de la Web.
 * Solo escucha: no conoce ninguna orden de transmision; todo lo que hace es pedir al anfitrion que sintonice o cambie un filtro.
 *
 * Interaccion: clic = sintonizar; Ctrl+clic o clic derecho = pedir un receptor nuevo; arrastrar el espectro = desplazar la vista;
 * arrastrar un borde del filtro = cambiar el ancho; rueda = zoom en el cursor (Mays+rueda = desplazar); teclado en el espectro
 * (ver SdrPan_Alt). Los colores salen de los tokens del tema (--tema-*) y de RaTemas.rampaWaterfall; cambian en caliente.
 *
 * Los textos salen del bloque JSON <script id="sdrpan-textos"> de la pagina (i18n es/en); este fichero no lleva literales de usuario.
 * La copia de la Web (src/RadioAficionado.Web/wwwroot/js/sdrPanadapter.js) debe ser identica: un test lo comprueba.
 */
const SdrPanadapter = (function () {
    const ANCHO_POR_DEFECTO = [6000, 12000, 180000, 2400, 2400, 500];
    const ZOOM_MAXIMO = 512;
    const AGARRE_PX = 8;
    const UMBRAL_ARRASTRE_PX = 4;
    const ALTO_BANDAS = 15;
    const ALTO_EJE = 16;

    // Rangos aproximados de aficionado (region 1) y de otros servicios habituales. Orientativos: la autoridad es siempre el Servicio.
    const BANDAS = [
        { d: 1810000, h: 2000000, n: '160 m', a: true },
        { d: 3500000, h: 3800000, n: '80 m', a: true },
        { d: 5351500, h: 5366500, n: '60 m', a: true },
        { d: 7000000, h: 7200000, n: '40 m', a: true },
        { d: 10100000, h: 10150000, n: '30 m', a: true },
        { d: 14000000, h: 14350000, n: '20 m', a: true },
        { d: 18068000, h: 18168000, n: '17 m', a: true },
        { d: 21000000, h: 21450000, n: '15 m', a: true },
        { d: 24890000, h: 24990000, n: '12 m', a: true },
        { d: 28000000, h: 29700000, n: '10 m', a: true },
        { d: 50000000, h: 52000000, n: '6 m', a: true },
        { d: 70000000, h: 70500000, n: '4 m', a: true },
        { d: 144000000, h: 146000000, n: '2 m', a: true },
        { d: 430000000, h: 440000000, n: '70 cm', a: true },
        { d: 1240000000, h: 1300000000, n: '23 cm', a: true },
        { d: 87500000, h: 108000000, n: 'FM', a: false },
        { d: 118000000, h: 137000000, n: 'AIR', a: false }
    ];

    // ------------------------------------------------------------------ calculos puros (se prueban sin DOM)

    function limitar(v, minimo, maximo) { return Math.max(minimo, Math.min(maximo, v)); }

    /** Rango de frecuencias que cubre una linea de espectro. */
    function rangoCompleto(linea) {
        const n = linea.magnitudes.length;
        return { desde: linea.frecuenciaMinHz, hasta: linea.frecuenciaMinHz + linea.resolucionHz * Math.max(1, n - 1) };
    }

    /** Ventana visible para un zoom y un centro, siempre dentro del rango completo. */
    function ventanaDe(completo, zoom, centroHz) {
        const total = completo.hasta - completo.desde;
        const ancho = total / Math.max(1, zoom);
        const centro = limitar(centroHz, completo.desde + ancho / 2, completo.hasta - ancho / 2);
        return { desde: centro - ancho / 2, hasta: centro + ancho / 2 };
    }

    function frecuenciaDeX(x, anchoPx, ventana) {
        return ventana.desde + limitar(x / Math.max(1, anchoPx), 0, 1) * (ventana.hasta - ventana.desde);
    }

    function xDeFrecuencia(f, anchoPx, ventana) {
        return (f - ventana.desde) / (ventana.hasta - ventana.desde) * anchoPx;
    }

    /** Bordes del filtro de un receptor segun el modo (USB hacia arriba, LSB hacia abajo, resto centrado). Modo: 0 AM, 1 FM estrecha, 2 FM ancha, 3 USB, 4 LSB, 5 CW. */
    function bordesFiltro(modo, frecuenciaHz, anchoHz) {
        const ancho = anchoHz > 0 ? anchoHz : (ANCHO_POR_DEFECTO[modo] || 3000);
        if (modo === 3) { return { desde: frecuenciaHz, hasta: frecuenciaHz + ancho }; }
        if (modo === 4) { return { desde: frecuenciaHz - ancho, hasta: frecuenciaHz }; }
        return { desde: frecuenciaHz - ancho / 2, hasta: frecuenciaHz + ancho / 2 };
    }

    /** Ancho nuevo al arrastrar un borde ('desde' o 'hasta') hasta la frecuencia f. Minimo 50 Hz, redondeado a 50 Hz. */
    function anchoDesdeBorde(modo, frecuenciaHz, f, borde) {
        let ancho;
        if (modo === 3) { ancho = f - frecuenciaHz; } else if (modo === 4) { ancho = frecuenciaHz - f; } else { ancho = Math.abs(f - frecuenciaHz) * 2; }
        if (modo === 3 && borde === 'desde') { ancho = 0; }
        return Math.max(50, Math.round(ancho / 50) * 50);
    }

    /** Paso "bonito" (1, 2, 5 por potencia de diez) para las marcas del eje, de modo que haya unas 6 en pantalla. */
    function pasoDeEje(spanHz) {
        const bruto = spanHz / 6;
        const potencia = Math.pow(10, Math.floor(Math.log10(Math.max(1, bruto))));
        const f = bruto / potencia;
        const base = f < 1.5 ? 1 : (f < 3.5 ? 2 : (f < 7.5 ? 5 : 10));
        return base * potencia;
    }

    /** Ajusta f a la rejilla del paso. */
    function ajustarAPaso(f, paso) { return paso > 0 ? Math.round(f / paso) * paso : f; }

    /** Formato corto de una frecuencia: MHz con los decimales que pide el zoom. */
    function formatearFrecuencia(f, spanHz) {
        const decimales = spanHz > 2e6 ? 2 : (spanHz > 2e5 ? 3 : (spanHz > 2e4 ? 4 : 5));
        return (f / 1e6).toFixed(decimales);
    }

    /** Indice 0-255 de la rampa para un byte de magnitud y un rango de contraste (piso y techo en bytes). */
    function indiceDeColor(valor, piso, techo) {
        const rango = Math.max(1, techo - piso);
        return limitar(Math.round((valor - piso) / rango * 255), 0, 255);
    }

    /** Convierte las magnitudes recibidas (SignalR JSON entrega byte[] como base64; tambien se admite una lista) en bytes. */
    function aBytes(magnitudes) {
        if (typeof magnitudes === 'string') {
            const bin = atob(magnitudes);
            const bytes = new Uint8Array(bin.length);
            for (let i = 0; i < bin.length; i++) { bytes[i] = bin.charCodeAt(i); }
            return bytes;
        }
        return Uint8Array.from(magnitudes || []);
    }

    /** Mapa pixel a rango de bins (maximo por pixel al reducir, para no perder senales estrechas). */
    function mapaDeBins(anchoPx, ventana, linea) {
        const n = linea.magnitudes.length;
        const bajo = new Int32Array(anchoPx);
        const alto = new Int32Array(anchoPx);
        const base = linea.frecuenciaMinHz;
        const res = linea.resolucionHz;
        for (let x = 0; x < anchoPx; x++) {
            const f0 = frecuenciaDeX(x, anchoPx, ventana);
            const f1 = frecuenciaDeX(x + 1, anchoPx, ventana);
            let b0 = Math.floor((f0 - base) / res);
            let b1 = Math.floor((f1 - base) / res);
            b0 = limitar(b0, 0, n - 1);
            b1 = limitar(Math.max(b0, b1), 0, n - 1);
            bajo[x] = b0;
            alto[x] = b1;
        }
        return { bajo: bajo, alto: alto };
    }

    // ------------------------------------------------------------------ textos

    let textosPagina = null;

    function cargarTextos() {
        if (textosPagina) { return textosPagina; }
        textosPagina = {};
        const nodo = document.getElementById('sdrpan-textos');
        if (nodo) {
            try { textosPagina = JSON.parse(nodo.textContent || '{}'); } catch (e) { textosPagina = {}; }
        }
        return textosPagina;
    }

    /** Texto de la clave con {0}, {1}... sustituidos. */
    function t(clave) {
        const dic = cargarTextos();
        let texto = Object.prototype.hasOwnProperty.call(dic, clave) ? dic[clave] : clave;
        for (let i = 1; i < arguments.length; i++) {
            texto = texto.split('{' + (i - 1) + '}').join(String(arguments[i]));
        }
        return texto;
    }

    function token(nombre, respaldo) {
        const v = getComputedStyle(document.documentElement).getPropertyValue(nombre).trim();
        return v || respaldo;
    }

    // ------------------------------------------------------------------ componente

    /**
     * Crea un panadapter sobre dos lienzos.
     * @param {object} o opciones: espectro, waterfall (canvas), alSintonizar(f, nuevo), alFiltro(id, anchoHz), alSeleccionar(id),
     *   alAjustarFrecuencia(deltaHz), alActivar(), alAnunciar(texto), alCursor(f|null), historial (lineas del waterfall), bandas (true por defecto).
     */
    function crear(o) {
        const cv = o.espectro;
        const cw = o.waterfall;
        const ge = cv.getContext('2d');
        const gw = cw ? cw.getContext('2d') : null;
        const maxHistorial = o.historial || 400;
        const est = {
            linea: null,
            historial: [],
            zoom: 1,
            centro: 0,
            canales: [],
            marcadores: [],
            bandas: o.bandas === false ? [] : BANDAS,
            paso: 100,
            picos: null,
            verPicos: true,
            piso: 0,
            techo: 255,
            cursorX: null,
            arrastre: null,
            rampa: null,
            claveTema: null,
            pendiente: false,
            diseno: ''
        };

        function anunciar(texto) { if (o.alAnunciar) { o.alAnunciar(texto); } }

        function rampa() {
            const clave = document.documentElement.getAttribute('data-tema') || '';
            if (!est.rampa || est.claveTema !== clave) {
                est.claveTema = clave;
                est.rampa = (typeof RaTemas !== 'undefined' && RaTemas.rampaWaterfall) ? RaTemas.rampaWaterfall(256) : null;
            }
            return est.rampa;
        }

        function ventana() {
            if (!est.linea) { return null; }
            return ventanaDe(rangoCompleto(est.linea), est.zoom, est.centro);
        }

        function ajustarLienzos() {
            [cv, cw].forEach(function (c) {
                if (!c || !c.parentElement) { return; }
                const ancho = Math.floor(c.getBoundingClientRect().width);
                if (ancho >= 200 && c.width !== ancho) { c.width = ancho; }
            });
        }

        function pedirDibujo() {
            if (est.pendiente) { return; }
            est.pendiente = true;
            const marco = window.requestAnimationFrame || function (f) { return setTimeout(f, 16); };
            marco(function () { est.pendiente = false; dibujar(); });
        }

        // -------------------------------------------------------------- dibujo

        function dibujarEjeYBandas(g, w, v, alto, conBandas) {
            const span = v.hasta - v.desde;
            const paso = pasoDeEje(span);
            g.strokeStyle = token('--tema-borde-suave', 'GrayText');
            g.fillStyle = token('--tema-texto-tenue', 'GrayText');
            g.lineWidth = 1;
            g.font = '11px sans-serif';
            g.textBaseline = 'alphabetic';
            const primero = Math.ceil(v.desde / paso) * paso;
            for (let f = primero; f <= v.hasta; f += paso) {
                const x = Math.round(xDeFrecuencia(f, w, v)) + 0.5;
                g.beginPath();
                g.moveTo(x, ALTO_BANDAS);
                g.lineTo(x, alto - ALTO_EJE);
                g.stroke();
                g.fillText(formatearFrecuencia(f, span), Math.min(w - 44, Math.max(2, x + 2)), alto - 4);
            }
            for (let db = 1; db < 5; db++) {
                const y = Math.round(ALTO_BANDAS + (alto - ALTO_BANDAS - ALTO_EJE) * db / 5) + 0.5;
                g.beginPath();
                g.moveTo(0, y);
                g.lineTo(w, y);
                g.stroke();
            }
            if (!conBandas) { return; }
            g.font = '10px sans-serif';
            est.bandas.forEach(function (b) {
                if (b.h < v.desde || b.d > v.hasta) { return; }
                const x0 = Math.max(0, xDeFrecuencia(b.d, w, v));
                const x1 = Math.min(w, xDeFrecuencia(b.h, w, v));
                g.fillStyle = token(b.a ? '--tema-correcto-fondo' : '--tema-info-fondo', 'Canvas');
                g.fillRect(x0, 0, Math.max(1, x1 - x0), ALTO_BANDAS - 2);
                g.fillStyle = token(b.a ? '--tema-correcto-texto' : '--tema-info-texto', 'CanvasText');
                if (x1 - x0 > 26) { g.fillText(b.n, x0 + 3, ALTO_BANDAS - 5); }
            });
        }

        function dibujarCanales(g, w, alto, v, conAsas, arriba, abajo) {
            const activo = est.canales.find(function (c) { return c.activo; });
            g.font = '12px sans-serif';
            est.canales.forEach(function (c) {
                const bordes = bordesFiltro(c.modo, c.frecuenciaHz, c.anchoHz);
                const x0 = xDeFrecuencia(bordes.desde, w, v);
                const x1 = xDeFrecuencia(bordes.hasta, w, v);
                const xc = xDeFrecuencia(c.frecuenciaHz, w, v);
                if (x1 < 0 || x0 > w) { return; }
                g.globalAlpha = c.activo ? 0.32 : 0.18;
                g.fillStyle = token('--tema-aviso', 'Mark');
                g.fillRect(x0, arriba, Math.max(2, x1 - x0), alto - arriba - abajo);
                g.globalAlpha = 1;
                g.strokeStyle = token(c.activo ? '--tema-texto' : '--tema-aviso', 'CanvasText');
                g.lineWidth = c.activo ? 2 : 1;
                g.beginPath();
                g.moveTo(xc + 0.5, arriba);
                g.lineTo(xc + 0.5, alto - abajo);
                g.stroke();
                g.fillStyle = token('--tema-texto', 'CanvasText');
                g.fillText('#' + c.id + ' ' + (c.etiqueta || ''), Math.min(w - 60, Math.max(2, xc + 4)), arriba + 12);
                if (conAsas && c === activo) {
                    g.fillStyle = token('--tema-acento', 'Highlight');
                    [x0, x1].forEach(function (x) { g.fillRect(x - 3, (alto + arriba - abajo) / 2 - 12, 6, 24); });
                }
            });
        }

        function dibujarMarcadores(g, w, alto, v) {
            g.font = '11px sans-serif';
            let escalon = 0;
            est.marcadores.forEach(function (m) {
                if (m.frecuenciaHz < v.desde || m.frecuenciaHz > v.hasta) { return; }
                const x = Math.round(xDeFrecuencia(m.frecuenciaHz, w, v)) + 0.5;
                g.strokeStyle = token('--tema-info', 'LinkText');
                g.setLineDash([3, 3]);
                g.beginPath();
                g.moveTo(x, ALTO_BANDAS);
                g.lineTo(x, alto - ALTO_EJE);
                g.stroke();
                g.setLineDash([]);
                g.fillStyle = token('--tema-info', 'LinkText');
                g.fillText('▼ ' + m.texto, Math.min(w - 80, x + 2), ALTO_BANDAS + 26 + (escalon++ % 3) * 12);
            });
        }

        function dibujarEspectro() {
            const w = cv.width;
            const alto = cv.height;
            ge.clearRect(0, 0, w, alto);
            const v = ventana();
            if (!v) { return; }
            dibujarEjeYBandas(ge, w, v, alto, true);
            const linea = est.linea;
            const mapa = mapaDeBins(w, v, linea);
            const zona = alto - ALTO_BANDAS - ALTO_EJE;
            const yDe = function (valor) { return alto - ALTO_EJE - limitar(valor / 255, 0, 1) * zona; };
            const columna = function (arreglo, x) {
                let m = 0;
                for (let b = mapa.bajo[x]; b <= mapa.alto[x]; b++) { if (arreglo[b] > m) { m = arreglo[b]; } }
                return m;
            };
            ge.beginPath();
            ge.moveTo(0, alto - ALTO_EJE);
            for (let x = 0; x < w; x++) { ge.lineTo(x, yDe(columna(linea.magnitudes, x))); }
            ge.lineTo(w, alto - ALTO_EJE);
            ge.closePath();
            ge.globalAlpha = 0.18;
            ge.fillStyle = token('--tema-acento', 'Highlight');
            ge.fill();
            ge.globalAlpha = 1;
            ge.strokeStyle = token('--tema-acento', 'Highlight');
            ge.lineWidth = 1.5;
            ge.beginPath();
            for (let x = 0; x < w; x++) {
                const y = yDe(columna(linea.magnitudes, x));
                if (x === 0) { ge.moveTo(x, y); } else { ge.lineTo(x, y); }
            }
            ge.stroke();
            if (est.verPicos && est.picos && est.picos.length === linea.magnitudes.length) {
                ge.strokeStyle = token('--tema-aviso', 'Mark');
                ge.lineWidth = 1;
                ge.beginPath();
                for (let x = 0; x < w; x++) {
                    const y = yDe(columna(est.picos, x));
                    if (x === 0) { ge.moveTo(x, y); } else { ge.lineTo(x, y); }
                }
                ge.stroke();
            }
            dibujarMarcadores(ge, w, alto, v);
            dibujarCanales(ge, w, alto, v, true, ALTO_BANDAS, ALTO_EJE);
            if (est.cursorX !== null) {
                ge.strokeStyle = token('--tema-texto', 'CanvasText');
                ge.lineWidth = 1;
                ge.globalAlpha = 0.5;
                ge.beginPath();
                ge.moveTo(est.cursorX + 0.5, ALTO_BANDAS);
                ge.lineTo(est.cursorX + 0.5, alto - ALTO_EJE);
                ge.stroke();
                ge.globalAlpha = 1;
            }
        }

        function dibujarWaterfall() {
            if (!gw) { return; }
            const w = cw.width;
            const alto = cw.height;
            gw.clearRect(0, 0, w, alto);
            const v = ventana();
            if (!v || est.historial.length === 0) { return; }
            const colores = rampa();
            const imagen = gw.createImageData(w, alto);
            const datos = imagen.data;
            const mapa = mapaDeBins(w, v, est.linea);
            const filas = Math.min(alto, est.historial.length);
            for (let r = 0; r < filas; r++) {
                const fila = est.historial[r];
                const base = r * w * 4;
                for (let x = 0; x < w; x++) {
                    let m = 0;
                    for (let b = mapa.bajo[x]; b <= mapa.alto[x]; b++) { if (fila[b] > m) { m = fila[b]; } }
                    const idx = indiceDeColor(m, est.piso, est.techo);
                    const c = colores ? colores[idx] : [idx, idx, idx];
                    const p = base + x * 4;
                    datos[p] = c[0];
                    datos[p + 1] = c[1];
                    datos[p + 2] = c[2];
                    datos[p + 3] = 255;
                }
            }
            gw.putImageData(imagen, 0, 0);
            dibujarCanales(gw, w, alto, v, false, 0, 0);
            if (est.cursorX !== null) {
                gw.strokeStyle = token('--tema-texto', 'CanvasText');
                gw.globalAlpha = 0.5;
                gw.beginPath();
                gw.moveTo(est.cursorX + 0.5, 0);
                gw.lineTo(est.cursorX + 0.5, alto);
                gw.stroke();
                gw.globalAlpha = 1;
            }
        }

        function dibujar() {
            dibujarEspectro();
            dibujarWaterfall();
        }

        // -------------------------------------------------------------- datos

        function linea(recibida) {
            const l = { magnitudes: aBytes(recibida.magnitudes), resolucionHz: recibida.resolucionHz, frecuenciaMinHz: recibida.frecuenciaMinHz };
            if (l.magnitudes.length < 2 || !(l.resolucionHz > 0)) { return; }
            const nuevoDiseno = l.frecuenciaMinHz + '|' + l.resolucionHz + '|' + l.magnitudes.length;
            if (nuevoDiseno !== est.diseno) {
                est.diseno = nuevoDiseno;
                est.historial = [];
                est.picos = null;
                est.zoom = 1;
                const completo = rangoCompleto(l);
                est.centro = (completo.desde + completo.hasta) / 2;
            }
            est.linea = l;
            const copia = l.magnitudes;
            est.historial.unshift(copia);
            if (est.historial.length > maxHistorial) { est.historial.pop(); }
            if (!est.picos) { est.picos = Uint8Array.from(copia); } else {
                for (let i = 0; i < copia.length; i++) {
                    est.picos[i] = copia[i] > est.picos[i] ? copia[i] : Math.max(copia[i], est.picos[i] - 1);
                }
            }
            pedirDibujo();
        }

        function establecerCanales(lista) { est.canales = lista || []; pedirDibujo(); }
        function establecerMarcadores(lista) { est.marcadores = lista || []; pedirDibujo(); }
        function establecerBandas(lista) { est.bandas = lista || []; pedirDibujo(); }

        function limpiar() {
            est.linea = null;
            est.historial = [];
            est.picos = null;
            est.diseno = '';
            ge.clearRect(0, 0, cv.width, cv.height);
            if (gw) { gw.clearRect(0, 0, cw.width, cw.height); }
        }

        // -------------------------------------------------------------- zoom y desplazamiento

        function describirVista() {
            const v = ventana();
            if (!v) { return; }
            anunciar(t('SdrPan_Vista', est.zoom.toFixed(1), formatearFrecuencia(v.desde, v.hasta - v.desde), formatearFrecuencia(v.hasta, v.hasta - v.desde)));
        }

        function zoomEn(factor, fAncla) {
            if (!est.linea) { return; }
            const antes = ventana();
            const ancla = fAncla === undefined ? (antes.desde + antes.hasta) / 2 : fAncla;
            const proporcion = (ancla - antes.desde) / (antes.hasta - antes.desde);
            est.zoom = limitar(est.zoom * factor, 1, ZOOM_MAXIMO);
            const total = rangoCompleto(est.linea);
            const ancho = (total.hasta - total.desde) / est.zoom;
            est.centro = ancla - proporcion * ancho + ancho / 2;
            est.centro = (ventana().desde + ventana().hasta) / 2;
            pedirDibujo();
        }

        function desplazar(fraccion) {
            const v = ventana();
            if (!v) { return; }
            est.centro += (v.hasta - v.desde) * fraccion;
            est.centro = (ventana().desde + ventana().hasta) / 2;
            pedirDibujo();
        }

        function reiniciarZoom() {
            if (!est.linea) { return; }
            const completo = rangoCompleto(est.linea);
            est.zoom = 1;
            est.centro = (completo.desde + completo.hasta) / 2;
            pedirDibujo();
        }

        function centrarEnCanal() {
            const c = est.canales.find(function (x) { return x.activo; }) || est.canales[0];
            if (!c || !est.linea) { return; }
            est.centro = c.frecuenciaHz;
            est.centro = (ventana().desde + ventana().hasta) / 2;
            pedirDibujo();
        }

        // -------------------------------------------------------------- raton, tactil y teclado

        // Pellizco tactil (dos dedos): zoom alrededor del punto medio. Los punteros activos se siguen por su identificador.
        const punteros = new Map();

        function distanciaDedos() {
            const p = Array.from(punteros.values());
            return p.length < 2 ? 0 : Math.hypot(p[0].x - p[1].x, p[0].y - p[1].y);
        }

        function puntoMedioX(lienzo) {
            const p = Array.from(punteros.values());
            const rect = lienzo.getBoundingClientRect();
            return ((p[0].x + p[1].x) / 2 - rect.left) / Math.max(1, rect.width) * lienzo.width;
        }

        function xLocal(evento, lienzo) {
            const rect = lienzo.getBoundingClientRect();
            return (evento.clientX - rect.left) / Math.max(1, rect.width) * lienzo.width;
        }

        function canalActivo() { return est.canales.find(function (c) { return c.activo; }) || null; }

        function asaBajoElPuntero(x, v, ancho) {
            const c = canalActivo();
            if (!c) { return null; }
            const b = bordesFiltro(c.modo, c.frecuenciaHz, c.anchoHz);
            const x0 = xDeFrecuencia(b.desde, ancho, v);
            const x1 = xDeFrecuencia(b.hasta, ancho, v);
            if (Math.abs(x - x1) <= AGARRE_PX) { return { canal: c, borde: 'hasta' }; }
            if (Math.abs(x - x0) <= AGARRE_PX && !(c.modo === 3)) { return { canal: c, borde: 'desde' }; }
            return null;
        }

        function marcadorCerca(x, v, ancho) {
            return est.marcadores.find(function (m) { return Math.abs(xDeFrecuencia(m.frecuenciaHz, ancho, v) - x) <= AGARRE_PX; }) || null;
        }

        function canalCerca(x, v, ancho) {
            return est.canales.find(function (c) {
                const b = bordesFiltro(c.modo, c.frecuenciaHz, c.anchoHz);
                return x >= xDeFrecuencia(b.desde, ancho, v) && x <= xDeFrecuencia(b.hasta, ancho, v);
            }) || null;
        }

        function alPulsar(evento, lienzo, conAsas) {
            const v = ventana();
            if (!v || evento.button !== 0) { return; }
            punteros.set(evento.pointerId, { x: evento.clientX, y: evento.clientY });
            if (punteros.size === 2) {
                // Segundo dedo: empieza el pellizco y se cancela cualquier arrastre o sintonizacion pendiente.
                est.arrastre = null;
                est.pellizco = { distancia: distanciaDedos() };
                try { lienzo.setPointerCapture(evento.pointerId); } catch (e) { /* sin captura */ }
                return;
            }
            if (punteros.size > 2) { return; }
            const x = xLocal(evento, lienzo);
            const asa = conAsas ? asaBajoElPuntero(x, v, lienzo.width) : null;
            est.arrastre = asa
                ? { tipo: 'filtro', canal: asa.canal, borde: asa.borde, ancho: asa.canal.anchoHz }
                : { tipo: 'vista', x0: x, centro0: est.centro, movido: false, ctrl: evento.ctrlKey || evento.metaKey };
            try { lienzo.setPointerCapture(evento.pointerId); } catch (e) { /* sin captura: el arrastre sigue por los eventos del lienzo */ }
            if (lienzo.focus && lienzo === cv) { lienzo.focus({ preventScroll: true }); }
        }

        function alMover(evento, lienzo, conAsas) {
            const v = ventana();
            if (!v) { return; }
            if (punteros.has(evento.pointerId)) { punteros.set(evento.pointerId, { x: evento.clientX, y: evento.clientY }); }
            if (est.pellizco && punteros.size === 2) {
                const nueva = distanciaDedos();
                const factor = factorDePellizco(est.pellizco.distancia, nueva);
                if (factor !== 1) {
                    zoomEn(factor, frecuenciaDeX(puntoMedioX(lienzo), lienzo.width, v));
                    est.pellizco.distancia = nueva;
                    describirVista();
                }
                return;
            }
            const x = xLocal(evento, lienzo);
            est.cursorX = x;
            const f = frecuenciaDeX(x, lienzo.width, v);
            if (o.alCursor) { o.alCursor(f, v.hasta - v.desde); }
            const a = est.arrastre;
            if (a && a.tipo === 'filtro') {
                const ancho = anchoDesdeBorde(a.canal.modo, a.canal.frecuenciaHz, f, a.borde);
                a.canal.anchoHz = ancho;
                a.ancho = ancho;
                lienzo.style.cursor = 'ew-resize';
            } else if (a && a.tipo === 'vista') {
                if (Math.abs(x - a.x0) > UMBRAL_ARRASTRE_PX) { a.movido = true; }
                if (a.movido) {
                    const span = v.hasta - v.desde;
                    est.centro = a.centro0 - (x - a.x0) / lienzo.width * span;
                    est.centro = (ventana().desde + ventana().hasta) / 2;
                    lienzo.style.cursor = 'grabbing';
                }
            } else {
                lienzo.style.cursor = (conAsas && asaBajoElPuntero(x, v, lienzo.width)) ? 'ew-resize' : (marcadorCerca(x, v, lienzo.width) ? 'pointer' : 'crosshair');
            }
            pedirDibujo();
        }

        function alSoltar(evento, lienzo) {
            punteros.delete(evento.pointerId);
            if (est.pellizco) {
                // Al levantar un dedo termina el pellizco y no se sintoniza (el dedo restante no es un toque).
                if (punteros.size < 2) { est.pellizco = null; est.arrastre = null; }
                try { lienzo.releasePointerCapture(evento.pointerId); } catch (e) { /* sin captura */ }
                return;
            }
            const a = est.arrastre;
            est.arrastre = null;
            lienzo.style.cursor = 'crosshair';
            try { lienzo.releasePointerCapture(evento.pointerId); } catch (e) { /* sin captura */ }
            const v = ventana();
            if (!a || !v) { return; }
            if (a.tipo === 'filtro') {
                if (o.alFiltro) { o.alFiltro(a.canal.id, a.ancho); }
                anunciar(t('SdrPan_Filtro', a.ancho));
                return;
            }
            if (a.movido) { describirVista(); return; }
            const x = xLocal(evento, lienzo);
            const marcador = marcadorCerca(x, v, lienzo.width);
            const f = marcador ? marcador.frecuenciaHz : ajustarAPaso(frecuenciaDeX(x, lienzo.width, v), est.paso);
            if (!marcador && o.alSeleccionar) {
                const sel = canalCerca(x, v, lienzo.width);
                if (sel && !sel.activo) { o.alSeleccionar(sel.id); return; }
            }
            if (o.alSintonizar) { o.alSintonizar(f, a.ctrl); }
        }

        function alRueda(evento, lienzo) {
            const v = ventana();
            if (!v) { return; }
            evento.preventDefault();
            if (evento.shiftKey) {
                desplazar(evento.deltaY > 0 ? 0.15 : -0.15);
                return;
            }
            zoomEn(evento.deltaY < 0 ? 1.25 : 0.8, frecuenciaDeX(xLocal(evento, lienzo), lienzo.width, v));
            describirVista();
        }

        function alMenuContextual(evento, lienzo) {
            const v = ventana();
            if (!v) { return; }
            evento.preventDefault();
            if (o.alSintonizar) { o.alSintonizar(ajustarAPaso(frecuenciaDeX(xLocal(evento, lienzo), lienzo.width, v), est.paso), true); }
        }

        function alTecla(evento) {
            const v = ventana();
            let usada = true;
            const tecla = evento.key;
            if ((tecla === 'ArrowLeft' || tecla === 'ArrowRight') && (evento.ctrlKey || evento.metaKey)) {
                desplazar(tecla === 'ArrowRight' ? 0.25 : -0.25);
                describirVista();
            } else if (tecla === 'ArrowLeft' || tecla === 'ArrowRight') {
                const delta = est.paso * (evento.shiftKey ? 10 : 1) * (tecla === 'ArrowRight' ? 1 : -1);
                if (o.alAjustarFrecuencia) { o.alAjustarFrecuencia(delta); }
            } else if (tecla === 'PageUp' || tecla === 'PageDown') {
                desplazar(tecla === 'PageDown' ? 0.5 : -0.5);
                describirVista();
            } else if (tecla === '+' || tecla === '=') {
                zoomEn(1.5);
                describirVista();
            } else if (tecla === '-' || tecla === '_') {
                zoomEn(1 / 1.5);
                describirVista();
            } else if (tecla === '0') {
                reiniciarZoom();
                describirVista();
            } else if (tecla === 'Home') {
                centrarEnCanal();
                describirVista();
            } else if ((tecla === '[' || tecla === ']') && canalActivo()) {
                const c = canalActivo();
                const b = bordesFiltro(c.modo, c.frecuenciaHz, c.anchoHz);
                const actual = Math.round(b.hasta - b.desde);
                const nuevo = Math.max(50, actual + (tecla === ']' ? 1 : -1) * (evento.shiftKey ? 500 : 50));
                c.anchoHz = nuevo;
                if (o.alFiltro) { o.alFiltro(c.id, nuevo); }
                anunciar(t('SdrPan_Filtro', nuevo));
                pedirDibujo();
            } else if (tecla === 'Enter' && o.alActivar) {
                o.alActivar(v ? (v.desde + v.hasta) / 2 : 0);
            } else {
                usada = false;
            }
            if (usada) { evento.preventDefault(); }
        }

        function enlazarLienzo(lienzo, conAsas) {
            lienzo.style.touchAction = 'none';
            lienzo.addEventListener('pointerdown', function (e) { alPulsar(e, lienzo, conAsas); });
            lienzo.addEventListener('pointermove', function (e) { alMover(e, lienzo, conAsas); });
            lienzo.addEventListener('pointerup', function (e) { alSoltar(e, lienzo); });
            lienzo.addEventListener('pointercancel', function (e) { punteros.delete(e.pointerId); est.arrastre = null; if (punteros.size < 2) { est.pellizco = null; } });
            lienzo.addEventListener('pointerleave', function () {
                if (!est.arrastre) { est.cursorX = null; if (o.alCursor) { o.alCursor(null, 0); } pedirDibujo(); }
            });
            lienzo.addEventListener('wheel', function (e) { alRueda(e, lienzo); }, { passive: false });
            lienzo.addEventListener('contextmenu', function (e) { alMenuContextual(e, lienzo); });
        }

        enlazarLienzo(cv, true);
        if (cw) { enlazarLienzo(cw, false); }
        cv.addEventListener('keydown', alTecla);
        if (typeof ResizeObserver !== 'undefined' && cv.parentElement) {
            new ResizeObserver(function () { ajustarLienzos(); pedirDibujo(); }).observe(cv.parentElement);
        }
        if (typeof RaTemas !== 'undefined' && RaTemas.alCambiar) {
            RaTemas.alCambiar(function () { est.rampa = null; pedirDibujo(); });
        }
        ajustarLienzos();

        return {
            linea: linea,
            establecerCanales: establecerCanales,
            establecerMarcadores: establecerMarcadores,
            establecerBandas: establecerBandas,
            acercar: function () { zoomEn(1.5); describirVista(); },
            alejar: function () { zoomEn(1 / 1.5); describirVista(); },
            reiniciarZoom: function () { reiniciarZoom(); describirVista(); },
            centrarEnCanal: function () { centrarEnCanal(); describirVista(); },
            desplazar: desplazar,
            establecerPaso: function (p) { est.paso = p > 0 ? p : 100; },
            mostrarPicos: function (si) { est.verPicos = !!si; pedirDibujo(); },
            reiniciarPicos: function () { est.picos = null; },
            establecerContraste: function (piso, techo) { est.piso = limitar(piso, 0, 254); est.techo = limitar(techo, est.piso + 1, 255); pedirDibujo(); },
            limpiar: limpiar,
            redibujar: dibujar,
            estado: function () { return { zoom: est.zoom, centro: est.centro, paso: est.paso, lineas: est.historial.length }; }
        };
    }

    // Factor de zoom de un pellizco: razon entre la distancia nueva y la anterior, limitada a [0,5 ; 2] por evento.
    function factorDePellizco(anterior, nueva) {
        if (!(anterior > 0) || !(nueva > 0)) { return 1; }
        return Math.min(2, Math.max(0.5, nueva / anterior));
    }

    return {
        crear: crear,
        t: t,
        calculos: {
            factorDePellizco: factorDePellizco,
            rangoCompleto: rangoCompleto,
            ventanaDe: ventanaDe,
            frecuenciaDeX: frecuenciaDeX,
            xDeFrecuencia: xDeFrecuencia,
            bordesFiltro: bordesFiltro,
            anchoDesdeBorde: anchoDesdeBorde,
            pasoDeEje: pasoDeEje,
            ajustarAPaso: ajustarAPaso,
            formatearFrecuencia: formatearFrecuencia,
            indiceDeColor: indiceDeColor,
            aBytes: aBytes,
            mapaDeBins: mapaDeBins
        }
    };
})();
