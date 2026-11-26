'use strict';

/**
 * Libreta de memorias de radio: lista con busqueda y grupos, edicion, borrado con deshacer, importacion (con vista previa y politica
 * de duplicados), exportacion (CHIRP y formato propio con aviso de campos sin equivalente) y "aplicar a la radio".
 */
const Memorias = (function () {
    let editando = null;
    let hayRadio = false;
    let temporizadorBusqueda = null;

    function el(id) { return HX.el(id); }

    function frecuenciaTexto(hz) { return HX.numero(hz / 1e6, 6); }

    function tonoTexto(m) {
        if (m.tipoTono === 'Ninguno') { return ''; }
        const nombre = HX.t('HX_Mem_Tono_' + m.tipoTono);
        if (m.tipoTono === 'DTCS') { return nombre + ' ' + (m.codigoDtcs === null ? '' : m.codigoDtcs); }
        const tx = m.tonoTxHz10 === null ? '' : HX.numero(m.tonoTxHz10 / 10, 1);
        const rx = m.tonoRxHz10 === null ? '' : HX.numero(m.tonoRxHz10 / 10, 1);
        return nombre + ' ' + (tx || rx) + (m.tipoTono === 'Cruzado' && rx ? '/' + rx : '');
    }

    function duplexTexto(m) {
        if (m.duplex === 'Ninguno') { return HX.t('HX_Mem_Duplex_Ninguno'); }
        const sep = m.separacionHz === null ? '' : ' ' + frecuenciaTexto(m.separacionHz);
        return HX.t('HX_Mem_Duplex_' + m.duplex) + sep;
    }

    async function cargar() {
        const grupo = el('hx-filtro-grupo').value;
        const q = el('hx-buscar').value.trim();
        const consulta = [];
        if (grupo) { consulta.push('grupo=' + encodeURIComponent(grupo)); }
        if (q) { consulta.push('q=' + encodeURIComponent(q)); }
        const r = await HX.api('GET', 'memorias' + (consulta.length ? '?' + consulta.join('&') : ''));
        el('hx-cargando').hidden = true;
        if (!r.ok) {
            HX.mensaje(HX.t('HX_ErrorCarga'), 'error');
            return;
        }
        hayRadio = r.datos.hayRadio;
        el('hx-sin-radio').hidden = hayRadio;
        el('hx-btn-deshacer').hidden = !(r.datos.deshacer > 0);
        llenarGrupos(r.datos.grupos, grupo);
        dibujar(r.datos.memorias, q !== '' || grupo !== '');
    }

    function llenarGrupos(grupos, seleccionado) {
        const filtro = el('hx-filtro-grupo');
        HX.vaciar(filtro);
        filtro.appendChild(HX.nodo('option', { value: '' }, HX.t('HX_Mem_TodosGrupos')));
        const lista = el('hx-lista-grupos');
        HX.vaciar(lista);
        grupos.forEach(function (g) {
            const op = HX.nodo('option', { value: g.grupo }, g.grupo + ' (' + g.cantidad + ')');
            if (g.grupo === seleccionado) { op.selected = true; }
            filtro.appendChild(op);
            lista.appendChild(HX.nodo('option', { value: g.grupo }));
        });
    }

    function boton(texto, clase, accion, desactivado, titulo) {
        const b = HX.nodo('button', { type: 'button', clase: 'btn btn-sm ' + clase }, texto);
        if (desactivado) { b.disabled = true; }
        if (titulo) { b.title = titulo; }
        b.addEventListener('click', accion);
        return b;
    }

    function dibujar(lista, filtrado) {
        const cuerpo = el('hx-filas');
        HX.vaciar(cuerpo);
        el('hx-tabla').hidden = lista.length === 0;
        el('hx-vacio').hidden = !(lista.length === 0 && !filtrado);
        el('hx-sin-resultados').hidden = !(lista.length === 0 && filtrado);
        lista.forEach(function (m, i) {
            const nombre = HX.nodo('td', null, m.nombre);
            if (m.fueraDeBandas) {
                nombre.appendChild(HX.nodo('span', { clase: 'hx-etiqueta', title: HX.t('HX_Mem_FueraDeBandas') }, ' ! ' + HX.t('HX_Mem_FueraDeBandas')));
            }
            const acciones = HX.nodo('td', { clase: 'hx-acciones' }, [
                boton(HX.t('HX_Mem_Aplicar'), 'btn-outline-light', function () { aplicar(m, false); }, !hayRadio, hayRadio ? '' : HX.t('HX_Mem_AplicarSinRadio')),
                boton(HX.t('HX_Editar'), 'btn-outline-light', function () { abrirEditor(m); }),
                boton(HX.t('HX_Borrar'), 'btn-outline-light', function () { borrar(m); }),
                boton(HX.t('HX_Mem_Subir'), 'btn-outline-light', function () { mover(m, i - 1); }, i === 0),
                boton(HX.t('HX_Mem_Bajar'), 'btn-outline-light', function () { mover(m, i + 1); }, i === lista.length - 1)
            ]);
            cuerpo.appendChild(HX.nodo('tr', null, [
                nombre,
                HX.nodo('td', null, frecuenciaTexto(m.frecuenciaHz)),
                HX.nodo('td', null, duplexTexto(m)),
                HX.nodo('td', null, m.modo),
                HX.nodo('td', null, tonoTexto(m)),
                HX.nodo('td', null, m.potenciaVatios === null ? '' : HX.numero(m.potenciaVatios, 2)),
                HX.nodo('td', null, m.notas || ''),
                acciones
            ]));
        });
    }

    async function aplicar(m, confirmar) {
        const r = await HX.api('POST', 'memorias/' + m.id + '/aplicar?confirmar=' + (confirmar ? 'true' : 'false'));
        if (r.ok) { HX.mensaje(HX.t('HX_Mem_Aplicada'), 'ok'); return; }
        const cod = r.datos && r.datos.codigoMensaje;
        if (cod === 'Mem_Err_FueraDeLicencia' && !confirmar) {
            if (window.confirm(HX.t('HX_Mem_ConfirmarFueraLicencia', (r.datos && r.datos.detalle) || ''))) { aplicar(m, true); }
            return;
        }
        HX.mensaje(HX.codigo(cod), 'error');
    }

    async function borrar(m) {
        if (!window.confirm(HX.t('HX_Mem_ConfirmarBorrar', m.nombre))) { return; }
        const r = await HX.api('DELETE', 'memorias/' + m.id);
        if (!r.ok) { HX.mensaje(HX.codigo(r.datos && r.datos.codigoMensaje), 'error'); return; }
        HX.mensaje(HX.t('HX_Mem_Borrada'), 'ok');
        cargar();
    }

    async function deshacer() {
        const r = await HX.api('POST', 'memorias/deshacer');
        if (!r.ok) { HX.mensaje(HX.codigo(r.datos && r.datos.codigoMensaje), 'error'); return; }
        HX.mensaje(HX.t('HX_Mem_Restaurada'), 'ok');
        cargar();
    }

    async function mover(m, posicion) {
        await HX.api('POST', 'memorias/' + m.id + '/mover?posicion=' + posicion);
        cargar();
    }

    async function ordenar(criterio) {
        const grupo = el('hx-filtro-grupo').value || 'General';
        const r = await HX.api('POST', 'memorias/ordenar?grupo=' + encodeURIComponent(grupo) + '&criterio=' + criterio);
        if (!r.ok) { HX.mensaje(HX.codigo(r.datos && r.datos.codigoMensaje), 'error'); return; }
        cargar();
    }

    function abrirEditor(m) {
        editando = m ? m.id : null;
        el('hx-editor').hidden = false;
        el('hx-editor-error').hidden = true;
        el('hx-m-nombre').value = m ? m.nombre : '';
        el('hx-m-grupo').value = m ? m.grupo : (el('hx-filtro-grupo').value || '');
        el('hx-m-frecuencia').value = m ? String(m.frecuenciaHz / 1e6) : '';
        el('hx-m-duplex').value = m ? m.duplex : 'Ninguno';
        el('hx-m-separacion').value = m && m.separacionHz !== null ? String(m.separacionHz / 1e6) : '';
        el('hx-m-modo').value = m ? m.modo : 'FM';
        el('hx-m-tono').value = m ? m.tipoTono : 'Ninguno';
        el('hx-m-tonorx').value = m && m.tonoRxHz10 !== null ? String(m.tonoRxHz10 / 10) : '';
        el('hx-m-tonotx').value = m && m.tonoTxHz10 !== null ? String(m.tonoTxHz10 / 10) : '';
        el('hx-m-dtcs').value = m && m.codigoDtcs !== null ? String(m.codigoDtcs) : '';
        el('hx-m-potencia').value = m && m.potenciaVatios !== null ? String(m.potenciaVatios) : '';
        el('hx-m-notas').value = m && m.notas ? m.notas : '';
        el('hx-m-nombre').focus();
    }

    function cerrarEditor() {
        el('hx-editor').hidden = true;
        editando = null;
    }

    function aHz(texto) {
        const n = HX.leerNumero(texto);
        return n === null ? null : Math.round(n * 1e6);
    }

    function aDecimas(texto) {
        const n = HX.leerNumero(texto);
        return n === null ? null : Math.round(n * 10);
    }

    function leerFormulario() {
        const dtcs = el('hx-m-dtcs').value.trim();
        const frecuencia = aHz(el('hx-m-frecuencia').value);
        return {
            grupo: el('hx-m-grupo').value,
            nombre: el('hx-m-nombre').value,
            frecuenciaHz: frecuencia === null ? 0 : frecuencia,
            duplex: el('hx-m-duplex').value,
            separacionHz: aHz(el('hx-m-separacion').value),
            modo: el('hx-m-modo').value,
            tipoTono: el('hx-m-tono').value,
            tonoRxHz10: aDecimas(el('hx-m-tonorx').value),
            tonoTxHz10: aDecimas(el('hx-m-tonotx').value),
            codigoDtcs: dtcs === '' ? null : parseInt(dtcs, 10),
            potenciaVatios: HX.leerNumero(el('hx-m-potencia').value),
            orden: 0,
            notas: el('hx-m-notas').value,
            fueraDeBandas: false
        };
    }

    async function guardar() {
        const cuerpo = leerFormulario();
        const r = editando ? await HX.api('PUT', 'memorias/' + editando, cuerpo) : await HX.api('POST', 'memorias', cuerpo);
        if (!r.ok) {
            const e = el('hx-editor-error');
            e.textContent = HX.codigo(r.datos && r.datos.codigoMensaje);
            e.hidden = false;
            return;
        }
        cerrarEditor();
        HX.mensaje(HX.t('HX_Mem_Guardada'), 'ok');
        cargar();
    }

    function leerFichero() {
        const entrada = el('hx-i-fichero');
        return new Promise(function (resolver) {
            if (!entrada.files || entrada.files.length === 0) { resolver(null); return; }
            const lector = new FileReader();
            lector.onload = function () { resolver(String(lector.result)); };
            lector.onerror = function () { resolver(null); };
            lector.readAsText(entrada.files[0], 'utf-8');
        });
    }

    function pintarRechazadas(rechazadas) {
        const cuerpo = el('hx-i-rechazadas-filas');
        HX.vaciar(cuerpo);
        el('hx-i-rechazadas').hidden = !(rechazadas && rechazadas.length);
        (rechazadas || []).forEach(function (f) {
            cuerpo.appendChild(HX.nodo('tr', null, [
                HX.nodo('td', null, f.linea),
                HX.nodo('td', null, HX.codigo(f.codigo) + (f.campo ? ' (' + f.campo + ')' : ''))
            ]));
        });
    }

    function pintarColumnas(columnas) {
        el('hx-i-columnas').textContent = columnas && columnas.length ? HX.t('HX_Mem_ColumnasIgnoradas', columnas.join(', ')) : '';
    }

    async function previsualizar() {
        const contenido = await leerFichero();
        if (contenido === null) { HX.mensaje(HX.codigo('Mem_Err_FicheroVacio'), 'error'); return; }
        const r = await HX.api('POST', 'memorias/previsualizar', { contenido: contenido, formato: el('hx-i-formato').value });
        if (!r.ok) { HX.mensaje(HX.codigo(r.datos && r.datos.codigoMensaje), 'error'); return; }
        el('hx-i-resumen').textContent = HX.t('HX_Mem_ResumenPrevia', r.datos.validas, r.datos.rechazadas.length, r.datos.duplicadas, r.datos.fueraDeBandas);
        pintarRechazadas(r.datos.rechazadas);
        pintarColumnas(r.datos.columnasIgnoradas);
    }

    async function importar() {
        const contenido = await leerFichero();
        if (contenido === null) { HX.mensaje(HX.codigo('Mem_Err_FicheroVacio'), 'error'); return; }
        const r = await HX.api('POST', 'memorias/importar', {
            contenido: contenido,
            formato: el('hx-i-formato').value,
            grupo: el('hx-i-grupo').value,
            politica: el('hx-i-politica').value
        });
        if (!r.ok) { HX.mensaje(HX.codigo(r.datos && r.datos.codigoMensaje), 'error'); return; }
        el('hx-i-resumen').textContent = HX.t('HX_Mem_ResumenImportacion', r.datos.importadas, r.datos.fusionadas, r.datos.omitidas, r.datos.rechazadas.length, r.datos.fueraDeBandas);
        pintarRechazadas(r.datos.rechazadas);
        pintarColumnas(r.datos.columnasIgnoradas);
        cargar();
    }

    async function avisosExportacion(formato) {
        const grupo = el('hx-filtro-grupo').value;
        const r = await HX.api('GET', 'memorias/exportar/avisos?formato=' + formato + (grupo ? '&grupo=' + encodeURIComponent(grupo) : ''));
        const ul = el('hx-e-perdidas');
        HX.vaciar(ul);
        const aviso = el('hx-e-aviso');
        const lista = r.ok && Array.isArray(r.datos) ? r.datos : [];
        aviso.hidden = false;
        if (lista.length === 0) {
            aviso.textContent = HX.t('HX_Mem_ExportadoSinPerdida');
            return;
        }
        aviso.textContent = HX.t('HX_Mem_AvisoPerdida');
        lista.forEach(function (a) { ul.appendChild(HX.nodo('li', null, HX.t('HX_Mem_Perdida_' + a.campo, a.afectadas))); });
    }

    async function exportar(formato) {
        await avisosExportacion(formato);
        const grupo = el('hx-filtro-grupo').value;
        const nombre = formato === 'chirp' ? 'memorias-chirp.csv' : 'memorias-radioaficionado.csv';
        const r = await HX.descargar('GET', 'memorias/exportar?formato=' + formato + (grupo ? '&grupo=' + encodeURIComponent(grupo) : ''), nombre);
        if (!r.ok) { HX.mensaje(HX.codigo(r.datos && r.datos.codigoMensaje), 'error'); }
    }

    function iniciar() {
        el('hx-btn-nueva').addEventListener('click', function () { abrirEditor(null); });
        el('hx-btn-guardar').addEventListener('click', guardar);
        el('hx-btn-cancelar').addEventListener('click', cerrarEditor);
        el('hx-btn-deshacer').addEventListener('click', deshacer);
        el('hx-btn-ordenar-nombre').addEventListener('click', function () { ordenar('nombre'); });
        el('hx-btn-ordenar-frecuencia').addEventListener('click', function () { ordenar('frecuencia'); });
        el('hx-filtro-grupo').addEventListener('change', cargar);
        el('hx-buscar').addEventListener('input', function () {
            if (temporizadorBusqueda) { clearTimeout(temporizadorBusqueda); }
            temporizadorBusqueda = setTimeout(cargar, 250);
        });
        el('hx-btn-previsualizar').addEventListener('click', previsualizar);
        el('hx-btn-importar').addEventListener('click', importar);
        el('hx-btn-exp-chirp').addEventListener('click', function () { exportar('chirp'); });
        el('hx-btn-exp-propio').addEventListener('click', function () { exportar('propio'); });
        cargar();
    }

    document.addEventListener('DOMContentLoaded', iniciar);
    return { iniciar: iniciar };
})();
