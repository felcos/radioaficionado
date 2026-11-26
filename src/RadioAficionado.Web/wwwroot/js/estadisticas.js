'use strict';

/**
 * Modulo de graficos para el dashboard de estadisticas.
 * Utiliza Chart.js 4.x para renderizar graficos de barras, pastel, lineas y dona.
 */

// Los colores de los graficos vienen de la paleta de datos del tema activo (RaTemas, ra-temas.js);
// cada dataset se marca con raPaleta/raSerie y se repinta solo al cambiar de tema.

const OPCIONES_BASE = {
    responsive: true,
    maintainAspectRatio: true,
    plugins: {
        legend: {
            labels: {
                font: { size: 12 }
            }
        }
    }
};

/**
 * Carga datos JSON desde un endpoint y retorna el objeto parseado.
 * @param {string} url - URL del endpoint JSON.
 * @returns {Promise<object>} Datos parseados.
 */
async function cargarDatos(url) {
    const respuesta = await fetch(url);
    if (!respuesta.ok) {
        throw new Error(`Error al cargar datos: ${respuesta.status}`);
    }
    return respuesta.json();
}

/**
 * Crea el grafico de barras con QSOs por banda.
 */
async function crearGraficoBandas() {
    const canvas = document.getElementById('graficoBandas');
    if (!canvas) return;

    try {
        const datos = await cargarDatos('/Estadisticas/DatosBandas');

        RaTemas.registrarGrafico(new Chart(canvas, {
            type: 'bar',
            data: {
                labels: datos.etiquetas,
                datasets: [{
                    label: 'QSOs',
                    data: datos.cantidades,
                    raPaleta: true,
                    borderWidth: 1,
                    borderRadius: 4
                }]
            },
            options: {
                ...OPCIONES_BASE,
                plugins: {
                    ...OPCIONES_BASE.plugins,
                    legend: { display: false }
                },
                scales: {
                    x: {
                        ticks: {},
                        grid: {}
                    },
                    y: {
                        beginAtZero: true,
                        ticks: {
                            stepSize: 1,
                            precision: 0
                        },
                        grid: {}
                    }
                }
            }
        }));
    } catch (error) {
        console.error('Error al crear grafico de bandas:', error);
    }
}

/**
 * Crea el grafico de pastel/dona con QSOs por modo.
 */
async function crearGraficoModos() {
    const canvas = document.getElementById('graficoModos');
    if (!canvas) return;

    try {
        const datos = await cargarDatos('/Estadisticas/DatosModos');

        RaTemas.registrarGrafico(new Chart(canvas, {
            type: 'doughnut',
            data: {
                labels: datos.etiquetas,
                datasets: [{
                    data: datos.cantidades,
                    raPaleta: true,
                    raBordeFondo: true,
                    borderWidth: 2
                }]
            },
            options: {
                ...OPCIONES_BASE,
                plugins: {
                    ...OPCIONES_BASE.plugins,
                    legend: {
                        position: 'bottom',
                        labels: {
                            font: { size: 11 },
                            padding: 10,
                            usePointStyle: true,
                            pointStyle: 'circle'
                        }
                    }
                }
            }
        }));
    } catch (error) {
        console.error('Error al crear grafico de modos:', error);
    }
}

/**
 * Crea el grafico de lineas con QSOs por mes (ultimos 12 meses).
 */
async function crearGraficoTemporal() {
    const canvas = document.getElementById('graficoTemporal');
    if (!canvas) return;

    try {
        const datos = await cargarDatos('/Estadisticas/DatosTemporales');

        RaTemas.registrarGrafico(new Chart(canvas, {
            type: 'line',
            data: {
                labels: datos.etiquetas,
                datasets: [{
                    label: 'QSOs',
                    data: datos.cantidades,
                    raSerie: 0,
                    raOpacidad: 0.1,
                    borderWidth: 2,
                    fill: true,
                    tension: 0.3,
                    pointRadius: 4,
                    pointHoverRadius: 6
                }]
            },
            options: {
                ...OPCIONES_BASE,
                plugins: {
                    ...OPCIONES_BASE.plugins,
                    legend: { display: false }
                },
                scales: {
                    x: {
                        ticks: {
                            maxRotation: 45
                        },
                        grid: {}
                    },
                    y: {
                        beginAtZero: true,
                        ticks: {
                            stepSize: 1,
                            precision: 0
                        },
                        grid: {}
                    }
                }
            }
        }));
    } catch (error) {
        console.error('Error al crear grafico temporal:', error);
    }
}

/**
 * Crea el grafico de dona con QSOs por continente.
 */
async function crearGraficoContinentes() {
    const canvas = document.getElementById('graficoContinentes');
    if (!canvas) return;

    try {
        const datos = await cargarDatos('/Estadisticas/DatosContinentes');

        RaTemas.registrarGrafico(new Chart(canvas, {
            type: 'doughnut',
            data: {
                labels: datos.etiquetas,
                datasets: [{
                    data: datos.cantidades,
                    raPaleta: true,
                    raBordeFondo: true,
                    borderWidth: 2
                }]
            },
            options: {
                ...OPCIONES_BASE,
                plugins: {
                    ...OPCIONES_BASE.plugins,
                    legend: {
                        position: 'bottom',
                        labels: {
                            font: { size: 11 },
                            padding: 10,
                            usePointStyle: true,
                            pointStyle: 'circle'
                        }
                    }
                }
            }
        }));
    } catch (error) {
        console.error('Error al crear grafico de continentes:', error);
    }
}

// Inicializar todos los graficos al cargar la pagina
document.addEventListener('DOMContentLoaded', function () {
    crearGraficoBandas();
    crearGraficoModos();
    crearGraficoTemporal();
    crearGraficoContinentes();
});
