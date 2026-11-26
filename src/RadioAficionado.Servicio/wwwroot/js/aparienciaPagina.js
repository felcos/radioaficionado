'use strict';
// aparienciaPagina.js: pantalla de apariencia (PRP sistema-temas-ux, Fases 6 y 7). Vista previa con deshacer, programacion por hora o puesta de
// sol, simulador de daltonismo, temas propios (exportar e importar) y relanzar el recorrido. Las reglas (validacion de temas, programacion)
// viven en el servidor: aqui solo se pintan los resultados. Los textos llegan localizados en <script id="apa-textos">.
const AparienciaPagina = (function () {
    const TAMANO_MAXIMO_BYTES = 64 * 1024;
    const textos = leerTextos();

    function leerTextos() {
        try {
            const nodo = document.getElementById('apa-textos');
            return nodo ? JSON.parse(nodo.textContent) : {};
        } catch (error) {
            return {};
        }
    }

    function tx(clave, ...argumentos) {
        const plantilla = textos[clave] || clave;
        return plantilla.replace(/\{(\d+)\}/g, (m, i) => (argumentos[Number(i)] === undefined ? '' : String(argumentos[Number(i)])));
    }

    function el(id) { return document.getElementById(id); }

    function mostrar(texto, tipo) {
        const destino = el('apa-mensaje');
        if (!destino) { return; }
        destino.textContent = texto || '';
        if (tipo) { destino.setAttribute('data-tipo', tipo); } else { destino.removeAttribute('data-tipo'); }
    }

    function anunciar(texto) {
        if (typeof RaAccesibilidad !== 'undefined' && RaAccesibilidad.anunciar) {
            RaAccesibilidad.anunciar(texto, { clave: 'apariencia' });
        }
    }

    async function api(url, opciones) {
        const respuesta = await fetch(url, opciones);
        let cuerpo = null;
        try { cuerpo = await respuesta.json(); } catch (error) { cuerpo = null; }
        return { ok: respuesta.ok, estado: respuesta.status, cuerpo: cuerpo };
    }

    // ---------------------------------------------------------------- vista previa
    function iniciarVistaPrevia() {
        const selector = el('apa-tema');
        const boton = el('apa-previsualizar');
        if (!selector || !boton) { return; }
        selector.value = RaTemas.preferenciaActual();
        boton.addEventListener('click', function () { RaVistaPrevia.previsualizar(selector.value); });
    }

    // ---------------------------------------------------------------- programacion
    function leerProgramacion() {
        return {
            modo: el('apa-prog-modo').value,
            temaDia: el('apa-prog-dia').value,
            temaNoche: el('apa-prog-noche').value,
            inicioNoche: el('apa-prog-inicio').value || '20:00',
            finNoche: el('apa-prog-fin').value || '07:00',
            desplazamientoMinutos: parseInt(el('apa-prog-desplazamiento').value, 10) || 0
        };
    }

    async function guardarProgramacion() {
        try {
            const r = await api('/api/apariencia/programacion', {
                method: 'PUT',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify(leerProgramacion())
            });
            if (r.ok) {
                mostrar(tx('guardado'), 'ok');
                anunciar(tx('guardado'));
                const ahora = await api('/api/apariencia/programacion/ahora');
                if (ahora.ok && ahora.cuerpo && ahora.cuerpo.activa) {
                    el('apa-prog-ahora').textContent = tx('ahora', ahora.cuerpo.tema);
                    RaTemas.aplicar(ahora.cuerpo.tema, 'programacion');
                    document.documentElement.setAttribute('data-tema-programado', '/api/apariencia/programacion/ahora');
                    RaProgramacion.iniciar('/api/apariencia/programacion/ahora');
                } else {
                    el('apa-prog-ahora').textContent = '';
                }
            } else {
                const motivo = r.cuerpo && r.cuerpo.errores ? r.cuerpo.errores.join('; ') : String(r.estado);
                mostrar(tx('errorProg', motivo), 'error');
            }
        } catch (error) {
            mostrar(tx('errorRed'), 'error');
        }
    }

    function iniciarProgramacion() {
        const guardar = el('apa-prog-guardar');
        if (guardar) { guardar.addEventListener('click', guardarProgramacion); }
    }

    // ---------------------------------------------------------------- simulador de daltonismo
    function iniciarSimulador() {
        const selector = el('apa-sim');
        if (!selector) { return; }
        selector.value = RaSimulador.activo();
        selector.addEventListener('change', function () {
            const aplicado = RaSimulador.aplicar(selector.value);
            const texto = aplicado ? tx('simActiva', selector.options[selector.selectedIndex].text) : tx('simInactiva');
            mostrar(texto, 'ok');
            anunciar(texto);
        });
    }

    // ---------------------------------------------------------------- temas propios
    function pintarErrores(errores) {
        const lista = el('apa-errores-importar');
        if (!lista) { return; }
        lista.replaceChildren();
        (errores || []).forEach(function (motivo) {
            const li = document.createElement('li');
            li.textContent = motivo;
            lista.appendChild(li);
        });
        lista.hidden = !errores || errores.length === 0;
    }

    async function importar() {
        const entrada = el('apa-fichero');
        pintarErrores([]);
        if (!entrada || !entrada.files || entrada.files.length === 0) { return; }
        const fichero = entrada.files[0];
        if (fichero.size > TAMANO_MAXIMO_BYTES) {
            mostrar(tx('rechazado', tx('grande')), 'error');
            pintarErrores([tx('grande')]);
            return;
        }
        try {
            const contenido = await fichero.text();
            const r = await api('/api/apariencia/temas/importar', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: contenido
            });
            if (r.ok) {
                mostrar(tx('importado', r.cuerpo.nombre), 'ok');
                anunciar(tx('importado', r.cuerpo.nombre));
                window.setTimeout(function () { window.location.reload(); }, 600);
            } else {
                const errores = r.cuerpo && r.cuerpo.errores ? r.cuerpo.errores : [String(r.estado)];
                mostrar(tx('rechazado', errores[0]), 'error');
                pintarErrores(errores);
            }
        } catch (error) {
            mostrar(tx('errorRed'), 'error');
        }
    }

    function exportar() {
        const enlace = document.createElement('a');
        enlace.href = '/api/apariencia/temas/exportar/' + encodeURIComponent(RaTemas.temaActivo());
        enlace.download = '';
        document.body.appendChild(enlace);
        enlace.click();
        document.body.removeChild(enlace);
    }

    async function quitar(id) {
        try {
            const r = await fetch('/api/apariencia/temas/propios/' + encodeURIComponent(id), { method: 'DELETE' });
            if (r.ok || r.status === 204) {
                mostrar(tx('quitado'), 'ok');
                anunciar(tx('quitado'));
                window.setTimeout(function () { window.location.reload(); }, 400);
            } else {
                mostrar(tx('errorRed'), 'error');
            }
        } catch (error) {
            mostrar(tx('errorRed'), 'error');
        }
    }

    function iniciarPropios() {
        const importarBoton = el('apa-importar');
        const exportarBoton = el('apa-exportar');
        if (importarBoton) { importarBoton.addEventListener('click', importar); }
        if (exportarBoton) { exportarBoton.addEventListener('click', exportar); }
        const filas = el('apa-propios-filas');
        if (filas) {
            filas.addEventListener('click', function (evento) {
                const boton = evento.target.closest('button[data-accion]');
                if (!boton) { return; }
                const id = boton.getAttribute('data-id');
                if (boton.getAttribute('data-accion') === 'previsualizar') { RaVistaPrevia.previsualizar(id); }
                if (boton.getAttribute('data-accion') === 'quitar') { quitar(id); }
            });
        }
        const tabla = el('apa-propios-tabla');
        if (tabla && tabla.hidden && typeof RaEstados !== 'undefined') {
            RaEstados.vacio('apa-propios-vacio', { titulo: tx('vacioTitulo'), mensaje: tx('vacioMensaje') });
        }
    }

    function iniciarRecorrido() {
        const boton = el('apa-recorrido');
        if (!boton) { return; }
        boton.addEventListener('click', function () {
            if (typeof RaRecorrido !== 'undefined') { RaRecorrido.abrir(); }
        });
    }

    function iniciar() {
        if (typeof RaTemas === 'undefined') { return; }
        iniciarVistaPrevia();
        iniciarProgramacion();
        iniciarSimulador();
        iniciarPropios();
        iniciarRecorrido();
    }

    document.addEventListener('DOMContentLoaded', iniciar);
    return { iniciar: iniciar };
})();
