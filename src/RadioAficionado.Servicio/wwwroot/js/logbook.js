'use strict';

/**
 * Modulo de Logbook — carga QSOs por AJAX y permite busqueda.
 */
const Logbook = (function () {
    let pagina = 1;
    const porPagina = 50;
    let cargando = false;

    // Filtros de confirmacion (servicio, estado y rango de ultimo envio).
    /** Escapa texto externo antes de insertarlo como HTML (anti-XSS, auditoria C1). */
    function escaparTexto(valor) {
        return String(valor === null || valor === undefined ? '' : valor)
            .replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;').replace(/'/g, '&#39;');
    }

    function textoFiltros() {
        const servicio = document.getElementById('logbook-filtro-servicio');
        const estado = document.getElementById('logbook-filtro-estado');
        const desde = document.getElementById('logbook-filtro-desde');
        const hasta = document.getElementById('logbook-filtro-hasta');
        let q = '';
        if (servicio && servicio.value) { q += '&servicio=' + encodeURIComponent(servicio.value); }
        if (estado && estado.value) { q += '&estado=' + encodeURIComponent(estado.value); }
        if (desde && desde.value) { q += '&envioDesde=' + encodeURIComponent(desde.value); }
        if (hasta && hasta.value) { q += '&envioHasta=' + encodeURIComponent(hasta.value); }
        return q;
    }

    function busquedaActual() {
        const inputBuscar = document.getElementById('logbook-buscar');
        return inputBuscar ? inputBuscar.value.trim() : '';
    }

    function init() {
        ['logbook-filtro-servicio', 'logbook-filtro-estado', 'logbook-filtro-desde', 'logbook-filtro-hasta'].forEach(function (id) {
            const el = document.getElementById(id);
            if (el) {
                el.addEventListener('change', function () {
                    pagina = 1;
                    cargarQsos(busquedaActual());
                });
            }
        });

        const inputBuscar = document.getElementById('logbook-buscar');
        if (inputBuscar) {
            let timeout = null;
            inputBuscar.addEventListener('input', function () {
                clearTimeout(timeout);
                timeout = setTimeout(function () {
                    pagina = 1;
                    cargarQsos(inputBuscar.value.trim());
                }, 300);
            });
        }

        const btnExportar = document.getElementById('btn-exportar-adif');
        if (btnExportar) {
            btnExportar.addEventListener('click', exportarAdif);
        }

        const btnImportar = document.getElementById('btn-importar-adif');
        const inputArchivo = document.getElementById('input-archivo-adif');
        if (btnImportar && inputArchivo) {
            btnImportar.addEventListener('click', function () {
                inputArchivo.click();
            });
            inputArchivo.addEventListener('change', function () {
                if (inputArchivo.files.length > 0) {
                    importarAdif(inputArchivo.files[0]);
                    inputArchivo.value = '';
                }
            });
        }

        // Drag-and-drop para importar ADIF
        configurarDragDrop();

        // Cargar QSOs al activar la pestana
        const tabLogbook = document.getElementById('tab-logbook');
        if (tabLogbook) {
            tabLogbook.addEventListener('shown.bs.tab', function () {
                if (!cargando) {
                    cargarQsos('');
                }
            });
        }
    }

    function configurarDragDrop() {
        const contenedor = document.querySelector('.panel-logbook-contenido');
        const dropzone = document.getElementById('logbook-dropzone');
        if (!contenedor || !dropzone) { return; }

        let contadorDrag = 0;

        contenedor.addEventListener('dragenter', function (e) {
            e.preventDefault();
            e.stopPropagation();
            contadorDrag++;
            dropzone.style.display = 'flex';
        });

        contenedor.addEventListener('dragover', function (e) {
            e.preventDefault();
            e.stopPropagation();
        });

        contenedor.addEventListener('dragleave', function (e) {
            e.preventDefault();
            e.stopPropagation();
            contadorDrag--;
            if (contadorDrag <= 0) {
                contadorDrag = 0;
                dropzone.style.display = 'none';
            }
        });

        contenedor.addEventListener('drop', function (e) {
            e.preventDefault();
            e.stopPropagation();
            contadorDrag = 0;
            dropzone.style.display = 'none';

            const archivos = e.dataTransfer.files;
            if (archivos.length === 0) { return; }

            const archivo = archivos[0];
            const nombre = archivo.name.toLowerCase();
            if (nombre.endsWith('.adi') || nombre.endsWith('.adif')) {
                importarAdif(archivo);
            }
        });
    }

    function cargarQsos(busqueda) {
        cargando = true;
        const url = '/api/logbook?pagina=' + pagina + '&porPagina=' + porPagina +
            (busqueda ? '&busqueda=' + encodeURIComponent(busqueda) : '') + textoFiltros();

        mostrarEstadoTabla(ConfComun.t('Conf_Logbook_Cargando'));

        fetch(url)
            .then(function (resp) {
                if (!resp.ok) { throw new Error('HTTP ' + resp.status); }
                return resp.json();
            })
            .then(function (datos) {
                renderizarTabla(datos.qsos || []);
                actualizarTotal(datos.total || 0);
                cargando = false;
            })
            .catch(function () {
                mostrarEstadoTabla(ConfComun.t('Conf_Logbook_Error'));
                cargando = false;
            });
    }

    // Fila unica para los estados de carga, vacio y error (siempre con texto, nunca solo color).
    function mostrarEstadoTabla(texto) {
        const tbody = document.getElementById('logbook-tbody');
        if (!tbody) { return; }
        tbody.innerHTML = '';
        const tr = document.createElement('tr');
        const td = document.createElement('td');
        td.colSpan = 10;
        td.className = 'logbook-estado-tabla';
        td.setAttribute('role', 'status');
        td.textContent = texto;
        tr.appendChild(td);
        tbody.appendChild(tr);
    }

    function renderizarTabla(qsos) {
        const tbody = document.getElementById('logbook-tbody');
        if (!tbody) { return; }

        if (qsos.length === 0) {
            mostrarEstadoTabla(ConfComun.t('Conf_Logbook_Vacio'));
            return;
        }

        tbody.innerHTML = '';

        for (let i = 0; i < qsos.length; i++) {
            const qso = qsos[i];
            const tr = document.createElement('tr');
            // Los datos del contacto se escriben con textContent (sin innerHTML): vienen de ADIF importados.
            [qso.fechaHora, null, qso.banda, qso.modo, qso.rstEnviado, qso.rstRecibido, qso.grid, qso.dxcc].forEach(function (valor, indice) {
                const td = document.createElement('td');
                if (indice === 1) {
                    const fuerte = document.createElement('strong');
                    fuerte.textContent = qso.indicativo || '';
                    td.appendChild(fuerte);
                } else {
                    td.textContent = valor || '';
                }
                tr.appendChild(td);
            });

            // Confirmado = confirmacion real (LoTW, eQSL o QSL de papel recibida); icono + texto, no solo color.
            const tdConf = document.createElement('td');
            tdConf.textContent = qso.confirmado ? '\u2713 ' + ConfComun.t('Conf_Estado_Confirmado') : '';
            tr.appendChild(tdConf);

            const tdEstados = document.createElement('td');
            (qso.confirmaciones || []).forEach(function (e) {
                tdEstados.appendChild(ConfComun.chip(e.servicio, e.estado, ConfComun.tituloDeEstado(e)));
            });
            tr.appendChild(tdEstados);

            tbody.appendChild(tr);
        }
    }

    function actualizarTotal(total) {
        const elem = document.getElementById('logbook-total');
        if (elem) {
            elem.textContent = total + ' QSOs';
        }
    }

    function exportarAdif() {
        window.location.href = '/api/logbook/exportar-adif';
    }

    function importarAdif(archivo) {
        const contenedorResultado = document.getElementById('resultado-importacion');
        const btnImportar = document.getElementById('btn-importar-adif');

        if (btnImportar) {
            btnImportar.disabled = true;
            btnImportar.textContent = RA.i18n.t('js.logbook.importando');
        }

        if (contenedorResultado) {
            contenedorResultado.style.display = 'none';
            contenedorResultado.innerHTML = '';
        }

        const formData = new FormData();
        formData.append('archivo', archivo);

        fetch('/api/logbook/importar-adif', {
            method: 'POST',
            body: formData
        })
            .then(function (resp) {
                if (!resp.ok) {
                    return resp.json().then(function (err) {
                        throw new Error(err.mensaje || 'Error al importar el archivo.');
                    });
                }
                return resp.json();
            })
            .then(function (datos) {
                if (contenedorResultado) {
                    let html = '<strong>' + RA.i18n.plural('js.logbook.importados', datos.importados) + '</strong>';
                    if (datos.errores > 0) {
                        html += ', ' + RA.i18n.t('js.logbook.erroresDuplicados', { n: datos.errores });
                    }
                    if (datos.detalles && datos.detalles.length > 0) {
                        html += '<br/><small>' + datos.detalles.slice(0, 10).map(escaparTexto).join('<br/>') + '</small>';
                        if (datos.detalles.length > 10) {
                            html += '<br/><small>... y ' + (datos.detalles.length - 10) + ' mas</small>';
                        }
                    }
                    contenedorResultado.innerHTML = html;
                    contenedorResultado.className = datos.errores > 0
                        ? 'alert alert-warning mt-2'
                        : 'alert alert-success mt-2';
                    contenedorResultado.style.display = 'block';
                }

                // Refrescar la tabla del logbook
                pagina = 1;
                const inputBuscar = document.getElementById('logbook-buscar');
                cargarQsos(inputBuscar ? inputBuscar.value.trim() : '');
            })
            .catch(function (error) {
                if (contenedorResultado) {
                    contenedorResultado.innerHTML = '<strong>' + RA.i18n.t('js.comun.errorEtiqueta') + ':</strong> ' + escaparTexto(error.message);
                    contenedorResultado.className = 'alert alert-danger mt-2';
                    contenedorResultado.style.display = 'block';
                }
            })
            .finally(function () {
                if (btnImportar) {
                    btnImportar.disabled = false;
                    btnImportar.textContent = RA.i18n.t('js.logbook.importarAdif');
                }
            });
    }

    return {
        init: init,
        cargar: cargarQsos
    };
})();

document.addEventListener('DOMContentLoaded', Logbook.init);
