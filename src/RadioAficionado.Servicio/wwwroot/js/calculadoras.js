'use strict';

/**
 * Calculadoras de antena y linea de transmision. Las formulas viven en el servidor (motor unico en C#): este script solo dibuja la entrada
 * y el resultado, la formula usada, las hipotesis y los avisos, y gestiona los calculos guardados.
 */
const Calculadoras = (function () {
    const CAMPOS = {
        'dipolo': ['frecuenciaMhz', 'factor'],
        'vertical': ['frecuenciaMhz', 'factor'],
        'yagi': ['frecuenciaMhz', 'elementos'],
        'balun-relacion': ['impedanciaOrigenOhm', 'impedanciaCargaOhm'],
        'balun-cable': ['frecuenciaMhz', 'factorVelocidadCable'],
        'perdida-linea': ['cable', 'longitudMetros', 'frecuenciaMhz', 'roe', 'potenciaEntradaVatios'],
        'roe': ['roe'],
        'roe-potencias': ['potenciaDirecta', 'potenciaReflejada'],
        'comparar-cables': ['cableA', 'cableB', 'longitudMetros', 'frecuenciaMhz', 'roe'],
        'acoplador-l': ['frecuenciaMhz', 'resistenciaOrigenOhm', 'resistenciaCargaOhm'],
        'bobina-carga': ['frecuenciaMhz', 'reactanciaCapacitivaOhm'],
        'radiales': ['frecuenciaMhz', 'elevados'],
        'horizonte': ['alturaAMetros', 'alturaBMetros'],
        'trazador-roe': ['limiteRoe', 'puntos']
    };
    const SELECTORES_CABLE = ['cable', 'cableA', 'cableB'];
    const SVG_NS = 'http://www.w3.org/2000/svg';

    let tipos = [];
    let ejemplos = {};
    let cables = [];
    let ultimo = null;

    function el(id) { return HX.el(id); }

    function tipoActual() { return el('hx-tipo').value; }

    function crearCampo(id, tipo) {
        const idCampo = 'hx-c-' + id;
        const fila = HX.nodo('div', { clase: 'hx-campo' });
        const etiqueta = HX.nodo('label', { 'for': idCampo }, HX.t('HX_F_' + id));
        fila.appendChild(etiqueta);
        let control;
        if (SELECTORES_CABLE.indexOf(id) >= 0) {
            control = HX.nodo('select', { id: idCampo, clase: 'form-select form-select-sm' });
            cables.forEach(function (c) {
                control.appendChild(HX.nodo('option', { value: c.id }, c.nombre));
            });
        } else if (id === 'elevados') {
            control = HX.nodo('input', { id: idCampo, type: 'checkbox' });
        } else if (id === 'puntos') {
            control = HX.nodo('textarea', { id: idCampo, clase: 'form-control form-control-sm', rows: '8' });
            fila.appendChild(HX.nodo('p', { clase: 'hx-nota' }, HX.t('HX_Calc_PuntosEjemplo')));
        } else {
            control = HX.nodo('input', { id: idCampo, type: 'text', inputmode: 'decimal', clase: 'form-control form-control-sm', autocomplete: 'off' });
        }
        control.setAttribute('data-campo', id);
        fila.appendChild(control);
        const error = HX.nodo('p', { id: idCampo + '-error', clase: 'hx-error-campo', role: 'alert' });
        error.hidden = true;
        fila.appendChild(error);
        return fila;
    }

    function dibujarFormulario() {
        const tipo = tipoActual();
        const form = el('hx-formulario');
        HX.vaciar(form);
        CAMPOS[tipo].forEach(function (id) { form.appendChild(crearCampo(id, tipo)); });
        el('hx-descripcion').textContent = HX.t('HX_D_' + tipo);
        cargarEjemplo();
    }

    function cargarEjemplo() {
        const datos = ejemplos[tipoActual()] || {};
        establecerEntradas(datos);
    }

    function establecerEntradas(entradas) {
        el('hx-formulario').querySelectorAll('[data-campo]').forEach(function (c) {
            const valor = entradas[c.getAttribute('data-campo')];
            if (valor === undefined) { return; }
            if (c.type === 'checkbox') { c.checked = String(valor).toLowerCase() === 'true'; } else { c.value = valor; }
        });
    }

    function leerEntradas() {
        const entradas = {};
        el('hx-formulario').querySelectorAll('[data-campo]').forEach(function (c) {
            const id = c.getAttribute('data-campo');
            entradas[id] = c.type === 'checkbox' ? String(c.checked) : c.value;
        });
        return entradas;
    }

    function limpiarErrores() {
        el('hx-error').hidden = true;
        document.querySelectorAll('.hx-error-campo').forEach(function (e) { e.hidden = true; e.textContent = ''; });
        document.querySelectorAll('[data-campo]').forEach(function (c) { c.removeAttribute('aria-invalid'); });
    }

    function mostrarError(datos) {
        const cod = datos && datos.codigoMensaje ? datos.codigoMensaje : 'ErrorCarga';
        const texto = HX.codigo(cod);
        const campo = datos && datos.campo ? document.getElementById('hx-c-' + datos.campo) : null;
        if (campo) {
            campo.setAttribute('aria-invalid', 'true');
            const e = document.getElementById('hx-c-' + datos.campo + '-error');
            e.textContent = texto;
            e.hidden = false;
        }
        const global = el('hx-error');
        global.textContent = texto;
        global.hidden = false;
        el('hx-resultado').hidden = true;
        el('hx-vacio').hidden = true;
    }

    function formatoValor(v) {
        const unidad = v.unidad ? ' ' + v.unidad : '';
        return HX.numero(v.valor, Math.abs(v.valor) >= 100 ? 1 : 3) + unidad;
    }

    function dibujarResultado(r) {
        el('hx-vacio').hidden = true;
        el('hx-resultado').hidden = false;
        el('hx-estimacion').hidden = !r.esEstimacion;
        const cuerpo = el('hx-valores');
        HX.vaciar(cuerpo);
        r.valores.forEach(function (v) {
            cuerpo.appendChild(HX.nodo('tr', null, [
                HX.nodo('th', { scope: 'row' }, HX.t('HX_V_' + v.clave)),
                HX.nodo('td', null, formatoValor(v))
            ]));
        });
        llenarLista('hx-formulas', r.formulas, null);
        llenarLista('hx-hipotesis', r.hipotesis, null);
        llenarLista('hx-avisos', r.avisos, function (a) { return HX.codigo(a); });
        const filas = el('hx-yagi-filas');
        HX.vaciar(filas);
        el('hx-yagi').hidden = !(r.elementos && r.elementos.length);
        (r.elementos || []).forEach(function (e) {
            filas.appendChild(HX.nodo('tr', null, [
                HX.nodo('th', { scope: 'row' }, HX.t('HX_E_' + e.nombre)),
                HX.nodo('td', null, HX.numero(e.longitudMetros, 3)),
                HX.nodo('td', null, HX.numero(e.posicionMetros, 3))
            ]));
        });
        if (r.lineasRechazadas && r.lineasRechazadas.length) {
            el('hx-avisos').appendChild(HX.nodo('li', null, HX.t('HX_Calc_LineasRechazadas', r.lineasRechazadas.join(', '))));
        }
        dibujarFigura(r);
    }

    function llenarLista(id, items, traducir) {
        const ul = el(id);
        HX.vaciar(ul);
        (items || []).forEach(function (i) { ul.appendChild(HX.nodo('li', null, traducir ? traducir(i) : i)); });
    }

    function svg(etiqueta, atributos, texto) {
        const n = document.createElementNS(SVG_NS, etiqueta);
        Object.keys(atributos || {}).forEach(function (k) { n.setAttribute(k, atributos[k]); });
        if (texto !== undefined) { n.textContent = texto; }
        return n;
    }

    function dibujarFigura(r) {
        const fig = el('hx-figura');
        const lienzo = el('hx-svg');
        HX.vaciar(lienzo);
        fig.hidden = true;
        if (r.tipo === 'dipolo' || r.tipo === 'vertical') {
            fig.hidden = false;
            el('hx-figura-titulo').textContent = HX.t('HX_Calc_Esquema');
            const largo = r.valores.find(function (v) { return v.clave === 'LongitudTotal' || v.clave === 'LongitudRadiador'; });
            if (r.tipo === 'dipolo') {
                lienzo.appendChild(svg('line', { x1: '40', y1: '60', x2: '360', y2: '60', 'class': 'hx-svg-elemento' }));
                lienzo.appendChild(svg('line', { x1: '200', y1: '60', x2: '200', y2: '120', 'class': 'hx-svg-linea' }));
                lienzo.appendChild(svg('text', { x: '200', y: '40', 'text-anchor': 'middle', 'class': 'hx-svg-texto' }, HX.numero(largo.valor, 2) + ' ' + largo.unidad));
            } else {
                lienzo.appendChild(svg('line', { x1: '200', y1: '20', x2: '200', y2: '110', 'class': 'hx-svg-elemento' }));
                lienzo.appendChild(svg('line', { x1: '90', y1: '130', x2: '310', y2: '130', 'class': 'hx-svg-linea' }));
                lienzo.appendChild(svg('text', { x: '215', y: '70', 'class': 'hx-svg-texto' }, HX.numero(largo.valor, 2) + ' ' + largo.unidad));
            }
        } else if (r.tipo === 'yagi' && r.elementos && r.elementos.length) {
            fig.hidden = false;
            el('hx-figura-titulo').textContent = HX.t('HX_Calc_Esquema');
            const boom = Math.max.apply(null, r.elementos.map(function (e) { return e.posicionMetros; })) || 1;
            const mayor = Math.max.apply(null, r.elementos.map(function (e) { return e.longitudMetros; }));
            lienzo.appendChild(svg('line', { x1: '30', y1: '80', x2: '370', y2: '80', 'class': 'hx-svg-linea' }));
            r.elementos.forEach(function (e) {
                const x = 40 + (e.posicionMetros / boom) * 320;
                const mitad = (e.longitudMetros / mayor) * 60;
                lienzo.appendChild(svg('line', { x1: String(x), y1: String(80 - mitad), x2: String(x), y2: String(80 + mitad), 'class': 'hx-svg-elemento' }));
            });
        } else if (r.tipo === 'trazador-roe' && r.puntos && r.puntos.length > 1) {
            fig.hidden = false;
            el('hx-figura-titulo').textContent = HX.t('HX_Calc_Curva');
            dibujarCurvaRoe(lienzo, r);
        }
    }

    function dibujarCurvaRoe(lienzo, r) {
        const p = r.puntos;
        const fMin = p[0].frecuenciaMhz;
        const fMax = p[p.length - 1].frecuenciaMhz;
        const roeMax = Math.max(3, Math.max.apply(null, p.map(function (x) { return x.roe; })));
        const limiteTexto = el('hx-c-limiteRoe') ? HX.leerNumero(el('hx-c-limiteRoe').value) : null;
        const x = function (f) { return 40 + ((f - fMin) / ((fMax - fMin) || 1)) * 340; };
        const y = function (roe) { return 140 - ((roe - 1) / (roeMax - 1)) * 120; };
        lienzo.appendChild(svg('line', { x1: '40', y1: '140', x2: '380', y2: '140', 'class': 'hx-svg-linea' }));
        lienzo.appendChild(svg('line', { x1: '40', y1: '20', x2: '40', y2: '140', 'class': 'hx-svg-linea' }));
        if (limiteTexto && limiteTexto > 1 && limiteTexto < roeMax) {
            lienzo.appendChild(svg('line', { x1: '40', y1: String(y(limiteTexto)), x2: '380', y2: String(y(limiteTexto)), 'class': 'hx-svg-limite' }));
        }
        lienzo.appendChild(svg('polyline', { points: p.map(function (q) { return x(q.frecuenciaMhz) + ',' + y(q.roe); }).join(' '), 'class': 'hx-svg-curva' }));
        const mejor = p.reduce(function (a, b) { return b.roe < a.roe ? b : a; });
        lienzo.appendChild(svg('circle', { cx: String(x(mejor.frecuenciaMhz)), cy: String(y(mejor.roe)), r: '4', 'class': 'hx-svg-punto' }));
        lienzo.appendChild(svg('text', { x: '40', y: '156', 'class': 'hx-svg-texto' }, HX.numero(fMin, 3)));
        lienzo.appendChild(svg('text', { x: '380', y: '156', 'text-anchor': 'end', 'class': 'hx-svg-texto' }, HX.numero(fMax, 3)));
        lienzo.appendChild(svg('text', { x: '44', y: '16', 'class': 'hx-svg-texto' }, HX.numero(roeMax, 1)));
    }

    async function calcular() {
        limpiarErrores();
        const tipo = tipoActual();
        const entradas = leerEntradas();
        el('hx-btn-calcular').disabled = true;
        const r = await HX.api('POST', 'calc/' + tipo, { entradas: entradas });
        el('hx-btn-calcular').disabled = false;
        if (!r.ok) {
            mostrarError(r.datos);
            return;
        }
        ultimo = { tipo: tipo, entradas: entradas };
        dibujarResultado(r.datos);
    }

    async function guardar() {
        if (!ultimo) { return; }
        const nombre = el('hx-nombre').value.trim();
        const r = await HX.api('POST', 'calc/guardados', { nombre: nombre, tipo: ultimo.tipo, entradas: ultimo.entradas, notas: el('hx-notas').value });
        if (!r.ok) {
            HX.mensaje(HX.codigo(r.datos && r.datos.codigoMensaje), 'error');
            return;
        }
        HX.mensaje(HX.t('HX_Calc_Guardado'), 'ok');
        cargarGuardados();
    }

    async function exportar() {
        if (!ultimo) { return; }
        const r = await HX.descargar('POST', 'calc/exportar', 'calculo.txt', { tipo: ultimo.tipo, entradas: ultimo.entradas, nombre: el('hx-nombre').value.trim(), notas: el('hx-notas').value });
        if (!r.ok) { HX.mensaje(HX.codigo(r.datos && r.datos.codigoMensaje), 'error'); }
    }

    async function cargarGuardados() {
        const r = await HX.api('GET', 'calc/guardados');
        const ul = el('hx-guardados');
        HX.vaciar(ul);
        const lista = r.ok && Array.isArray(r.datos) ? r.datos : [];
        el('hx-guardados-vacio').hidden = lista.length > 0;
        lista.forEach(function (c) {
            const abrir = HX.nodo('button', { type: 'button', clase: 'btn btn-sm btn-outline-light' }, HX.t('HX_Calc_Abrir'));
            abrir.addEventListener('click', function () { abrirGuardado(c); });
            const borrar = HX.nodo('button', { type: 'button', clase: 'btn btn-sm btn-outline-light' }, HX.t('HX_Borrar'));
            borrar.addEventListener('click', async function () {
                await HX.api('DELETE', 'calc/guardados/' + c.id);
                cargarGuardados();
            });
            const texto = c.nombre + ' (' + HX.t('HX_T_' + c.tipo) + ')' + (c.notas ? ' - ' + c.notas : '');
            ul.appendChild(HX.nodo('li', null, [HX.nodo('span', null, texto + ' '), abrir, HX.nodo('span', null, ' '), borrar]));
        });
    }

    function abrirGuardado(c) {
        el('hx-tipo').value = c.tipo;
        dibujarFormularioSinEjemplo();
        establecerEntradas(c.entradas || {});
        el('hx-nombre').value = c.nombre;
        el('hx-notas').value = c.notas || '';
        calcular();
    }

    function dibujarFormularioSinEjemplo() {
        const tipo = tipoActual();
        const form = el('hx-formulario');
        HX.vaciar(form);
        CAMPOS[tipo].forEach(function (id) { form.appendChild(crearCampo(id, tipo)); });
        el('hx-descripcion').textContent = HX.t('HX_D_' + tipo);
    }

    async function iniciar() {
        const r = await HX.api('GET', 'calc/tipos');
        if (!r.ok) {
            HX.mensaje(HX.t('HX_ErrorCarga'), 'error');
            return;
        }
        tipos = r.datos.tipos;
        ejemplos = r.datos.ejemplos;
        cables = r.datos.cables;
        const selector = el('hx-tipo');
        tipos.forEach(function (t) { selector.appendChild(HX.nodo('option', { value: t }, HX.t('HX_T_' + t))); });
        if (el('hx-cables-fichero') && r.datos.ficheroCables) {
            el('hx-cables-fichero').textContent = HX.t('HX_Calc_CablesFichero', r.datos.ficheroCables);
        }
        if (el('hx-cables-aviso') && r.datos.erroresCatalogo && r.datos.erroresCatalogo.length) {
            const aviso = el('hx-cables-aviso');
            aviso.textContent = HX.t('HX_Calc_CablesErrores');
            aviso.hidden = false;
        }
        selector.addEventListener('change', function () { limpiarErrores(); el('hx-resultado').hidden = true; el('hx-vacio').hidden = false; dibujarFormulario(); });
        el('hx-btn-calcular').addEventListener('click', calcular);
        el('hx-btn-ejemplo').addEventListener('click', cargarEjemplo);
        // La Web publica no guarda calculos: esos controles solo existen en el Servicio local.
        if (el('hx-btn-guardar')) { el('hx-btn-guardar').addEventListener('click', guardar); }
        if (el('hx-btn-exportar')) { el('hx-btn-exportar').addEventListener('click', exportar); }
        el('hx-formulario').addEventListener('keydown', function (ev) {
            if (ev.key === 'Enter' && ev.target.tagName !== 'TEXTAREA') { ev.preventDefault(); calcular(); }
        });
        dibujarFormulario();
        if (el('hx-guardados')) { cargarGuardados(); }
    }

    document.addEventListener('DOMContentLoaded', iniciar);
    return { iniciar: iniciar };
})();
