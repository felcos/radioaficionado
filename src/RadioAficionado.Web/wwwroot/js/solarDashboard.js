'use strict';

/**
 * Modulo de Dashboard Solar — datos en tiempo real de NOAA.
 * Carga datos directamente de las APIs publicas de NOAA (sin backend).
 */
const SolarDashboard = (function () {
    let graficoHistorico = null;
    let graficoBandas = null;

    // Datos de NOAA a traves de la pasarela del servidor (la CSP solo permite connect-src self)
    const URL_SOLAR_WIND = '/Utilidades/DatosSolares?fuente=campo';
    const URL_SOLAR_WIND_SPEED = '/Utilidades/DatosSolares?fuente=viento';
    const URL_10CM_FLUX = '/Utilidades/DatosSolares?fuente=flujo10';
    const URL_SUNSPOT = '/Utilidades/DatosSolares?fuente=manchas';
    const URL_KP_1MIN = '/Utilidades/DatosSolares?fuente=kp1min';
    const URL_XRAY = '/Utilidades/DatosSolares?fuente=rayosx';
    const URL_AP = '/Utilidades/DatosSolares?fuente=kp';
    const URL_SFI_HISTORICO = '/Utilidades/DatosSolares?fuente=sfi';
    const URL_ALERTS = '/Utilidades/DatosSolares?fuente=alertas';

    // Bandas HF y sus frecuencias criticas aproximadas para condiciones
    const bandasHf = [
        { nombre: '80m-40m', mufMin: 3.5, mufMax: 7.3 },
        { nombre: '30m-20m', mufMin: 10.1, mufMax: 14.35 },
        { nombre: '17m-15m', mufMin: 18.068, mufMax: 21.45 },
        { nombre: '12m-10m', mufMin: 24.89, mufMax: 29.7 }
    ];

    function init() {
        cargarTodo();

        const btnActualizar = document.getElementById('btn-actualizar-solar');
        if (btnActualizar) {
            btnActualizar.addEventListener('click', function () {
                cargarTodo();
            });
        }
    }

    function cargarTodo() {
        cargarFlujySfi();
        cargarVientoSolar();
        cargarKp();
        cargarHistorico();
        cargarAlertas();
    }

    // Lectura de las respuestas de NOAA. NOAA ha cambiado el formato varias veces (objeto con
    // Flux/Bt/WindSpeed, tabla de arrays con cabecera y, desde 2026, array de objetos con
    // flux/bt/bz_gsm/proton_speed/Kp): estas funciones aceptan los tres y devuelven null si no hay dato.

    function primerRegistro(datos) {
        if (Array.isArray(datos)) { return datos.length > 0 ? datos[0] : null; }
        return datos || null;
    }

    function leerNumero(registro, claves) {
        if (!registro) { return null; }
        for (let i = 0; i < claves.length; i++) {
            const valor = registro[claves[i]];
            if (valor !== undefined && valor !== null && valor !== '') {
                const numero = parseFloat(valor);
                if (!isNaN(numero)) { return numero; }
            }
        }
        return null;
    }

    function esCabeceraTabla(fila) {
        return Array.isArray(fila) && typeof fila[0] === 'string' && fila[0].toLowerCase() === 'time_tag';
    }

    function interpretarFlujo(datos) {
        const registro = primerRegistro(datos);
        return {
            sfi: leerNumero(registro, ['flux', 'Flux']),
            fecha: registro ? (registro.time_tag || registro.TimeStamp || '') : ''
        };
    }

    function interpretarViento(datosCampo, datosVelocidad) {
        const campo = primerRegistro(datosCampo);
        const velocidad = primerRegistro(datosVelocidad);
        return {
            bt: leerNumero(campo, ['bt', 'Bt']),
            bz: leerNumero(campo, ['bz_gsm', 'Bz']),
            velocidad: leerNumero(velocidad, ['proton_speed', 'WindSpeed'])
        };
    }

    function interpretarKp(datos) {
        if (!Array.isArray(datos) || datos.length === 0) { return { kp: null, a: null }; }
        const ultimo = datos[datos.length - 1];
        if (esCabeceraTabla(ultimo)) { return { kp: null, a: null }; }
        if (Array.isArray(ultimo)) {
            // Formato tabla: [time_tag, Kp, a_running, station_count]
            return { kp: leerNumero(ultimo, [1]), a: leerNumero(ultimo, [2]) };
        }
        return { kp: leerNumero(ultimo, ['Kp', 'kp_index']), a: leerNumero(ultimo, ['a_running']) };
    }

    function interpretarHistorico(datos, maximo) {
        if (!Array.isArray(datos)) { return []; }
        const puntos = [];
        for (let i = 0; i < datos.length; i++) {
            const d = datos[i];
            if (esCabeceraTabla(d)) { continue; }
            const fecha = Array.isArray(d) ? String(d[0] || '') : (d.time_tag || d.fecha || '');
            const valor = Array.isArray(d) ? leerNumero(d, [1]) : leerNumero(d, ['flux', 'sfi']);
            if (fecha && valor !== null) { puntos.push({ fecha: fecha, valor: Math.round(valor) }); }
        }
        // Del mas antiguo al mas reciente, sea cual sea el orden en que llegue
        puntos.sort(function (a, b) { return a.fecha < b.fecha ? -1 : (a.fecha > b.fecha ? 1 : 0); });
        return puntos.slice(-maximo);
    }

    function formatearNumero(valor, decimales) {
        if (valor === null || valor === undefined) { return '--'; }
        const factor = Math.pow(10, decimales);
        return String(Math.round(valor * factor) / factor);
    }

    function cargarFlujySfi() {
        fetch(URL_10CM_FLUX)
            .then(function (resp) { return resp.json(); })
            .then(function (datos) {
                const flujo = interpretarFlujo(datos);
                setValorConClase('solar-sfi', formatearNumero(flujo.sfi, 0), { bueno: 150, regular: 90, invertido: false });
                setTexto('solar-actualizacion', flujo.fecha ? RA.i18n.t('js.solar.actualizado', { fecha: flujo.fecha }) : '');
                if (flujo.sfi !== null) { estimarCondicionesBandas(flujo.sfi); }
            })
            .catch(function () {
                setTexto('solar-sfi', '--');
            });
    }

    function cargarVientoSolar() {
        Promise.all([
            fetch(URL_SOLAR_WIND).then(function (r) { return r.json(); }),
            fetch(URL_SOLAR_WIND_SPEED).then(function (r) { return r.json(); })
        ]).then(function (resultados) {
            const viento = interpretarViento(resultados[0], resultados[1]);
            const bt = viento.bt;
            const bz = viento.bz;
            const velocidad = viento.velocidad;

            setTexto('solar-viento-vel', velocidad === null ? '--' : Math.round(velocidad) + ' km/s');
            const elemVel = document.getElementById('solar-viento-vel');
            if (elemVel && velocidad !== null) {
                elemVel.classList.remove('text-success', 'text-warning', 'text-danger');
                if (velocidad < 400) { elemVel.classList.add('text-success'); }
                else if (velocidad < 600) { elemVel.classList.add('text-warning'); }
                else { elemVel.classList.add('text-danger'); }
            }

            setTexto('solar-bt', bt === null ? '--' : bt.toFixed(1) + ' nT');
            setTexto('solar-bz', bz === null ? '--' : bz.toFixed(1) + ' nT');
            const elemBz = document.getElementById('solar-bz');
            if (elemBz && bz !== null) {
                elemBz.classList.remove('text-success', 'text-warning', 'text-danger');
                if (bz <= -5) { elemBz.classList.add('text-danger'); }
                else if (bz < 0) { elemBz.classList.add('text-warning'); }
                else { elemBz.classList.add('text-success'); }
            }
        }).catch(function () {
            setTexto('solar-viento-vel', '--');
            setTexto('solar-bt', '--');
            setTexto('solar-bz', '--');
        });
    }

    function cargarKp() {
        fetch(URL_AP)
            .then(function (resp) { return resp.json(); })
            .then(function (datos) {
                const indices = interpretarKp(datos);
                setValorConClase('solar-kp', formatearNumero(indices.kp, 2), { bueno: 2, regular: 4, invertido: true });
                setValorConClase('solar-a', formatearNumero(indices.a, 0), { bueno: 10, regular: 30, invertido: true });
            })
            .catch(function () {
                setTexto('solar-kp', '--');
                setTexto('solar-a', '--');
            });
    }

    function estimarCondicionesBandas(sfi) {
        const tbody = document.getElementById('solar-hf-tbody');
        if (!tbody) { return; }
        tbody.innerHTML = '';

        for (let i = 0; i < bandasHf.length; i++) {
            const b = bandasHf[i];
            let condDia = 'Pobre';
            let condNoche = 'Cerrada';

            if (sfi >= 150) {
                condDia = 'Buena';
                condNoche = b.mufMin < 15 ? 'Buena' : 'Regular';
            } else if (sfi >= 100) {
                condDia = b.mufMin < 20 ? 'Buena' : 'Regular';
                condNoche = b.mufMin < 10 ? 'Buena' : (b.mufMin < 15 ? 'Regular' : 'Pobre');
            } else if (sfi >= 70) {
                condDia = b.mufMin < 15 ? 'Buena' : (b.mufMin < 22 ? 'Regular' : 'Pobre');
                condNoche = b.mufMin < 8 ? 'Regular' : 'Pobre';
            } else {
                condDia = b.mufMin < 10 ? 'Regular' : 'Pobre';
                condNoche = b.mufMin < 5 ? 'Pobre' : 'Cerrada';
            }

            const tr = document.createElement('tr');
            tr.innerHTML =
                '<td>' + b.nombre + '</td>' +
                '<td class="' + claseCondicion(condDia) + '">' + condDia + '</td>' +
                '<td class="' + claseCondicion(condNoche) + '">' + condNoche + '</td>';
            tbody.appendChild(tr);
        }

        actualizarGraficoBandas();
    }

    function actualizarGraficoBandas() {
        const canvas = document.getElementById('grafico-propagacion');
        if (!canvas || typeof Chart === 'undefined') { return; }

        const tbody = document.getElementById('solar-hf-tbody');
        if (!tbody) { return; }

        const etiquetas = [];
        const datosDia = [];
        const datosNoche = [];
        const filas = tbody.querySelectorAll('tr');

        for (let i = 0; i < filas.length; i++) {
            const celdas = filas[i].querySelectorAll('td');
            if (celdas.length >= 3) {
                etiquetas.push(celdas[0].textContent);
                datosDia.push(condicionANumero(celdas[1].textContent));
                datosNoche.push(condicionANumero(celdas[2].textContent));
            }
        }

        if (graficoBandas) {
            graficoBandas.destroy();
            graficoBandas = null;
        }

        const contexto = canvas.getContext('2d');
        graficoBandas = RaTemas.registrarGrafico(new Chart(contexto, {
            type: 'bar',
            data: {
                labels: etiquetas,
                datasets: [
                    {
                        label: 'Dia',
                        data: datosDia,
                        raSerie: 2,
                        raOpacidad: 0.7,
                        borderWidth: 1
                    },
                    {
                        label: 'Noche',
                        data: datosNoche,
                        raSerie: 4,
                        raOpacidad: 0.7,
                        borderWidth: 1
                    }
                ]
            },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                plugins: {
                    legend: { labels: { font: { size: 11 } } },
                    tooltip: {
                        callbacks: {
                            label: function (ctx) {
                                const mapa = { 0: 'Cerrada', 1: 'Pobre', 2: 'Regular', 3: 'Buena' };
                                return ctx.dataset.label + ': ' + (mapa[ctx.raw] || ctx.raw);
                            }
                        }
                    }
                },
                scales: {
                    x: { ticks: { font: { size: 10 } }, grid: {} },
                    y: {
                        min: 0, max: 3,
                        ticks: {
                            stepSize: 1, font: { size: 10 },
                            callback: function (v) {
                                const mapa = { 0: 'Cerrada', 1: 'Pobre', 2: 'Regular', 3: 'Buena' };
                                return mapa[v] || v;
                            }
                        },
                        grid: {}
                    }
                }
            }
        }));
    }

    function cargarHistorico() {
        fetch(URL_SFI_HISTORICO)
            .then(function (resp) { return resp.json(); })
            .then(function (datos) {
                // Los 30 registros mas recientes, en orden cronologico
                renderizarGraficoHistorico(interpretarHistorico(datos, 30));
            })
            .catch(function () {
                console.error('Error cargando historico SFI');
            });
    }

    function renderizarGraficoHistorico(datos) {
        const canvas = document.getElementById('grafico-historico-solar');
        if (!canvas || typeof Chart === 'undefined') { return; }

        if (graficoHistorico) {
            graficoHistorico.destroy();
            graficoHistorico = null;
        }

        const etiquetas = [];
        const valores = [];
        for (let i = 0; i < datos.length; i++) {
            const fecha = datos[i].fecha;
            etiquetas.push(fecha.length >= 10 ? fecha.substring(5, 10) : fecha);
            valores.push(datos[i].valor);
        }

        const contexto = canvas.getContext('2d');
        graficoHistorico = RaTemas.registrarGrafico(new Chart(contexto, {
            type: 'line',
            data: {
                labels: etiquetas,
                datasets: [{
                    label: RA.i18n.t('js.solar.sfi30'),
                    data: valores,
                    raSerie: 2,
                        raOpacidad: 0.1,
                    fill: true,
                    tension: 0.3,
                    pointRadius: 2,
                    borderWidth: 2
                }]
            },
            options: {
                responsive: true,
                maintainAspectRatio: false,
                interaction: { mode: 'index', intersect: false },
                plugins: { legend: { labels: { font: { size: 11 } } } },
                scales: {
                    x: { ticks: { font: { size: 9 }, maxRotation: 45 }, grid: {} },
                    y: {
                        position: 'left',
                        raSerie: 2,
                        title: { display: true, text: 'SFI' },
                        ticks: { font: { size: 10 } },
                        grid: {}
                    }
                }
            }
        }));
    }

    function cargarAlertas() {
        fetch(URL_ALERTS)
            .then(function (resp) { return resp.json(); })
            .then(function (datos) {
                const contenedor = document.getElementById('solar-alertas');
                if (!contenedor) { return; }
                contenedor.innerHTML = '';

                if (!datos || datos.length === 0) {
                    contenedor.innerHTML = '<div class="text-muted">' + RA.i18n.t('js.solar.sinAlertas') + '</div>';
                    return;
                }

                const limite = Math.min(datos.length, 5);
                for (let i = 0; i < limite; i++) {
                    const alerta = datos[i];
                    const div = document.createElement('div');
                    div.className = 'mb-2 p-2 border border-warning rounded small';
                    const mensaje = alerta.message || alerta.producto || '';
                    const primeraLinea = mensaje.split('\n')[0] || RA.i18n.t('js.solar.alertaNoaa');

                    // Construir con nodos de texto: los datos provienen de NOAA (externos),
                    // usar textContent evita inyeccion de HTML/script (XSS).
                    const badge = document.createElement('span');
                    badge.className = 'badge bg-warning text-dark me-1';
                    badge.textContent = alerta.product_id || 'NOAA';

                    const texto = document.createElement('span');
                    texto.textContent = primeraLinea.substring(0, 120);

                    div.appendChild(badge);
                    div.appendChild(document.createTextNode(' '));
                    div.appendChild(texto);
                    contenedor.appendChild(div);
                }
            })
            .catch(function () {
                const contenedor = document.getElementById('solar-alertas');
                if (contenedor) {
                    contenedor.innerHTML = '<div class="text-muted">' + RA.i18n.t('js.solar.errorAlertas') + '</div>';
                }
            });
    }

    // Helpers
    function setTexto(id, texto) {
        const elem = document.getElementById(id);
        if (elem) { elem.textContent = texto; }
    }

    function setValorConClase(id, valor, umbrales) {
        const elem = document.getElementById(id);
        if (!elem) { return; }
        elem.textContent = valor !== undefined && valor !== null ? valor : '--';
        elem.classList.remove('text-success', 'text-warning', 'text-danger');
        const num = parseFloat(valor);
        if (isNaN(num)) { return; }
        if (umbrales.invertido) {
            if (num <= umbrales.bueno) { elem.classList.add('text-success'); }
            else if (num <= umbrales.regular) { elem.classList.add('text-warning'); }
            else { elem.classList.add('text-danger'); }
        } else {
            if (num >= umbrales.bueno) { elem.classList.add('text-success'); }
            else if (num >= umbrales.regular) { elem.classList.add('text-warning'); }
            else { elem.classList.add('text-danger'); }
        }
    }

    function condicionANumero(condicion) {
        if (!condicion) { return 0; }
        const c = condicion.toLowerCase();
        if (c === 'buena' || c === 'excelente') { return 3; }
        if (c === 'regular') { return 2; }
        if (c === 'pobre' || c === 'mala') { return 1; }
        return 0;
    }

    function claseCondicion(condicion) {
        if (!condicion) { return ''; }
        const c = condicion.toLowerCase();
        if (c === 'buena' || c === 'excelente') { return 'text-success'; }
        if (c === 'regular') { return 'text-warning'; }
        if (c === 'pobre' || c === 'mala') { return 'text-danger'; }
        return 'text-secondary';
    }

    return {
        init: init,
        cargar: cargarTodo,
        // Funciones puras de lectura de NOAA, expuestas para las pruebas
        interpretar: {
            flujo: interpretarFlujo,
            viento: interpretarViento,
            kp: interpretarKp,
            historico: interpretarHistorico
        }
    };
})();

if (typeof document !== 'undefined') {
    document.addEventListener('DOMContentLoaded', SolarDashboard.init);
}
