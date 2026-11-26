'use strict';
// ra-temas.js: cambio de tema en caliente, persistencia y paleta de datos (graficos, waterfall, mapas).
// Origen unico compartido por la app de casa (Servicio) y la Web publica. Sin dependencias.
// Los colores NUNCA se escriben aqui: se leen de las variables CSS --tema-* que genera el catalogo.
const RaTemas = (function () {
    const EVENTO_CAMBIO = 'ra-tema-cambiado';
    const NOMBRE_COOKIE = 'ra_tema';
    const UN_ANIO_SEGUNDOS = 31536000;
    const NUMERO_DE_SERIES = 8;

    let configuracion = { urlGuardar: null, metodo: 'POST', usarCookie: false };
    let preferencia = '';
    let cachePaleta = null;
    let consultas = [];

    function raiz() {
        return document.documentElement;
    }

    /** Identificador del tema aplicado ahora mismo. */
    function temaActivo() {
        return raiz().getAttribute('data-tema') || 'azul-claro';
    }

    /** Preferencia elegida: id de tema, "automatico" o cadena vacia (sin elegir). */
    function preferenciaActual() {
        return preferencia;
    }

    /** "claro" u "oscuro" segun el tema activo. */
    function esquema() {
        return raiz().getAttribute('data-bs-theme') === 'dark' ? 'oscuro' : 'claro';
    }

    /** Valor de un token del tema activo (por ejemplo "texto" o "fondo-elevado"). */
    function color(token) {
        return getComputedStyle(raiz()).getPropertyValue('--tema-' + token).trim();
    }

    function analizarHex(valor) {
        const texto = (valor || '').trim();
        if (!/^#[0-9a-fA-F]{6}$/.test(texto)) { return [128, 128, 128]; }
        return [
            parseInt(texto.substr(1, 2), 16),
            parseInt(texto.substr(3, 2), 16),
            parseInt(texto.substr(5, 2), 16)
        ];
    }

    /**
     * Paleta de datos del tema activo: series de graficos, paradas del waterfall y colores base.
     * Se cachea y se invalida al cambiar de tema.
     */
    function paleta() {
        if (cachePaleta) { return cachePaleta; }
        const series = [];
        for (let i = 1; i <= NUMERO_DE_SERIES; i++) {
            series.push(color('dato-' + i));
        }
        const paradas = [];
        const total = parseInt(color('wf-paradas'), 10) || 0;
        for (let i = 0; i < total; i++) {
            paradas.push(color('wf-' + i));
        }
        cachePaleta = {
            tema: temaActivo(),
            esquema: esquema(),
            series: series,
            waterfall: paradas,
            texto: color('texto'),
            textoTenue: color('texto-tenue'),
            fondo: color('fondo'),
            fondoElevado: color('fondo-elevado'),
            fondoHundido: color('fondo-hundido'),
            borde: color('borde'),
            bordeSuave: color('borde-suave'),
            acento: color('acento'),
            correcto: color('correcto'),
            error: color('error'),
            aviso: color('aviso'),
            info: color('info'),
            filtroMapa: color('mapa-filtro') || 'none'
        };
        return cachePaleta;
    }

    /**
     * Rampa del waterfall: interpola linealmente las paradas del tema a N colores [r, g, b].
     * @param {number} pasos Numero de colores de la rampa (por defecto 256).
     */
    function rampaWaterfall(pasos) {
        const n = pasos || 256;
        const paradas = paleta().waterfall.map(analizarHex);
        const rampa = new Array(n);
        if (paradas.length === 0) {
            for (let i = 0; i < n; i++) { rampa[i] = [0, 0, 0]; }
            return rampa;
        }
        for (let i = 0; i < n; i++) {
            const posicion = (i / (n - 1)) * (paradas.length - 1);
            const bajo = Math.floor(posicion);
            const alto = Math.min(bajo + 1, paradas.length - 1);
            const t = posicion - bajo;
            rampa[i] = [
                Math.round(paradas[bajo][0] + (paradas[alto][0] - paradas[bajo][0]) * t),
                Math.round(paradas[bajo][1] + (paradas[alto][1] - paradas[bajo][1]) * t),
                Math.round(paradas[bajo][2] + (paradas[alto][2] - paradas[bajo][2]) * t)
            ];
        }
        return rampa;
    }

    /** Convierte un color hexadecimal y una opacidad (0 a 1) en una cadena de color con transparencia para canvas y Chart.js. */
    function conOpacidad(hex, opacidad) {
        const c = analizarHex(hex);
        const alfa = Math.round(Math.max(0, Math.min(1, opacidad)) * 255);
        return '#' + [c[0], c[1], c[2], alfa].map(function (n) {
            return ('0' + n.toString(16)).slice(-2);
        }).join('');
    }

    /** Registra una funcion que se ejecuta cada vez que cambia el tema (graficos, waterfall, mapas). */
    function alCambiar(funcion) {
        document.addEventListener(EVENTO_CAMBIO, function (evento) { funcion(evento.detail); });
    }

    /**
     * Ajusta los valores globales de Chart.js al tema y repinta los graficos existentes.
     * Cada grafico con colores propios debe usar RaTemas.paleta() y escuchar alCambiar().
     */
    function configurarChartJs(Chart) {
        if (!Chart || !Chart.defaults) { return; }
        const p = paleta();
        Chart.defaults.color = p.textoTenue;
        Chart.defaults.borderColor = p.bordeSuave;
        if (Chart.instances) {
            Object.keys(Chart.instances).forEach(function (clave) {
                const grafico = Chart.instances[clave];
                if (grafico && typeof grafico.update === 'function') { grafico.update('none'); }
            });
        }
    }

    const graficosRegistrados = [];

    /**
     * Pinta un grafico de Chart.js con la paleta del tema activo. Marcas propias que entiende:
     *  - dataset.raSerie (indice 0-7): color de linea/barra de la serie; raOpacidad: opacidad del relleno.
     *  - dataset.raPaleta (true): un color de la paleta por elemento (barras, tartas, donas).
     *  - dataset.raBordeFondo (true): borde del color de las tarjetas (separa los sectores).
     *  - escala.raSerie (indice 0-7): ejes del color de una serie.
     */
    function colorearGrafico(grafico) {
        if (!grafico || !grafico.data) { return; }
        const p = paleta();
        if (typeof Chart !== 'undefined') { configurarChartJs(Chart); }
        const opciones = grafico.options || (grafico.options = {});
        const plugins = opciones.plugins || (opciones.plugins = {});
        if (plugins.legend && plugins.legend.display !== false) {
            plugins.legend.labels = plugins.legend.labels || {};
            plugins.legend.labels.color = p.texto;
        }
        const escalas = opciones.scales || {};
        Object.keys(escalas).forEach(function (clave) {
            const escala = escalas[clave];
            const ticks = escala.ticks || (escala.ticks = {});
            const rejilla = escala.grid || (escala.grid = {});
            const serie = typeof escala.raSerie === 'number' ? p.series[escala.raSerie % p.series.length] : null;
            ticks.color = serie || p.textoTenue;
            rejilla.color = p.bordeSuave;
            if (escala.title) { escala.title.color = serie || p.textoTenue; }
        });
        (grafico.data.datasets || []).forEach(function (conjunto) {
            if (conjunto.raPaleta === true) {
                const total = (grafico.data.labels || []).length;
                const colores = [];
                for (let i = 0; i < total; i++) {
                    const base = p.series[i % p.series.length];
                    colores.push(i < p.series.length ? base : conOpacidad(base, 0.6));
                }
                conjunto.backgroundColor = colores;
                if (conjunto.raBordeFondo !== true) { conjunto.borderColor = colores; }
            }
            if (typeof conjunto.raSerie === 'number') {
                const base = p.series[conjunto.raSerie % p.series.length];
                conjunto.borderColor = base;
                conjunto.backgroundColor = conOpacidad(base, typeof conjunto.raOpacidad === 'number' ? conjunto.raOpacidad : 0.7);
                conjunto.pointBackgroundColor = base;
                conjunto.pointBorderColor = base;
            }
            if (conjunto.raBordeFondo === true) { conjunto.borderColor = p.fondoElevado; }
        });
        grafico.update('none');
    }

    /** Registra un grafico: lo pinta ahora y lo repinta en cada cambio de tema. Devuelve el mismo grafico. */
    function registrarGrafico(grafico) {
        graficosRegistrados.push(grafico);
        colorearGrafico(grafico);
        return grafico;
    }

    function repintarGraficos() {
        for (let i = graficosRegistrados.length - 1; i >= 0; i--) {
            const g = graficosRegistrados[i];
            if (!g || !g.canvas || !g.canvas.isConnected) {
                graficosRegistrados.splice(i, 1);
            } else {
                colorearGrafico(g);
            }
        }
    }

    function leerCookie() {
        const partes = document.cookie ? document.cookie.split('; ') : [];
        for (let i = 0; i < partes.length; i++) {
            const indice = partes[i].indexOf('=');
            if (indice > 0 && partes[i].substr(0, indice) === NOMBRE_COOKIE) {
                return decodeURIComponent(partes[i].substr(indice + 1));
            }
        }
        return '';
    }

    function escribirCookie(valor) {
        const segura = window.location.protocol === 'https:' ? '; Secure' : '';
        document.cookie = NOMBRE_COOKIE + '=' + encodeURIComponent(valor) + '; Path=/; Max-Age=' + UN_ANIO_SEGUNDOS + '; SameSite=Lax' + segura;
    }

    function esValida(valor) {
        const validos = (window.RaTemasArranque && window.RaTemasArranque.validos) || [];
        return valor === '' || valor === 'automatico' || validos.indexOf(valor) >= 0;
    }

    function resolver(valor) {
        return window.RaTemasArranque ? window.RaTemasArranque.resolver(valor) : 'azul-claro';
    }

    function notificarCambio(motivo) {
        cachePaleta = null;
        const id = temaActivo();
        const detalle = { tema: id, esquema: esquema(), preferencia: preferencia, motivo: motivo };
        repintarGraficos();
        document.dispatchEvent(new CustomEvent(EVENTO_CAMBIO, { detail: detalle }));
        actualizarSelector();
    }

    /**
     * Aplica una preferencia sin recargar. No persiste (ver elegir).
     * @param {string} valor id de tema, "automatico" o cadena vacia.
     */
    function aplicar(valor, motivo) {
        if (!esValida(valor)) { valor = ''; }
        preferencia = valor;
        raiz().setAttribute('data-tema-pref', valor);
        window.RaTemasArranque.aplicar(resolver(valor));
        notificarCambio(motivo || 'aplicar');
    }

    function mostrarEstado(mensaje, esError) {
        const estado = document.getElementById('ra-tema-estado');
        if (!estado) { return; }
        estado.textContent = mensaje;
        estado.classList.toggle('ra-tema-estado-error', !!esError);
    }

    function textoDe(selector, atributo, porDefecto) {
        const contenedor = document.getElementById('ra-selector-tema-contenedor');
        return (contenedor && contenedor.getAttribute(atributo)) || porDefecto;
    }

    /**
     * Elige un tema: lo aplica en caliente (menos de 200 ms), lo recuerda y lo guarda en el servidor.
     * Si el guardado falla, el tema sigue aplicado en esta sesion y se avisa.
     */
    function elegir(valor) {
        aplicar(valor, 'usuario');
        if (configuracion.usarCookie) { escribirCookie(preferencia); }
        if (!configuracion.urlGuardar) {
            if (configuracion.usarCookie) {
                mostrarEstado(textoDe(null, 'data-msg-solo-navegador', 'Tema aplicado en este navegador.'), false);
            }
            return Promise.resolve(true);
        }
        return fetch(configuracion.urlGuardar, {
            method: configuracion.metodo,
            headers: { 'Content-Type': 'application/json' },
            credentials: 'same-origin',
            body: JSON.stringify({ tema: preferencia })
        }).then(function (respuesta) {
            if (respuesta.ok) {
                mostrarEstado(textoDe(null, 'data-msg-guardado', 'Tema guardado.'), false);
                return true;
            }
            if (respuesta.status === 401) {
                mostrarEstado(textoDe(null, 'data-msg-solo-navegador', 'Tema aplicado en este navegador. Inicia sesion para recordarlo en todos tus dispositivos.'), false);
                return true;
            }
            mostrarEstado(textoDe(null, 'data-msg-error', 'No se pudo guardar el tema; se aplica solo en esta sesion.'), true);
            return false;
        }).catch(function () {
            mostrarEstado(textoDe(null, 'data-msg-error', 'No se pudo guardar el tema; se aplica solo en esta sesion.'), true);
            return false;
        });
    }

    function actualizarSelector() {
        const selector = document.getElementById('ra-selector-tema');
        if (selector && selector.value !== preferencia) { selector.value = preferencia; }
        const ayuda = document.getElementById('ra-tema-ayuda');
        if (selector && ayuda) {
            const opcion = selector.options[selector.selectedIndex];
            ayuda.textContent = opcion ? (opcion.getAttribute('data-descripcion') || '') : '';
        }
        const activo = document.getElementById('ra-tema-activo');
        if (activo) { activo.textContent = temaActivo(); }
    }

    function escucharSistema() {
        // Con "automatico" o sin elegir, el tema sigue al sistema (claro/oscuro, contraste, colores forzados).
        ['(prefers-color-scheme: dark)', '(prefers-contrast: more)', '(forced-colors: active)'].forEach(function (consulta) {
            try {
                const lista = window.matchMedia(consulta);
                const alCambiarSistema = function () {
                    if (preferencia === '' || preferencia === 'automatico') { aplicar(preferencia, 'sistema'); }
                };
                if (lista.addEventListener) { lista.addEventListener('change', alCambiarSistema); }
                consultas.push(lista);
            } catch (e) { /* navegador sin soporte: se usa el tema elegido o azul claro */ }
        });
    }

    /**
     * Inicializa el modulo.
     * @param {{urlGuardar: (string|null), metodo: string, usarCookie: boolean}} opciones
     */
    function iniciar(opciones) {
        configuracion = Object.assign({ urlGuardar: null, metodo: 'POST', usarCookie: false }, opciones || {});
        preferencia = raiz().getAttribute('data-tema-pref') || '';
        if (!esValida(preferencia)) { preferencia = ''; }
        const selector = document.getElementById('ra-selector-tema');
        if (selector) {
            selector.addEventListener('change', function () { elegir(selector.value); });
        }
        escucharSistema();
        actualizarSelector();
    }

    return {
        EVENTO_CAMBIO: EVENTO_CAMBIO,
        iniciar: iniciar,
        elegir: elegir,
        aplicar: aplicar,
        temaActivo: temaActivo,
        preferenciaActual: preferenciaActual,
        esquema: esquema,
        color: color,
        paleta: paleta,
        rampaWaterfall: rampaWaterfall,
        conOpacidad: conOpacidad,
        alCambiar: alCambiar,
        configurarChartJs: configurarChartJs,
        registrarGrafico: registrarGrafico,
        colorearGrafico: colorearGrafico,
        leerCookie: leerCookie
    };
})();
