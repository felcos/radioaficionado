'use strict';
// accesibilidadPagina.js: pantalla de accesibilidad (PRP de plataforma y accesibilidad). Muestra y guarda las preferencias (anuncios, voz,
// bajo consumo, apariencia) y permite reasignar atajos. Las reglas de atajos las aplica el servidor (GestorAtajos): aqui solo se pintan.
const AccesibilidadPagina = (function () {
    const textos = leerTextos();
    let estado = null;
    let comandoEnCaptura = null;
    let acordesCapturados = [];
    let asignacionPendiente = null;

    function leerTextos() {
        try {
            const nodo = document.getElementById('acc-textos');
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

    function mostrar(destinoId, texto, tipo) {
        const destino = el(destinoId);
        if (!destino) { return; }
        destino.textContent = texto || '';
        if (tipo) { destino.setAttribute('data-tipo', tipo); } else { destino.removeAttribute('data-tipo'); }
    }

    async function api(url, opciones) {
        const cabeceras = Object.assign({ 'Content-Type': 'application/json' }, (opciones && opciones.headers) || {});
        const respuesta = await fetch(url, Object.assign({}, opciones, { headers: cabeceras }));
        let cuerpo = null;
        try { cuerpo = await respuesta.json(); } catch (error) { cuerpo = null; }
        return { ok: respuesta.ok, estado: respuesta.status, cuerpo: cuerpo };
    }

    function nombreDe(idComando) {
        const comando = RaAccesibilidad.configuracion().catalogo.find((c) => c.id === idComando);
        return comando ? comando.nombre : idComando;
    }

    function aplicarEstado(nuevo) {
        if (!nuevo) { return; }
        estado = nuevo;
        RaAccesibilidad.actualizarEstado(nuevo);
        pintar();
    }

    // ------------------------------------------------------------------ preferencias

    function pintar() {
        el('acc-anuncios').checked = Boolean(estado.anuncios);
        el('acc-voz-activar').checked = Boolean(estado.avisosVoz);
        document.querySelectorAll('#acc-voz-eventos input[data-evento]').forEach((caja) => {
            caja.checked = estado.voz ? estado.voz[caja.getAttribute('data-evento')] !== false : true;
            caja.disabled = !estado.avisosVoz;
        });
        el('acc-bajo-consumo').checked = Boolean(estado.bajoConsumo);
        pintarDetalleConsumo();
        pintarAtajos();
    }

    function pintarDetalleConsumo() {
        const destino = el('acc-consumo-detalle');
        const plantilla = destino.getAttribute('data-plantilla') || '';
        const perfil = estado.perfil || {};
        destino.textContent = plantilla
            .replace('{0}', String(perfil.fotogramasMaximosGrafico || ''))
            .replace('{1}', String(perfil.multiplicadorIntervalos || ''));
    }

    async function guardarPreferencias(cambio) {
        try {
            const r = await api('/api/accesibilidad/preferencias', { method: 'PUT', body: JSON.stringify(cambio) });
            if (r.ok) {
                aplicarEstado(r.cuerpo);
                mostrar('acc-mensaje', tx('guardado'), 'ok');
            } else {
                mostrar('acc-mensaje', tx('errorGuardar'), 'error');
            }
        } catch (error) {
            mostrar('acc-mensaje', tx('errorRed'), 'error');
        }
    }

    async function guardarApariencia(cambio) {
        try {
            const r = await api('/api/configuracion/preferencias', { method: 'POST', body: JSON.stringify(cambio) });
            mostrar('acc-mensaje', r.ok ? tx('guardado') : tx('errorGuardar'), r.ok ? 'ok' : 'error');
        } catch (error) {
            mostrar('acc-mensaje', tx('errorRed'), 'error');
        }
    }

    async function cargarApariencia() {
        try {
            const r = await api('/api/configuracion/preferencias');
            if (!r.ok || !r.cuerpo) { return; }
            const tamano = Number(r.cuerpo.tamanoTexto) || 100;
            el('acc-tamano-texto').value = String(tamano);
            el('acc-tamano-valor').textContent = tamano + ' %';
            el('acc-densidad').value = r.cuerpo.densidad === 'compacta' ? 'compacta' : 'comoda';
            el('acc-movimiento').value = ['reducir', 'normal'].includes(r.cuerpo.movimiento) ? r.cuerpo.movimiento : 'sistema';
        } catch (error) {
            // Sin conexion con la API: los controles se quedan con sus valores por defecto.
        }
    }

    function enlazarPreferencias() {
        el('acc-anuncios').addEventListener('change', (e) => guardarPreferencias({ anuncios: e.target.checked }));
        el('acc-voz-activar').addEventListener('change', (e) => guardarPreferencias({ avisosVoz: e.target.checked }));
        el('acc-bajo-consumo').addEventListener('change', (e) => guardarPreferencias({ bajoConsumo: e.target.checked }));
        document.querySelectorAll('#acc-voz-eventos input[data-evento]').forEach((caja) => {
            caja.addEventListener('change', () => {
                const voz = Object.assign({}, estado.voz);
                voz[caja.getAttribute('data-evento')] = caja.checked;
                guardarPreferencias({ voz: voz });
            });
        });

        el('acc-probar-anuncio').addEventListener('click', () => RaAccesibilidad.anunciar(tx('pruebaAnuncio'), { clave: 'prueba', urgente: true }));
        el('acc-probar-voz').addEventListener('click', () => {
            const frase = tx('pruebaVoz');
            if (RaAccesibilidad.vozDisponible()) {
                const locucion = new window.SpeechSynthesisUtterance(frase);
                locucion.lang = RaAccesibilidad.configuracion().cultura || 'es';
                window.speechSynthesis.speak(locucion);
            }
            RaAccesibilidad.avisoVisual(frase);
        });
        if (!RaAccesibilidad.vozDisponible()) { el('acc-voz-no-disponible').hidden = false; }

        const rango = el('acc-tamano-texto');
        rango.addEventListener('input', () => {
            el('acc-tamano-valor').textContent = rango.value + ' %';
            document.documentElement.style.fontSize = rango.value + '%';
        });
        rango.addEventListener('change', () => guardarApariencia({ tamanoTexto: Number(rango.value) }));
        el('acc-densidad').addEventListener('change', (e) => {
            document.documentElement.setAttribute('data-densidad', e.target.value);
            guardarApariencia({ densidad: e.target.value });
        });
        el('acc-movimiento').addEventListener('change', (e) => {
            if (e.target.value === 'sistema') { document.documentElement.removeAttribute('data-movimiento'); }
            else { document.documentElement.setAttribute('data-movimiento', e.target.value); }
            guardarApariencia({ movimiento: e.target.value });
        });
    }

    // ------------------------------------------------------------------ atajos

    function pintarAtajos() {
        const atajos = estado.atajos;
        const deFabrica = atajos.activo === 'defecto';
        const selector = el('acc-esquema');
        selector.textContent = '';
        atajos.esquemas.forEach((nombre) => {
            const opcion = document.createElement('option');
            opcion.value = nombre;
            opcion.textContent = nombre;
            opcion.selected = nombre === atajos.activo;
            selector.appendChild(opcion);
        });
        el('acc-esquema-fabrica').hidden = !deFabrica;
        el('acc-esquema-eliminar').disabled = deFabrica;

        const cuerpo = el('acc-atajos-filas');
        cuerpo.textContent = '';
        RaAccesibilidad.configuracion().catalogo.forEach((comando) => {
            const fila = document.createElement('tr');
            const celdaNombre = document.createElement('th');
            celdaNombre.scope = 'row';
            celdaNombre.textContent = comando.nombre;
            const celdaAtajo = document.createElement('td');
            const campo = document.createElement('input');
            campo.type = 'text';
            campo.className = 'form-control form-control-sm';
            campo.value = atajos.efectivos[comando.id] || '';
            campo.disabled = deFabrica;
            campo.setAttribute('aria-label', tx('accionPara', comando.nombre));
            campo.setAttribute('placeholder', tx('sinAtajo'));
            campo.setAttribute('autocomplete', 'off');
            campo.addEventListener('change', () => asignar(comando.id, campo.value.trim(), false));
            celdaAtajo.appendChild(campo);

            const celdaAcciones = document.createElement('td');
            const capturar = document.createElement('button');
            capturar.type = 'button';
            capturar.className = 'btn btn-sm btn-outline-light me-1';
            capturar.textContent = tx('cambiar');
            capturar.disabled = deFabrica;
            capturar.setAttribute('aria-label', tx('cambiar') + ': ' + comando.nombre);
            capturar.addEventListener('click', () => abrirCaptura(comando.id));
            const quitar = document.createElement('button');
            quitar.type = 'button';
            quitar.className = 'btn btn-sm btn-outline-light';
            quitar.textContent = tx('quitar');
            quitar.disabled = deFabrica || !atajos.efectivos[comando.id];
            quitar.setAttribute('aria-label', tx('quitar') + ': ' + comando.nombre);
            quitar.addEventListener('click', () => asignar(comando.id, '', false));
            celdaAcciones.appendChild(capturar);
            celdaAcciones.appendChild(quitar);

            fila.appendChild(celdaNombre);
            fila.appendChild(celdaAtajo);
            fila.appendChild(celdaAcciones);
            cuerpo.appendChild(fila);
        });

        const lista = el('acc-conflictos');
        lista.textContent = '';
        atajos.conflictos.forEach((c) => {
            const item = document.createElement('li');
            item.textContent = tx('conflictoConDetalle', nombreDe(c.idA), nombreDe(c.idB), c.atajo) + ' (' + (c.esPrefijo ? tx('prefijo') : tx('igual')) + ')';
            lista.appendChild(item);
        });
        el('acc-conflictos-caja').hidden = atajos.conflictos.length === 0;
    }

    async function asignar(idComando, atajo, sustituir) {
        try {
            const r = await api('/api/accesibilidad/atajos/asignar', { method: 'POST', body: JSON.stringify({ idComando: idComando, atajo: atajo, sustituir: sustituir }) });
            if (r.ok) {
                aplicarEstado(r.cuerpo.estado);
                mostrar('acc-atajos-estado', atajo ? tx('asignado', nombreDe(idComando), r.cuerpo.resultado.normalizado) : tx('quitado', nombreDe(idComando)), 'ok');
                return;
            }
            const resultado = r.cuerpo && r.cuerpo.resultado ? r.cuerpo.resultado : null;
            if (r.estado === 409 && resultado) {
                const otros = resultado.comandosEnConflicto.map(nombreDe).join(', ');
                asignacionPendiente = { idComando: idComando, atajo: atajo };
                el('acc-conflicto-texto').textContent = tx('conflicto', resultado.normalizado, otros);
                el('acc-dialogo-conflicto').showModal();
                el('acc-conflicto-cancelar').focus();
                return;
            }
            // Invalido, reservado o esquema de fabrica: se avisa y se repinta el valor anterior.
            let clave = 'invalido';
            if (r.cuerpo && r.cuerpo.error === 'EsquemaDeFabrica') { clave = 'fabrica'; }
            else if (resultado && resultado.motivo === 4) { clave = 'reservado'; }
            mostrar('acc-atajos-estado', tx(clave), 'error');
            pintarAtajos();
        } catch (error) {
            mostrar('acc-atajos-estado', tx('errorRed'), 'error');
            pintarAtajos();
        }
    }

    function abrirCaptura(idComando) {
        comandoEnCaptura = idComando;
        acordesCapturados = [];
        el('acc-captura-valor').textContent = ' ';
        el('acc-captura-titulo').textContent = nombreDe(idComando);
        el('acc-dialogo-captura').showModal();
        el('acc-captura-valor').focus();
    }

    function enlazarCaptura() {
        const zona = el('acc-captura-valor');
        zona.addEventListener('keydown', (e) => {
            // Tab y Escape siguen funcionando para salir de la zona y del dialogo.
            if (e.key === 'Tab' || e.key === 'Escape') { return; }
            e.preventDefault();
            e.stopPropagation();
            const acorde = window.RaAtajos.acordeDe(e);
            if (acorde === null) { return; }
            if (acordesCapturados.length >= 2) { acordesCapturados = []; }
            acordesCapturados.push(acorde);
            zona.textContent = acordesCapturados.join(' ');
        });
        el('acc-captura-aceptar').addEventListener('click', () => {
            const atajo = acordesCapturados.join(' ');
            el('acc-dialogo-captura').close();
            if (atajo && comandoEnCaptura) { asignar(comandoEnCaptura, atajo, false); }
        });
        el('acc-captura-cancelar').addEventListener('click', () => el('acc-dialogo-captura').close());

        el('acc-conflicto-sustituir').addEventListener('click', () => {
            el('acc-dialogo-conflicto').close();
            if (asignacionPendiente) { asignar(asignacionPendiente.idComando, asignacionPendiente.atajo, true); asignacionPendiente = null; }
        });
        el('acc-conflicto-cancelar').addEventListener('click', () => {
            el('acc-dialogo-conflicto').close();
            asignacionPendiente = null;
            pintarAtajos();
        });
    }

    async function llamarEsquema(url, metodo, cuerpo, mensajeOk) {
        try {
            const r = await api(url, { method: metodo, body: cuerpo ? JSON.stringify(cuerpo) : undefined });
            if (r.ok) {
                aplicarEstado(r.cuerpo.estado || r.cuerpo);
                mostrar('acc-atajos-estado', mensajeOk, 'ok');
            } else {
                mostrar('acc-atajos-estado', tx('invalido'), 'error');
                pintarAtajos();
            }
        } catch (error) {
            mostrar('acc-atajos-estado', tx('errorRed'), 'error');
        }
    }

    function enlazarEsquemas() {
        el('acc-esquema').addEventListener('change', (e) => llamarEsquema('/api/accesibilidad/atajos/activar', 'POST', { nombre: e.target.value }, tx('guardado')));
        el('acc-esquema-nuevo').addEventListener('click', () => {
            const nombre = window.prompt(tx('nombreEsquema'));
            if (nombre && nombre.trim()) {
                llamarEsquema('/api/accesibilidad/atajos/esquemas', 'POST', { nombre: nombre.trim() }, tx('esquemaCreado', nombre.trim()));
            }
        });
        el('acc-esquema-eliminar').addEventListener('click', () => {
            const nombre = estado.atajos.activo;
            if (nombre !== 'defecto' && window.confirm(tx('confirmarEliminar', nombre))) {
                llamarEsquema('/api/accesibilidad/atajos/esquemas/' + encodeURIComponent(nombre), 'DELETE', null, tx('esquemaEliminado', nombre));
            }
        });
        el('acc-esquema-restaurar').addEventListener('click', () => llamarEsquema('/api/accesibilidad/atajos/restaurar', 'POST', null, tx('restaurado')));
        el('acc-esquema-exportar').addEventListener('click', async () => {
            try {
                const respuesta = await fetch('/api/accesibilidad/atajos/exportar');
                const contenido = await respuesta.text();
                const enlace = document.createElement('a');
                enlace.href = URL.createObjectURL(new Blob([contenido], { type: 'application/json' }));
                enlace.download = 'atajos-radioaficionado.json';
                document.body.appendChild(enlace);
                enlace.click();
                enlace.remove();
                window.setTimeout(() => URL.revokeObjectURL(enlace.href), 1000);
            } catch (error) {
                mostrar('acc-atajos-estado', tx('errorRed'), 'error');
            }
        });
        el('acc-esquema-importar').addEventListener('click', () => el('acc-esquema-fichero').click());
        el('acc-esquema-fichero').addEventListener('change', async (e) => {
            const fichero = e.target.files && e.target.files[0];
            e.target.value = '';
            if (!fichero) { return; }
            try {
                const texto = await fichero.text();
                const r = await api('/api/accesibilidad/atajos/importar', { method: 'POST', body: JSON.stringify(texto) });
                if (r.ok) {
                    aplicarEstado(r.cuerpo.estado);
                    const avisos = r.cuerpo.resultado.conflictos.length;
                    mostrar('acc-atajos-estado', tx('importado', r.cuerpo.resultado.esquemas.length, r.cuerpo.resultado.atajosIgnorados, avisos), avisos > 0 ? 'aviso' : 'ok');
                } else {
                    const clave = r.estado === 413 || (r.cuerpo && r.cuerpo.error === 'tamano') ? 'importErrorTamano'
                        : (r.cuerpo && r.cuerpo.error === 'version' ? 'importErrorVersion' : 'importErrorFormato');
                    mostrar('acc-atajos-estado', tx(clave), 'error');
                }
            } catch (error) {
                mostrar('acc-atajos-estado', tx('importErrorFormato'), 'error');
            }
        });
    }

    // ------------------------------------------------------------------ arranque

    async function iniciar() {
        enlazarPreferencias();
        enlazarCaptura();
        enlazarEsquemas();
        try {
            const r = await api('/api/accesibilidad');
            if (r.ok) {
                estado = r.cuerpo;
                pintar();
                el('acc-cargando').hidden = true;
            } else {
                mostrar('acc-mensaje', tx('errorRed'), 'error');
            }
        } catch (error) {
            mostrar('acc-mensaje', tx('errorRed'), 'error');
        }
        await cargarApariencia();
    }

    if (document.readyState === 'loading') { document.addEventListener('DOMContentLoaded', iniciar); } else { iniciar(); }
    return { aplicarEstado: aplicarEstado };
})();
