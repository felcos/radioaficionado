'use strict';

/**
 * Pantalla del modo demo y de las sesiones (PRP modo-demo-grabacion).
 * Los textos salen del diccionario i18n de la pagina (demo-textos); los colores, de los tokens del tema (--tema-*).
 * Todas las peticiones llevan la cabecera del panel (X-Panel-Rig) que exige la API local.
 */
const Demo = (function () {
    let textos = {};
    let ultimoEstado = null;
    let sesionSeleccionada = null;
    let conexionDecodificaciones = null;
    let temporizador = null;
    let tutorialPaso = 0;

    function el(id) { return document.getElementById(id); }

    function cargarTextos() {
        const nodo = el('demo-textos');
        if (nodo) {
            try { textos = JSON.parse(nodo.textContent || '{}'); } catch (e) { textos = {}; }
        }
    }

    function tiene(clave) { return Object.prototype.hasOwnProperty.call(textos, clave); }

    /** Devuelve el texto de la clave sustituyendo {0}, {1}... por los argumentos. */
    function t(clave) {
        let texto = tiene(clave) ? textos[clave] : clave;
        for (let i = 1; i < arguments.length; i++) {
            texto = texto.split('{' + (i - 1) + '}').join(String(arguments[i]));
        }
        return texto;
    }

    /** Escribe texto como texto (nunca como HTML) para que nada de lo recibido se interprete como codigo. */
    function celda(fila, valor) {
        const td = document.createElement('td');
        td.textContent = valor === null || valor === undefined ? '' : String(valor);
        fila.appendChild(td);
        return td;
    }

    function mensaje(texto, tipo) {
        const caja = el('demo-mensaje');
        if (!caja) { return; }
        caja.textContent = texto;
        caja.className = 'ra-estado demo-mensaje ra-estado--' + (tipo || 'info');
        caja.hidden = !texto;
    }

    function mensajeError(datos, estado) {
        const codigo = datos && datos.codigoMensaje;
        if (codigo && tiene(codigo)) { return t(codigo); }
        return (datos && datos.mensaje) || ('HTTP ' + estado);
    }

    /** Peticion a la API local. Devuelve { ok, estado, datos } y nunca lanza por un error HTTP. */
    async function api(metodo, ruta, cuerpo) {
        const opciones = { method: metodo, headers: { 'X-Panel-Rig': '1' } };
        if (cuerpo !== undefined) {
            opciones.headers['Content-Type'] = 'application/json';
            opciones.body = JSON.stringify(cuerpo);
        }
        try {
            const resp = await fetch('/api/demo/' + ruta, opciones);
            let datos = null;
            if ((resp.headers.get('content-type') || '').indexOf('json') >= 0) { datos = await resp.json(); }
            return { ok: resp.ok, estado: resp.status, datos: datos };
        } catch (e) {
            return { ok: false, estado: 0, datos: { codigoMensaje: 'Demo_error_interno' } };
        }
    }

    async function accion(metodo, ruta, cuerpo, textoOk) {
        const r = await api(metodo, ruta, cuerpo);
        if (r.ok) {
            if (textoOk) { mensaje(t(textoOk), 'ok'); }
        } else {
            mensaje(mensajeError(r.datos, r.estado), 'error');
        }
        await refrescar();
        return r;
    }

    function formatoDuracion(segundos) {
        const s = Math.max(0, Math.round(Number(segundos) || 0));
        const m = Math.floor(s / 60);
        return m + ':' + String(s % 60).padStart(2, '0');
    }

    function formatoTamano(bytes) {
        const n = Number(bytes) || 0;
        if (n >= 1048576) { return (n / 1048576).toFixed(1) + ' MB'; }
        if (n >= 1024) { return Math.round(n / 1024) + ' KB'; }
        return n + ' B';
    }

    // ------------------------------------------------------------------ Estado

    function pintarEstado(datos) {
        ultimoEstado = datos;
        const d = datos.demo;
        const s = datos.sesiones;
        const simulado = d.modo !== 'real';
        el('demo-iniciar').disabled = simulado;
        el('demo-salir').disabled = !simulado;
        el('demo-remota').checked = !!d.demostracionRemota;

        const cuerpo = el('demo-estado');
        cuerpo.textContent = '';
        const modoTexto = d.modo === 'demo' ? t('Demo_Est_Demo') : (d.modo === 'reproduccion' ? t('Demo_Est_Reproduccion') : t('Demo_Est_Real'));
        const filas = [
            [t('Demo_Est_Modo'), (simulado ? '⚠ ' : '') + modoTexto],
            [t('Demo_Est_Periodos'), d.periodosGenerados],
            [t('Demo_Est_Audio'), d.audioDisponible ? t('Demo_Si') : (d.motivoSinAudio === 'audio_sintetico_desactivado' ? t('Demo_SinAudio_desactivado') : t('Demo_SinAudio_ft8lib'))],
            [t('Demo_Est_Contactos'), d.contactosPractica]
        ];
        filas.forEach(function (par) {
            const tr = document.createElement('tr');
            const th = document.createElement('th');
            th.scope = 'row';
            th.textContent = par[0];
            tr.appendChild(th);
            celda(tr, par[1]);
            cuerpo.appendChild(tr);
        });

        if (d.dificultad && simulado && document.activeElement && document.activeElement.id.indexOf('demo-dif-') !== 0) {
            el('demo-dif-estaciones').value = d.dificultad.estacionesPorPeriodo;
            el('demo-dif-snrmin').value = d.dificultad.snrMinimoDb;
            el('demo-dif-snrmax').value = d.dificultad.snrMaximoDb;
            el('demo-dif-desv').value = d.dificultad.probabilidadDesvanecimiento;
            el('demo-dif-deriva').value = d.dificultad.derivaHz;
            el('demo-dif-interf').value = d.dificultad.probabilidadInterferencia;
            el('demo-dif-prop').checked = !!d.dificultad.propagacionSimulada;
        }

        // Grabacion
        el('demo-grab-grabar').disabled = !!s.grabando;
        el('demo-grab-parar').disabled = !s.grabando;
        el('demo-grab-marcador').disabled = !s.grabando;
        el('demo-grab-nota').disabled = !s.grabando;
        el('demo-grab-auto').checked = !!s.autoGrabarContactos;
        el('demo-grab-estado').textContent = s.grabando ? t('Demo_Grab_Grabando', s.eventos) : '';

        // Reproductor
        const rep = el('demo-sec-reproductor');
        rep.hidden = !s.sesionAbierta;
        if (s.sesionAbierta) {
            const estadoTexto = s.reproduciendo && tiene('Demo_Rep_Estado_' + s.reproduciendo) ? t('Demo_Rep_Estado_' + s.reproduciendo) : '';
            el('demo-rep-estado').textContent = t('Demo_Rep_Estado', estadoTexto) + ' — ' + formatoDuracion(s.posicionSegundos) + ' / ' + formatoDuracion(s.duracionSegundos) + ' (' + s.velocidad + 'x)';
            const pos = el('demo-rep-pos');
            pos.max = Math.max(1, Math.round(s.duracionSegundos));
            if (document.activeElement !== pos) { pos.value = Math.round(s.posicionSegundos); }
        }

        // Kiosco
        const k = datos.kiosco;
        el('demo-kiosco-estado').textContent = k.activo ? t('Demo_Kiosco_Estado', k.contactosCompletados, k.escenario || '') : '';
        el('demo-kiosco-pausa').hidden = !(k.activo && k.pausado);
    }

    async function refrescar() {
        const r = await api('GET', 'estado');
        el('demo-cargando').hidden = true;
        if (r.ok) { pintarEstado(r.datos); } else { mensaje(mensajeError(r.datos, r.estado), 'error'); }
        await refrescarContactos();
        await refrescarBiblioteca();
    }

    async function refrescarContactos() {
        const r = await api('GET', 'contactos');
        if (!r.ok) { return; }
        const lista = r.datos || [];
        const cuerpo = el('demo-contactos');
        cuerpo.textContent = '';
        lista.forEach(function (c) {
            const tr = document.createElement('tr');
            celda(tr, c.indicativo);
            celda(tr, c.localizador);
            celda(tr, (c.inicio || '').replace('T', ' ').substring(0, 19));
            celda(tr, c.snrEnviado);
            celda(tr, c.snrRecibido);
            cuerpo.appendChild(tr);
        });
        el('demo-contactos-vacio').hidden = lista.length > 0;
        el('demo-contactos-tabla').hidden = lista.length === 0;
    }

    // ------------------------------------------------------------------ Escenarios

    async function cargarEscenarios() {
        const r = await api('GET', 'escenarios');
        if (!r.ok) { mensaje(mensajeError(r.datos, r.estado), 'error'); return; }
        const sel = el('demo-escenario');
        sel.textContent = '';
        (r.datos || []).forEach(function (e) {
            const op = document.createElement('option');
            op.value = e.id;
            op.textContent = tiene('Demo_Esc_' + e.id) ? t('Demo_Esc_' + e.id) : e.nombre;
            op.setAttribute('data-semilla', e.semilla);
            sel.appendChild(op);
        });
        alCambiarEscenario();
    }

    function alCambiarEscenario() {
        const op = el('demo-escenario').selectedOptions[0];
        if (op) { el('demo-semilla').value = op.getAttribute('data-semilla') || ''; }
    }

    async function iniciar() {
        const semilla = el('demo-semilla').value;
        const cuerpo = {
            escenarioId: el('demo-escenario').value,
            semilla: semilla === '' ? null : Number(semilla),
            indicativo: el('demo-indicativo').value.trim() || null,
            cuadricula: el('demo-cuadricula').value.trim() || null
        };
        const r = await accion('POST', 'iniciar', cuerpo, 'Demo_Iniciada');
        if (r.ok && tutorialPaso > 0) { avanzarTutorial(2); }
    }

    async function salir() {
        await accion('POST', 'salir', {}, 'Demo_Terminada');
    }

    async function aplicarDificultad() {
        const cuerpo = {
            estacionesPorPeriodo: Number(el('demo-dif-estaciones').value),
            snrMinimoDb: Number(el('demo-dif-snrmin').value),
            snrMaximoDb: Number(el('demo-dif-snrmax').value),
            probabilidadDesvanecimiento: Number(el('demo-dif-desv').value),
            derivaHz: Number(el('demo-dif-deriva').value),
            probabilidadInterferencia: Number(el('demo-dif-interf').value),
            propagacionSimulada: el('demo-dif-prop').checked,
            periodoPropagacionSegundos: 600
        };
        await accion('POST', 'dificultad', cuerpo, 'Demo_Dif_Aplicada');
    }

    async function transmitir() {
        const texto = el('demo-tx').value.trim();
        if (!texto) { return; }
        const r = await api('POST', 'transmitir', { mensaje: texto });
        if (!r.ok) { mensaje(mensajeError(r.datos, r.estado), 'error'); return; }
        if (r.datos.respondera) {
            mensaje(r.datos.contactoCompletado ? t('Demo_Practica_Completado', r.datos.estacion) : t('Demo_Practica_Contestara', r.datos.estacion, r.datos.mensaje || ''), 'ok');
        } else {
            mensaje(t('Demo_Practica_NadieContesta'), 'info');
        }
        if (tutorialPaso === 4) { avanzarTutorial(5); }
        await refrescar();
    }

    // ------------------------------------------------------------------ Actividad de la banda (SignalR /hubs/decodificaciones)

    function iniciarActividad() {
        if (typeof signalR === 'undefined') { return; }
        conexionDecodificaciones = new signalR.HubConnectionBuilder().withUrl('/hubs/decodificaciones').withAutomaticReconnect().build();
        conexionDecodificaciones.on('RecibirMensaje', function (m) {
            const cuerpo = el('demo-actividad');
            const tr = document.createElement('tr');
            celda(tr, (m.marcaDeTiempo || '').substring(11, 19));
            celda(tr, m.snr);
            celda(tr, m.frecuenciaAudioHz);
            celda(tr, m.texto);
            cuerpo.insertBefore(tr, cuerpo.firstChild);
            while (cuerpo.children.length > 40) { cuerpo.removeChild(cuerpo.lastChild); }
            el('demo-actividad-vacia').hidden = true;
            if (!el('demo-sec-reproductor').hidden) {
                // Subtitulos de la sesion en reproduccion (accesibilidad): cada decodificacion como texto.
                const li = document.createElement('li');
                li.textContent = (m.marcaDeTiempo || '').substring(11, 19) + ' ' + m.texto;
                const lista = el('demo-subtitulos');
                lista.insertBefore(li, lista.firstChild);
                while (lista.children.length > 60) { lista.removeChild(lista.lastChild); }
            }
        });
        conexionDecodificaciones.start().catch(function () { /* sin hub: la pantalla sigue funcionando sin la lista en vivo */ });
    }

    // ------------------------------------------------------------------ Grabacion y biblioteca

    async function grabar() {
        const etiquetas = el('demo-grab-etiquetas').value.split(',').map(function (x) { return x.trim(); }).filter(Boolean);
        await accion('POST', 'sesiones/grabar', {
            nombre: el('demo-grab-nombre').value.trim() || null,
            etiquetas: etiquetas,
            notas: el('demo-grab-notas').value.trim() || null,
            indicativo: el('demo-indicativo').value.trim() || null,
            cuadricula: el('demo-cuadricula').value.trim() || null
        }, 'Demo_Grab_Iniciada');
    }

    async function parar() {
        const r = await api('POST', 'sesiones/parar');
        if (r.ok) { mensaje(t('Demo_Grab_Parada', r.datos.archivo), 'ok'); } else { mensaje(mensajeError(r.datos, r.estado), 'error'); }
        await refrescar();
    }

    async function anotar(tipo) {
        const texto = el('demo-grab-texto').value.trim() || (tipo === 'marcador' ? t('Demo_Grab_Marcador') : '');
        if (!texto) { return; }
        await accion('POST', 'sesiones/' + tipo, { mensaje: texto });
    }

    async function refrescarBiblioteca() {
        const q = el('demo-bib-buscar').value.trim();
        const r = await api('GET', 'sesiones' + (q ? '?q=' + encodeURIComponent(q) : ''));
        if (!r.ok) { return; }
        const lista = r.datos.sesiones || [];
        const cuerpo = el('demo-bib');
        cuerpo.textContent = '';
        lista.forEach(function (s) {
            const tr = document.createElement('tr');
            celda(tr, s.nombre + (s.estado === 'sin_cerrar' ? ' (' + t('Demo_Bib_SinCerrar') + ')' : ''));
            celda(tr, (s.inicioUtc || '').replace('T', ' ').substring(0, 19));
            celda(tr, formatoDuracion(s.duracionSegundos));
            celda(tr, tiene('Demo_Origen_' + s.origen) ? t('Demo_Origen_' + s.origen) : s.origen);
            celda(tr, formatoTamano(s.tamanoBytes));
            const acciones = document.createElement('td');
            const botones = s.estado === 'sin_cerrar'
                ? [['Demo_Bib_Recuperar', function () { recuperar(s.id); }]]
                : [['Demo_Bib_Reproducir', function () { abrir(s.id); }], ['Demo_Exp_Descargar', function () { exportar(s.id); }]];
            botones.push(['Demo_Bib_Borrar', function () { borrar(s); }]);
            botones.forEach(function (b) {
                const boton = document.createElement('button');
                boton.type = 'button';
                boton.className = 'btn btn-sm btn-outline-light';
                boton.textContent = t(b[0]);
                boton.addEventListener('click', b[1]);
                acciones.appendChild(boton);
                acciones.appendChild(document.createTextNode(' '));
            });
            tr.appendChild(acciones);
            cuerpo.appendChild(tr);
        });
        el('demo-bib-vacia').hidden = lista.length > 0;
        el('demo-bib-tabla').hidden = lista.length === 0;
        const cuota = r.datos.cuotaBytes > 0 ? formatoTamano(r.datos.cuotaBytes) : t('Demo_Bib_SinCuota');
        el('demo-bib-cuota').textContent = t('Demo_Bib_Cuota', formatoTamano(r.datos.usadoBytes), cuota) + (r.datos.cuotaSuperada ? ' ⚠ ' + t('Demo_Bib_CuotaSuperada') : '');
    }

    async function abrir(id) {
        sesionSeleccionada = id;
        const r = await api('POST', 'sesiones/' + id + '/abrir');
        if (!r.ok) { mensaje(mensajeError(r.datos, r.estado), 'error'); return; }
        const avisos = (r.datos.avisos || []).map(function (a) { return tiene(a) ? t(a) : a; }).join(' ');
        mensaje(t('Demo_Rep_Abierta', r.datos.nombre || '') + (avisos ? ' ' + t('Demo_Bib_Avisos', avisos) : ''), 'ok');
        await refrescar();
    }

    async function recuperar(id) {
        await accion('POST', 'sesiones/' + id + '/recuperar', {}, 'Demo_Bib_Recuperada');
    }

    async function borrar(s) {
        // Nada se borra sin confirmar: primero lo confirma la persona y luego el servidor exige confirmar=true.
        if (!window.confirm(t('Demo_Bib_ConfirmarBorrar', s.nombre))) { return; }
        await accion('DELETE', 'sesiones/' + s.id + '?confirmar=true', undefined, 'Demo_Bib_Borrada');
    }

    async function exportar(id) {
        const formato = el('demo-exp-formato').value;
        const anon = el('demo-exp-anon').checked || formato === 'soporte';
        const audio = el('demo-exp-audio').checked && formato !== 'soporte';
        const acepto = el('demo-exp-acepto').checked;
        const indicativo = el('demo-indicativo').value.trim();
        const url = '/api/demo/sesiones/' + id + '/exportar?formato=' + encodeURIComponent(formato) + '&anonimizar=' + anon + '&audio=' + audio + '&aceptoAvisoAudio=' + acepto + (indicativo ? '&indicativo=' + encodeURIComponent(indicativo) : '');
        try {
            const resp = await fetch(url, { headers: { 'X-Panel-Rig': '1' } });
            if (!resp.ok) {
                let datos = null;
                try { datos = await resp.json(); } catch (e) { datos = null; }
                mensaje(mensajeError(datos, resp.status), 'error');
                return;
            }
            const blob = await resp.blob();
            const disposicion = resp.headers.get('content-disposition') || '';
            const coincidencia = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(disposicion);
            const enlace = document.createElement('a');
            enlace.href = URL.createObjectURL(blob);
            enlace.download = coincidencia ? decodeURIComponent(coincidencia[1]) : 'sesion';
            document.body.appendChild(enlace);
            enlace.click();
            document.body.removeChild(enlace);
            URL.revokeObjectURL(enlace.href);
        } catch (e) {
            mensaje(t('Demo_error_interno'), 'error');
        }
    }

    async function importar() {
        const entrada = el('demo-bib-importar');
        if (!entrada.files || entrada.files.length === 0) { return; }
        const datos = new FormData();
        datos.append('archivo', entrada.files[0]);
        try {
            const resp = await fetch('/api/demo/sesiones/importar', { method: 'POST', headers: { 'X-Panel-Rig': '1' }, body: datos });
            let cuerpo = null;
            try { cuerpo = await resp.json(); } catch (e) { cuerpo = null; }
            if (resp.ok) { mensaje(t('Demo_Bib_Importada'), 'ok'); } else { mensaje(mensajeError(cuerpo, resp.status), 'error'); }
        } catch (e) {
            mensaje(t('Demo_error_interno'), 'error');
        }
        entrada.value = '';
        await refrescar();
    }

    // ------------------------------------------------------------------ Reproductor

    async function reproduccion(accionNombre, valor, hasta) {
        const r = await api('POST', 'reproduccion', { accion: accionNombre, valor: valor, hasta: hasta });
        if (!r.ok) { mensaje(mensajeError(r.datos, r.estado), 'error'); }
        else if (r.datos && r.datos.marcadores) { /* los subtitulos llegan por los eventos de reproduccion */ }
        await refrescar();
    }

    // ------------------------------------------------------------------ Kiosco

    async function kioscoIniciar() {
        await accion('POST', 'kiosco/iniciar', { clave: el('demo-kiosco-clave').value || null }, 'Demo_Kiosco_Iniciado');
        el('demo-kiosco-clave').value = '';
    }

    async function kioscoSalir() {
        const r = await accion('POST', 'kiosco/salir', { clave: el('demo-kiosco-clave-salir').value || null });
        if (r.ok) { el('demo-kiosco-clave-salir').value = ''; }
    }

    // ------------------------------------------------------------------ Tutorial

    const PASOS = [
        { destino: 'demo-escenario', clave: 'Demo_Tut_1' },
        { destino: 'demo-iniciar', clave: 'Demo_Tut_2' },
        { destino: 'demo-sec-actividad', clave: 'Demo_Tut_3' },
        { destino: 'demo-tx', clave: 'Demo_Tut_4' },
        { destino: 'demo-tx', clave: 'Demo_Tut_5' },
        { destino: 'demo-tx', clave: 'Demo_Tut_6' }
    ];

    function quitarResaltado() {
        document.querySelectorAll('.demo-resaltado').forEach(function (n) { n.classList.remove('demo-resaltado'); });
    }

    function avanzarTutorial(paso) {
        quitarResaltado();
        const caja = el('demo-tut-caja');
        if (paso < 1 || paso > PASOS.length) {
            tutorialPaso = 0;
            if (paso > PASOS.length) {
                caja.hidden = false;
                el('demo-tut-paso').textContent = t('Demo_Tut_Fin_Titulo');
                el('demo-tut-texto').textContent = t('Demo_Tut_Fin_Texto');
                el('demo-tut-por').textContent = '';
                el('demo-tut-siguiente').hidden = true;
            } else {
                caja.hidden = true;
            }
            return;
        }
        tutorialPaso = paso;
        const p = PASOS[paso - 1];
        caja.hidden = false;
        el('demo-tut-siguiente').hidden = false;
        el('demo-tut-paso').textContent = t('Demo_Tut_Paso', paso, PASOS.length);
        el('demo-tut-texto').textContent = t(p.clave);
        el('demo-tut-por').textContent = t(p.clave + '_Por');
        const destino = el(p.destino);
        if (destino) {
            destino.classList.add('demo-resaltado');
            if (typeof destino.scrollIntoView === 'function') { destino.scrollIntoView({ block: 'center' }); }
        }
        if (paso === 4 && !el('demo-tx').value) {
            const ind = (el('demo-indicativo').value.trim() || (ultimoEstado && ultimoEstado.demo && ultimoEstado.demo.indicativo) || 'N0CALL').toUpperCase();
            el('demo-tx').value = 'CQ ' + ind + ' ' + (el('demo-cuadricula').value.trim().toUpperCase() || 'AA00');
        }
    }

    // ------------------------------------------------------------------ Arranque

    function enlazar(id, evento, funcion) {
        const nodo = el(id);
        if (nodo) { nodo.addEventListener(evento, funcion); }
    }

    function iniciarPagina() {
        cargarTextos();
        enlazar('demo-escenario', 'change', alCambiarEscenario);
        enlazar('demo-iniciar', 'click', iniciar);
        enlazar('demo-salir', 'click', salir);
        enlazar('demo-dif-aplicar', 'click', aplicarDificultad);
        enlazar('demo-fallo-aplicar', 'click', function () { accion('POST', 'fallo', { fallo: el('demo-fallo').value }, 'Demo_Fallo_Aplicado'); });
        enlazar('demo-remota', 'change', function () { accion('POST', 'remota', { activa: el('demo-remota').checked }); });
        enlazar('demo-tx-enviar', 'click', transmitir);
        enlazar('demo-tx', 'keydown', function (e) { if (e.key === 'Enter') { transmitir(); } });
        enlazar('demo-contactos-adif', 'click', function (e) {
            e.preventDefault();
            window.location.href = '/api/demo/contactos/adif';
        });
        enlazar('demo-grab-grabar', 'click', grabar);
        enlazar('demo-grab-parar', 'click', parar);
        enlazar('demo-grab-marcador', 'click', function () { anotar('marcador'); });
        enlazar('demo-grab-nota', 'click', function () { anotar('nota'); });
        enlazar('demo-grab-minuto', 'click', function () { accion('POST', 'sesiones/ultimo-minuto', {}, 'Demo_Grab_Iniciada'); });
        enlazar('demo-grab-auto', 'change', function () { accion('POST', 'sesiones/auto-contactos', { activa: el('demo-grab-auto').checked }); });
        enlazar('demo-bib-buscar', 'input', refrescarBiblioteca);
        enlazar('demo-bib-importar', 'change', importar);
        enlazar('demo-rep-reproducir', 'click', function () { reproduccion('reproducir'); });
        enlazar('demo-rep-pausar', 'click', function () { reproduccion('pausar'); });
        enlazar('demo-rep-reanudar', 'click', function () { reproduccion('reanudar'); });
        enlazar('demo-rep-detener', 'click', function () { reproduccion('detener'); });
        enlazar('demo-rep-cerrar', 'click', function () { reproduccion('cerrar'); });
        enlazar('demo-rep-velocidad', 'change', function () { reproduccion('velocidad', Number(el('demo-rep-velocidad').value)); });
        enlazar('demo-rep-saltar', 'click', function () { reproduccion('saltar', Number(el('demo-rep-pos').value)); });
        enlazar('demo-rep-marcador', 'click', function () { reproduccion('marcador'); });
        enlazar('demo-rep-periodo', 'click', function () { reproduccion('periodo'); });
        enlazar('demo-rep-bucle', 'click', function () { reproduccion('bucle', Number(el('demo-rep-desde').value), Number(el('demo-rep-hasta').value)); });
        enlazar('demo-kiosco-iniciar', 'click', kioscoIniciar);
        enlazar('demo-kiosco-continuar', 'click', function () { accion('POST', 'kiosco/continuar', {}); });
        enlazar('demo-kiosco-salir', 'click', kioscoSalir);
        enlazar('demo-tut-iniciar', 'click', function () { avanzarTutorial(1); });
        enlazar('demo-tut-siguiente', 'click', function () { avanzarTutorial(tutorialPaso + 1); });
        enlazar('demo-tut-cerrar', 'click', function () { avanzarTutorial(0); });

        // Atajos de teclado (con Alt): G grabar o parar, M marcador, P pausar o reanudar, J siguiente marcador, L ultimo minuto.
        document.addEventListener('keydown', function (e) {
            if (!e.altKey || e.ctrlKey || e.metaKey) { return; }
            const mapa = { g: function () { (ultimoEstado && ultimoEstado.sesiones.grabando) ? parar() : grabar(); }, m: function () { anotar('marcador'); }, p: function () { reproduccion(ultimoEstado && ultimoEstado.sesiones.reproduciendo === 'pausado' ? 'reanudar' : 'pausar'); }, j: function () { reproduccion('marcador'); }, l: function () { accion('POST', 'sesiones/ultimo-minuto', {}); } };
            const accionTecla = mapa[e.key.toLowerCase()];
            if (accionTecla) { e.preventDefault(); accionTecla(); }
        });

        cargarEscenarios().then(refrescar);
        iniciarActividad();
        temporizador = window.setInterval(refrescar, 3000);
    }

    if (document.readyState === 'loading') { document.addEventListener('DOMContentLoaded', iniciarPagina); } else { iniciarPagina(); }
    return { t: t };
})();
