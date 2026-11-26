'use strict';
// accesibilidad.js: accesibilidad transversal de la app de casa (PRP de plataforma y accesibilidad, Fases 5 y 6).
// - Anuncios para lector de pantalla con limite de frecuencia y resumen (mismas reglas que LimitadorAnuncios.cs).
// - Avisos por voz opcionales con la sintesis del navegador (sin servicios en linea) y alternativa visual.
// - Perfil de bajo consumo (limita fotogramas y consultas, quita animaciones).
// - Atajos de teclado reasignables sobre el catalogo de comandos (el servidor decide el atajo efectivo de cada comando).
// - Ayuda de atajos y paleta de comandos en dialogos nativos (<dialog>: foco atrapado y devuelto al cerrar).
// Los colores no se escriben aqui: viven en accesibilidad.css con tokens de tema. Los textos llegan ya localizados del servidor.
const RaAccesibilidad = (function () {
    const INTERVALO_MINIMO_MS = 1500;
    const MAXIMO_POR_VENTANA = 3;
    const VENTANA_MS = 10000;
    const ESPERA_SEGUNDO_ACORDE_MS = 1500;
    const VISIBLE_AVISO_MS = 6000;

    let configuracion = { estado: null, catalogo: [], textos: {}, indicativo: '', cultura: 'es' };
    let regionCortes = null;
    let regionUrgente = null;
    let contenedorAvisos = null;

    // ------------------------------------------------------------------ utilidades

    function leerConfiguracion() {
        try {
            const nodo = document.getElementById('ra-config-accesibilidad');
            if (nodo && nodo.textContent) {
                const datos = JSON.parse(nodo.textContent);
                if (datos && typeof datos === 'object') { configuracion = Object.assign(configuracion, datos); }
            }
        } catch (error) {
            console.warn('accesibilidad.js: configuracion ilegible, se usan valores por defecto.', error);
        }
        if (!configuracion.estado) {
            configuracion.estado = {
                anuncios: true, avisosVoz: false, voz: { llamada: true, mensaje: true, alertaDx: true, transmision: true },
                bajoConsumo: false, perfil: { fotogramasMaximosGrafico: 30, multiplicadorIntervalos: 1 },
                atajos: { activo: 'defecto', esquemas: ['defecto'], efectivos: {}, conflictos: [] }
            };
        }
    }

    /** Texto localizado con marcadores {0}, {1}... */
    function t(clave, ...argumentos) {
        const plantilla = (configuracion.textos && configuracion.textos[clave]) || clave;
        return plantilla.replace(/\{(\d+)\}/g, (coincidencia, indice) => {
            const valor = argumentos[Number(indice)];
            return valor === undefined || valor === null ? '' : String(valor);
        });
    }

    function estado() { return configuracion.estado; }

    // ------------------------------------------------------------------ limitador (copia de LimitadorAnuncios.cs)

    const limitador = {
        ultimoPorClave: {},
        emisiones: [],
        pendientes: 0,
        ultimoRetenido: null,
        purgar(ahora) {
            while (this.emisiones.length > 0 && ahora - this.emisiones[0] >= VENTANA_MS) { this.emisiones.shift(); }
        },
        solicitar(clave, texto, ahora, urgente) {
            if (urgente) { return { emitir: true, texto: texto }; }
            this.purgar(ahora);
            const ultimo = this.ultimoPorClave[clave];
            const dentroDelIntervalo = ultimo !== undefined && ahora - ultimo < INTERVALO_MINIMO_MS;
            const ventanaLlena = this.emisiones.length >= MAXIMO_POR_VENTANA;
            if (dentroDelIntervalo || ventanaLlena || this.pendientes > 0) {
                this.pendientes++;
                this.ultimoRetenido = texto;
                return { emitir: false, texto: null };
            }
            this.ultimoPorClave[clave] = ahora;
            this.emisiones.push(ahora);
            return { emitir: true, texto: texto };
        },
        vaciar(ahora) {
            if (this.pendientes === 0) { return null; }
            this.purgar(ahora);
            if (this.emisiones.length >= MAXIMO_POR_VENTANA) { return null; }
            const texto = this.pendientes === 1 && this.ultimoRetenido !== null ? this.ultimoRetenido : t('Acc_Anuncio_Resumen', this.pendientes);
            this.pendientes = 0;
            this.ultimoRetenido = null;
            this.emisiones.push(ahora);
            return { emitir: true, texto: texto };
        }
    };

    let temporizadorVaciado = null;

    function escribirEnRegion(region, texto) {
        if (!region) { return; }
        // Vaciar y reescribir en el siguiente turno obliga al lector a repetir un texto igual al anterior.
        region.textContent = '';
        window.setTimeout(() => { region.textContent = texto; }, 60);
    }

    function programarVaciado() {
        if (temporizadorVaciado !== null) { return; }
        temporizadorVaciado = window.setTimeout(() => {
            temporizadorVaciado = null;
            const decision = limitador.vaciar(Date.now());
            if (decision) { escribirEnRegion(regionCortes, decision.texto); }
            if (limitador.pendientes > 0) { programarVaciado(); }
        }, 1000);
    }

    /**
     * Anuncia un texto a los lectores de pantalla.
     * opciones: { clave: origen para el intervalo minimo, urgente: true para errores y transmision (no se limita) }.
     */
    function anunciar(texto, opciones) {
        if (!estado().anuncios || !texto) { return; }
        const o = opciones || {};
        const decision = limitador.solicitar(o.clave || 'general', texto, Date.now(), Boolean(o.urgente));
        if (decision.emitir) {
            escribirEnRegion(o.urgente ? regionUrgente : regionCortes, decision.texto);
        } else {
            programarVaciado();
        }
    }

    // ------------------------------------------------------------------ voz y avisos visuales

    function avisoVisual(texto) {
        if (!contenedorAvisos || !texto) { return; }
        const aviso = document.createElement('div');
        aviso.className = 'ra-aviso-visual';
        aviso.textContent = texto;
        contenedorAvisos.appendChild(aviso);
        window.setTimeout(() => aviso.remove(), VISIBLE_AVISO_MS);
    }

    function vozDisponible() {
        return typeof window.speechSynthesis !== 'undefined' && typeof window.SpeechSynthesisUtterance !== 'undefined';
    }

    /**
     * Aviso por voz de un evento clave. tipo: llamada, mensaje, alertaDx o transmision. Si la voz esta apagada o no existe,
     * queda el aviso visual (y el anuncio al lector si esta activo).
     */
    function hablar(tipo, texto) {
        const e = estado();
        if (!e.avisosVoz || !e.voz || e.voz[tipo] === false || !texto) { return false; }
        if (!vozDisponible()) {
            avisoVisual(texto);
            return false;
        }
        try {
            const frase = new window.SpeechSynthesisUtterance(texto);
            frase.lang = configuracion.cultura || 'es';
            window.speechSynthesis.speak(frase);
            avisoVisual(texto);
            return true;
        } catch (error) {
            avisoVisual(texto);
            return false;
        }
    }

    // ------------------------------------------------------------------ eventos de la aplicacion

    let ultimaConexion = null;

    function estadoConexion(conectado, detalle) {
        if (ultimaConexion === conectado) { return; }
        ultimaConexion = conectado;
        anunciar(conectado ? t('Acc_Estado_Conectado') : t('Acc_Estado_Desconectado', detalle || ''), { clave: 'conexion', urgente: !conectado });
    }

    let ultimaTransmision = null;

    /** Anuncia (urgente) el paso a transmision y la vuelta a recepcion, y lo habla si el usuario lo activo. */
    function estadoTransmision(transmitiendo) {
        if (ultimaTransmision === transmitiendo) { return; }
        const primera = ultimaTransmision === null;
        ultimaTransmision = transmitiendo;
        if (primera && !transmitiendo) { return; }
        const frase = transmitiendo ? t('Acc_Estado_Transmitiendo') : t('Acc_Estado_Recepcion');
        anunciar(frase, { clave: 'tx', urgente: true });
        hablar('transmision', frase);
    }

    function contieneIndicativo(texto, indicativo) {
        if (!indicativo) { return null; }
        const fichas = String(texto).toUpperCase().split(/\s+/);
        const propio = indicativo.toUpperCase();
        // En FT8 y similares "PROPIO OTRO ..." significa que OTRO llama a la estacion.
        if (fichas.length >= 2 && fichas[0] === propio) { return fichas[1]; }
        return null;
    }

    function eventoDecodificacion(mensaje) {
        if (!mensaje) { return; }
        const texto = mensaje.texto || '';
        const llamante = contieneIndicativo(texto, configuracion.indicativo);
        if (llamante) {
            const frase = t('Acc_Voz_Llamada', llamante);
            anunciar(frase, { clave: 'llamada', urgente: true });
            hablar('llamada', frase);
            return;
        }
        if (mensaje.claseNecesidad && mensaje.claseNecesidad !== 'limpiar') {
            const frase = t('Acc_Voz_AlertaDx', texto);
            anunciar(frase, { clave: 'alerta-dx' });
            hablar('alertaDx', frase);
            return;
        }
        anunciar(texto, { clave: 'decodificaciones' });
    }

    // ------------------------------------------------------------------ bajo consumo

    const ultimoFotograma = {};

    function parametros() { return estado().perfil; }

    /** Devuelve false si hay que saltarse este fotograma para respetar la tasa del perfil. */
    function permitirFotograma(clave) {
        const perfil = parametros();
        if (!estado().bajoConsumo || !perfil || !perfil.fotogramasMaximosGrafico) { return true; }
        const ahora = performance.now();
        const minimo = 1000 / perfil.fotogramasMaximosGrafico;
        if (ultimoFotograma[clave] !== undefined && ahora - ultimoFotograma[clave] < minimo) { return false; }
        ultimoFotograma[clave] = ahora;
        return true;
    }

    /** Ajusta un intervalo de consulta periodica al perfil activo. */
    function ajustarIntervalo(milisegundos) {
        const perfil = parametros();
        if (!estado().bajoConsumo || !perfil || !perfil.multiplicadorIntervalos) { return milisegundos; }
        return Math.ceil(milisegundos * perfil.multiplicadorIntervalos);
    }

    function aplicarBajoConsumo() {
        const raiz = document.documentElement;
        if (estado().bajoConsumo) { raiz.setAttribute('data-consumo', 'bajo'); } else { raiz.removeAttribute('data-consumo'); }
    }

    // ------------------------------------------------------------------ equivalente de texto del waterfall

    let ultimoResumen = 0;

    function actualizarResumenEspectro(magnitudes, resolucionHz, frecuenciaMinHz) {
        const destino = document.getElementById('waterfall-resumen-texto');
        if (!destino || !magnitudes || magnitudes.length === 0) { return; }
        const ahora = Date.now();
        if (ahora - ultimoResumen < 5000) { return; }
        ultimoResumen = ahora;
        let indiceMaximo = 0;
        for (let i = 1; i < magnitudes.length; i++) {
            if (magnitudes[i] > magnitudes[indiceMaximo]) { indiceMaximo = i; }
        }
        const minimoKhz = frecuenciaMinHz / 1000;
        const maximoKhz = (frecuenciaMinHz + magnitudes.length * resolucionHz) / 1000;
        const picoKhz = (frecuenciaMinHz + indiceMaximo * resolucionHz) / 1000;
        const plantilla = destino.getAttribute('data-plantilla');
        if (!plantilla) { return; }
        destino.textContent = plantilla
            .replace('{0}', minimoKhz.toFixed(1)).replace('{1}', maximoKhz.toFixed(1))
            .replace('{2}', picoKhz.toFixed(1)).replace('{3}', String(magnitudes[indiceMaximo]));
    }

    // ------------------------------------------------------------------ estado con texto (nunca solo color)

    const ESTADOS = {
        info: { icono: 'i', clave: 'Acc_Estado_Info', urgente: false },
        correcto: { icono: '✓', clave: 'Acc_Estado_Correcto', urgente: false },
        aviso: { icono: '!', clave: 'Acc_Estado_Aviso', urgente: false },
        error: { icono: '×', clave: 'Acc_Estado_Error', urgente: true },
        transmitiendo: { icono: '●', clave: 'Acc_Estado_Transmitiendo', urgente: true }
    };

    /** Texto accesible de un estado: icono, prefijo hablado y mensaje ("Error: sin conexion"). */
    function describirEstado(tipo, mensaje) {
        const d = ESTADOS[tipo] || ESTADOS.info;
        const prefijo = t(d.clave);
        return { icono: d.icono, texto: mensaje ? prefijo + ': ' + mensaje : prefijo, urgente: d.urgente };
    }

    // ------------------------------------------------------------------ foco

    /** Atrapa el foco dentro de un contenedor (para dialogos propios). Devuelve la funcion que lo libera y devuelve el foco. */
    function atraparFoco(contenedor) {
        const anterior = document.activeElement;
        const selector = 'a[href], button:not([disabled]), input:not([disabled]):not([type="hidden"]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])';
        function alPulsar(e) {
            if (e.key !== 'Tab') { return; }
            const items = Array.from(contenedor.querySelectorAll(selector)).filter((x) => x.offsetParent !== null);
            if (items.length === 0) { e.preventDefault(); return; }
            const primero = items[0];
            const ultimo = items[items.length - 1];
            if (e.shiftKey && document.activeElement === primero) { e.preventDefault(); ultimo.focus(); }
            else if (!e.shiftKey && document.activeElement === ultimo) { e.preventDefault(); primero.focus(); }
        }
        contenedor.addEventListener('keydown', alPulsar);
        return function liberar() {
            contenedor.removeEventListener('keydown', alPulsar);
            if (anterior && typeof anterior.focus === 'function') { anterior.focus(); }
        };
    }

    // ------------------------------------------------------------------ atajos de teclado

    const RaAtajos = (function () {
        let unicos = {};
        let secuencias = {};
        let comandosPorId = {};
        let pendiente = null;
        let temporizador = null;

        function esCampoEditable(destino) {
            return Boolean(destino && destino.closest && destino.closest('input, textarea, select, [contenteditable=""], [contenteditable="true"]'));
        }

        function esLetra(tecla) { return tecla.length === 1 && tecla.toLowerCase() !== tecla.toUpperCase(); }

        /** Acorde normalizado de un KeyboardEvent (misma forma que NormalizadorAtajo.cs), o null si es solo un modificador. */
        function acordeDe(e) {
            if (['Control', 'Shift', 'Alt', 'Meta', 'AltGraph', 'CapsLock', 'Dead', 'Unidentified'].includes(e.key)) { return null; }
            if (e.getModifierState && e.getModifierState('AltGraph')) { return null; }
            let tecla = e.key;
            if (e.location === 3 && /^Numpad/.test(e.code || '')) { tecla = e.code; }
            else if (tecla === ' ') { tecla = 'Space'; }
            else if (tecla === 'Esc') { tecla = 'Escape'; }
            else if (tecla.length === 1) { tecla = tecla.toLowerCase(); }
            const partes = [];
            if (e.ctrlKey) { partes.push('Ctrl'); }
            if (e.altKey) { partes.push('Alt'); }
            const simbolo = tecla.length === 1 && !esLetra(tecla);
            if (e.shiftKey && !simbolo) { partes.push('Shift'); }
            if (e.metaKey) { partes.push('Meta'); }
            partes.push(tecla);
            return partes.join('+');
        }

        function ambitoActual() {
            return document.getElementById('btn-halt') ? 'operacion' : 'global';
        }

        function reconstruir() {
            unicos = {};
            secuencias = {};
            comandosPorId = {};
            const efectivos = (estado().atajos && estado().atajos.efectivos) || {};
            const ambito = ambitoActual();
            (configuracion.catalogo || []).forEach((comando) => {
                comandosPorId[comando.id] = comando;
                if (comando.ambito === 'operacion' && ambito !== 'operacion') { return; }
                const atajo = efectivos[comando.id];
                if (!atajo) { return; }
                const acordes = atajo.split(' ');
                if (acordes.length === 1) { unicos[acordes[0]] = comando.id; }
                else if (acordes.length === 2) {
                    if (!secuencias[acordes[0]]) { secuencias[acordes[0]] = {}; }
                    secuencias[acordes[0]][acordes[1]] = comando.id;
                }
            });
        }

        function limpiarPendiente() {
            pendiente = null;
            if (temporizador !== null) { window.clearTimeout(temporizador); temporizador = null; }
        }

        function clicSiExiste(id) {
            const nodo = document.getElementById(id);
            if (nodo && !nodo.disabled) { nodo.click(); return true; }
            return false;
        }

        function ejecutar(id) {
            const comando = comandosPorId[id];
            if (!comando) { return; }
            if (comando.ruta) {
                window.location.href = '/' + configuracion.cultura + '/Operacion/' + comando.ruta;
                return;
            }
            if (id === 'ayuda-atajos') { abrirAyuda(); return; }
            if (id === 'paleta-comandos') { abrirPaleta(); return; }
            if (id === 'cambiar-tema') { cambiarTema(); return; }
            if (id === 'parar-tx') {
                if (clicSiExiste('btn-halt')) { anunciar(t('Acc_Atajo_Parada'), { clave: 'tx', urgente: true }); }
                return;
            }
            const m = /^tx-mensaje-(\d)$/.exec(id);
            if (m) { clicSiExiste('btn-tx' + m[1]); }
        }

        function cambiarTema() {
            const selector = document.getElementById('ra-selector-tema');
            if (!selector || selector.options.length === 0) { return; }
            selector.selectedIndex = (selector.selectedIndex + 1) % selector.options.length;
            selector.dispatchEvent(new Event('change', { bubbles: true }));
            anunciar(t('Acc_Tema_Cambiado', selector.options[selector.selectedIndex].text), { clave: 'tema' });
        }

        function alPulsarTecla(e) {
            if (e.defaultPrevented || e.repeat || document.querySelector('dialog[open]')) { return; }
            const acorde = acordeDe(e);
            if (acorde === null) { return; }

            const editable = esCampoEditable(e.target);
            const conModificador = /^(Ctrl|Alt|Meta)\+/.test(acorde);
            const teclaDeFuncion = /^F\d{1,2}$/.test(acorde);
            // En un campo de texto solo actuan las combinaciones con Ctrl, Alt o Meta, las teclas de funcion y Escape (parar TX); el resto es escritura.
            if (editable && !(conModificador || teclaDeFuncion || acorde === 'Escape')) { return; }

            if (pendiente !== null) {
                const primero = pendiente;
                limpiarPendiente();
                const id = secuencias[primero] && secuencias[primero][acorde];
                if (id) { e.preventDefault(); ejecutar(id); }
                return;
            }

            if (unicos[acorde]) {
                e.preventDefault();
                ejecutar(unicos[acorde]);
                return;
            }

            if (secuencias[acorde]) {
                e.preventDefault();
                pendiente = acorde;
                anunciar(t('Acc_Atajo_Secuencia', acorde), { clave: 'atajo-secuencia' });
                temporizador = window.setTimeout(limpiarPendiente, ESPERA_SEGUNDO_ACORDE_MS);
            }
        }

        function recargar(nuevoEstado) {
            if (nuevoEstado) { configuracion.estado = nuevoEstado; }
            limpiarPendiente();
            reconstruir();
        }

        function iniciar() {
            reconstruir();
            document.addEventListener('keydown', alPulsarTecla);
        }

        return {
            iniciar: iniciar,
            recargar: recargar,
            acordeDe: acordeDe,
            ejecutar: ejecutar,
            activo: function () { return true; },
            catalogo: function () { return configuracion.catalogo || []; },
            efectivos: function () { return (estado().atajos && estado().atajos.efectivos) || {}; }
        };
    })();

    // ------------------------------------------------------------------ dialogos de ayuda y paleta

    function crearDialogo(idTitulo, titulo) {
        const dialogo = document.createElement('dialog');
        dialogo.className = 'ra-dialogo';
        dialogo.setAttribute('aria-labelledby', idTitulo);
        const cabecera = document.createElement('div');
        cabecera.className = 'ra-dialogo-cabecera';
        const h = document.createElement('h2');
        h.id = idTitulo;
        h.textContent = titulo;
        const cerrar = document.createElement('button');
        cerrar.type = 'button';
        cerrar.className = 'btn btn-sm btn-outline-secondary';
        cerrar.textContent = t('Acc_Cerrar');
        cerrar.addEventListener('click', () => dialogo.close());
        cabecera.appendChild(h);
        cabecera.appendChild(cerrar);
        dialogo.appendChild(cabecera);
        dialogo.addEventListener('close', () => dialogo.remove());
        return dialogo;
    }

    function abrirAyuda() {
        if (document.querySelector('dialog[open]')) { return; }
        const dialogo = crearDialogo('ra-ayuda-atajos-titulo', t('Acc_Atajo_Ayuda_Titulo'));
        const tabla = document.createElement('table');
        tabla.className = 'ra-tabla-atajos';
        const cabecera = document.createElement('thead');
        cabecera.innerHTML = '<tr><th scope="col"></th><th scope="col"></th></tr>';
        cabecera.rows[0].cells[0].textContent = t('Acc_Atajo_Col_Accion');
        cabecera.rows[0].cells[1].textContent = t('Acc_Atajo_Col_Atajo');
        tabla.appendChild(cabecera);
        const cuerpo = document.createElement('tbody');
        const efectivos = RaAtajos.efectivos();
        RaAtajos.catalogo().forEach((comando) => {
            const fila = document.createElement('tr');
            const nombre = document.createElement('th');
            nombre.scope = 'row';
            nombre.textContent = comando.nombre;
            const atajo = document.createElement('td');
            const combo = efectivos[comando.id];
            if (combo) {
                const kbd = document.createElement('kbd');
                kbd.textContent = combo;
                atajo.appendChild(kbd);
            } else {
                atajo.textContent = t('Acc_Atajo_Sin');
            }
            fila.appendChild(nombre);
            fila.appendChild(atajo);
            cuerpo.appendChild(fila);
        });
        tabla.appendChild(cuerpo);
        const contenedor = document.createElement('div');
        contenedor.className = 'ra-dialogo-cuerpo';
        contenedor.appendChild(tabla);
        const enlace = document.createElement('a');
        enlace.href = '/' + configuracion.cultura + '/Accesibilidad/Index#atajos';
        enlace.textContent = t('Acc_Atajo_Configurar');
        contenedor.appendChild(enlace);
        dialogo.appendChild(contenedor);
        document.body.appendChild(dialogo);
        dialogo.showModal();
    }

    function abrirPaleta() {
        if (document.querySelector('dialog[open]')) { return; }
        const dialogo = crearDialogo('ra-paleta-titulo', t('Acc_Atajo_Paleta_Titulo'));
        const contenedor = document.createElement('div');
        contenedor.className = 'ra-dialogo-cuerpo';
        const etiqueta = document.createElement('label');
        etiqueta.htmlFor = 'ra-paleta-filtro';
        etiqueta.textContent = t('Acc_Atajo_Paleta_Filtro');
        const filtro = document.createElement('input');
        filtro.type = 'search';
        filtro.id = 'ra-paleta-filtro';
        filtro.className = 'form-control';
        filtro.setAttribute('autocomplete', 'off');
        const lista = document.createElement('ul');
        lista.className = 'ra-paleta-lista';
        lista.setAttribute('role', 'listbox');
        lista.setAttribute('aria-label', t('Acc_Atajo_Paleta_Titulo'));
        const vacia = document.createElement('p');
        vacia.className = 'ra-paleta-vacia';
        vacia.setAttribute('role', 'status');
        contenedor.appendChild(etiqueta);
        contenedor.appendChild(filtro);
        contenedor.appendChild(lista);
        contenedor.appendChild(vacia);
        dialogo.appendChild(contenedor);

        const comandos = RaAtajos.catalogo().filter((c) => c.ambito === 'global' || document.getElementById('btn-halt'));
        let indiceActivo = 0;
        let visibles = [];

        function pintar() {
            const texto = filtro.value.trim().toLowerCase();
            visibles = comandos.filter((c) => c.nombre.toLowerCase().includes(texto));
            indiceActivo = Math.min(indiceActivo, Math.max(visibles.length - 1, 0));
            lista.textContent = '';
            visibles.forEach((comando, i) => {
                const li = document.createElement('li');
                li.id = 'ra-paleta-op-' + i;
                li.setAttribute('role', 'option');
                li.setAttribute('aria-selected', i === indiceActivo ? 'true' : 'false');
                li.className = 'ra-paleta-opcion' + (i === indiceActivo ? ' activa' : '');
                li.textContent = comando.nombre;
                const combo = RaAtajos.efectivos()[comando.id];
                if (combo) {
                    const kbd = document.createElement('kbd');
                    kbd.textContent = combo;
                    li.appendChild(document.createTextNode(' '));
                    li.appendChild(kbd);
                }
                li.addEventListener('click', () => elegir(comando.id));
                lista.appendChild(li);
            });
            filtro.setAttribute('aria-activedescendant', visibles.length > 0 ? 'ra-paleta-op-' + indiceActivo : '');
            vacia.textContent = visibles.length === 0 ? t('Acc_Atajo_Paleta_Vacia') : '';
        }

        function elegir(id) {
            dialogo.close();
            window.setTimeout(() => RaAtajos.ejecutar(id), 0);
        }

        filtro.addEventListener('input', () => { indiceActivo = 0; pintar(); });
        filtro.addEventListener('keydown', (e) => {
            if (e.key === 'ArrowDown' && visibles.length > 0) { e.preventDefault(); indiceActivo = (indiceActivo + 1) % visibles.length; pintar(); }
            else if (e.key === 'ArrowUp' && visibles.length > 0) { e.preventDefault(); indiceActivo = (indiceActivo - 1 + visibles.length) % visibles.length; pintar(); }
            else if (e.key === 'Enter' && visibles.length > 0) { e.preventDefault(); elegir(visibles[indiceActivo].id); }
        });
        pintar();
        document.body.appendChild(dialogo);
        dialogo.showModal();
        filtro.focus();
    }

    // ------------------------------------------------------------------ arranque

    function crearRegiones() {
        regionCortes = document.getElementById('ra-anuncios');
        regionUrgente = document.getElementById('ra-anuncios-urgente');
        contenedorAvisos = document.getElementById('ra-avisos-visuales');
    }

    function mejorarMarcado() {
        // Los iconos del menu son decoracion: el texto ya nombra el enlace.
        document.querySelectorAll('.sidebar .icono').forEach((nodo) => nodo.setAttribute('aria-hidden', 'true'));

        // El enlace de salto lleva el foco al contenido aunque el navegador no lo haga solo.
        const salto = document.querySelector('.ra-salto-contenido');
        const principal = document.getElementById('contenido-principal');
        if (salto && principal) {
            salto.addEventListener('click', () => { window.setTimeout(() => principal.focus(), 0); });
        }

        // Estado expandido del menu lateral para el lector (lo cambia la clase "expandido" del script del diseno).
        const sidebar = document.getElementById('sidebar');
        const botones = [document.getElementById('btn-sidebar-toggle'), document.getElementById('btn-sidebar-movil')].filter(Boolean);
        function sincronizar() {
            const expandido = sidebar.classList.contains('expandido') ? 'true' : 'false';
            botones.forEach((b) => { b.setAttribute('aria-expanded', expandido); b.setAttribute('aria-controls', 'sidebar'); });
        }
        if (sidebar && botones.length > 0) {
            sincronizar();
            new MutationObserver(sincronizar).observe(sidebar, { attributes: true, attributeFilter: ['class'] });
        }
    }

    function iniciar() {
        leerConfiguracion();
        crearRegiones();
        aplicarBajoConsumo();
        mejorarMarcado();
        RaAtajos.iniciar();
    }

    /** Actualiza el estado en caliente (la pantalla de accesibilidad lo llama tras guardar). */
    function actualizarEstado(nuevoEstado) {
        if (!nuevoEstado) { return; }
        configuracion.estado = nuevoEstado;
        aplicarBajoConsumo();
        RaAtajos.recargar(nuevoEstado);
    }

    if (document.readyState === 'loading') { document.addEventListener('DOMContentLoaded', iniciar); } else { iniciar(); }

    window.RaAtajos = RaAtajos;
    return {
        anunciar: anunciar,
        hablar: hablar,
        avisoVisual: avisoVisual,
        vozDisponible: vozDisponible,
        estadoConexion: estadoConexion,
        estadoTransmision: estadoTransmision,
        eventoDecodificacion: eventoDecodificacion,
        actualizarResumenEspectro: actualizarResumenEspectro,
        permitirFotograma: permitirFotograma,
        ajustarIntervalo: ajustarIntervalo,
        parametros: parametros,
        describirEstado: describirEstado,
        atraparFoco: atraparFoco,
        actualizarEstado: actualizarEstado,
        texto: t,
        estado: estado,
        configuracion: function () { return configuracion; }
    };
})();
