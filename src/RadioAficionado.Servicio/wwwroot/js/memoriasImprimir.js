'use strict';

/** Hoja imprimible de memorias: tabla compacta de todas las memorias, agrupadas, lista para imprimir en una pagina. */
const MemoriasImprimir = (function () {
    function el(id) { return HX.el(id); }

    function tono(m) {
        if (m.tipoTono === 'Ninguno') { return ''; }
        if (m.tipoTono === 'DTCS') { return 'DTCS ' + (m.codigoDtcs === null ? '' : m.codigoDtcs); }
        const tx = m.tonoTxHz10 === null ? '' : HX.numero(m.tonoTxHz10 / 10, 1);
        return m.tipoTono + ' ' + tx;
    }

    async function iniciar() {
        el('hx-btn-imprimir').addEventListener('click', function () { window.print(); });
        const r = await HX.api('GET', 'memorias');
        el('hx-cargando').hidden = true;
        if (!r.ok) { HX.mensaje(HX.t('HX_ErrorCarga'), 'error'); return; }
        const lista = r.datos.memorias;
        el('hx-vacio').hidden = lista.length > 0;
        el('hx-tabla').hidden = lista.length === 0;
        const cuerpo = el('hx-filas');
        HX.vaciar(cuerpo);
        let grupo = null;
        lista.forEach(function (m) {
            if (m.grupo !== grupo) {
                grupo = m.grupo;
                const celda = HX.nodo('th', { colspan: '6', scope: 'colgroup', clase: 'hx-grupo-fila' }, grupo);
                cuerpo.appendChild(HX.nodo('tr', null, [celda]));
            }
            const sep = m.separacionHz === null ? '' : ' ' + HX.numero(m.separacionHz / 1e6, 6);
            cuerpo.appendChild(HX.nodo('tr', null, [
                HX.nodo('td', null, m.nombre),
                HX.nodo('td', null, HX.numero(m.frecuenciaHz / 1e6, 6)),
                HX.nodo('td', null, (m.duplex === 'Ninguno' ? '' : HX.t('HX_Mem_Duplex_' + m.duplex)) + sep),
                HX.nodo('td', null, m.modo),
                HX.nodo('td', null, tono(m)),
                HX.nodo('td', null, m.notas || '')
            ]));
        });
    }

    document.addEventListener('DOMContentLoaded', iniciar);
    return { iniciar: iniciar };
})();
