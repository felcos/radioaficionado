'use strict';

/**
 * Pantalla de interoperabilidad: estado y diagnostico de UDP, monitor en vivo, ajustes, grabar y reproducir,
 * N1MM+, Wavelog, ADIF, carpeta vigilada y tabla de prefijos. Las credenciales nunca se muestran: solo se informa
 * de si existen.
 */
const Interop = (function () {
    let monitorPausado = false;
    const lineasMonitor = [];

    function el(id) { return document.getElementById(id); }
    function valor(id) { return el(id).value; }
    function marcado(id) { return el(id).checked; }
    function entero(id, defecto) {
        const n = parseInt(valor(id), 10);
        return Number.isFinite(n) ? n : defecto;
    }

    function mensaje(texto, tipo) { IntComun.mostrarMensaje('int-mensaje', texto, tipo || 'info'); }

    function resultado(r, textoOk) {
        if (r.ok) { mensaje(textoOk, 'correcto'); return true; }
        mensaje(IntComun.t('Int_Error', IntComun.mensajeDe(r)), 'error');
        return false;
    }

    // ------------------------------------------------------------ Estado y monitor

    function filaDiagnostico(d) {
        return '<li><span class="ra-estado ra-estado--' + (d.estado === 'correcto' ? 'correcto' : d.estado === 'error' ? 'error' : d.estado === 'aviso' ? 'aviso' : 'info') + '">' +
            IntComun.escapar(d.componente) + ': ' + IntComun.escapar(IntComun.t('Int_Estado_' + d.estado)) + '</span> ' +
            IntComun.escapar(d.causa) +
            (d.accion ? '<span class="int-diag-accion">' + IntComun.escapar(IntComun.t('Int_I_Accion')) + ': ' + IntComun.escapar(d.accion) + '</span>' : '') + '</li>';
    }

    function pintarEstado(datos) {
        const diag = datos.diagnosticos || [];
        el('int-diagnosticos').innerHTML = diag.length ? diag.map(filaDiagnostico).join('') : '<li>' + IntComun.escapar(IntComun.t('Int_I_Estado_Vacio')) + '</li>';
        const e = datos.estadisticas;
        const contadores = [
            ['Int_I_Est_Recibidos', e.recibidos], ['Int_I_Est_Procesados', e.procesados], ['Int_I_Est_Emitidos', e.emitidos],
            ['Int_I_Est_Tamano', e.descartadosTamano], ['Int_I_Est_Frecuencia', e.descartadosFrecuencia], ['Int_I_Est_Malformados', e.descartadosMalformados],
            ['Int_I_Est_Desconocidos', e.tiposDesconocidos], ['Int_I_Est_Rechazadas', e.ordenesRechazadas]
        ];
        el('int-contadores').innerHTML = contadores.map(function (c) {
            return '<span class="int-contador">' + IntComun.escapar(IntComun.t(c[0])) + ': <strong>' + IntComun.escapar(c[1]) + '</strong></span>';
        }).join('');
        const clientes = datos.clientes || [];
        el('int-clientes').innerHTML = clientes.length
            ? clientes.map(function (c) {
                return '<li><strong>' + IntComun.escapar(c.id) + '</strong> ' + IntComun.escapar(c.remoto) + ' v' + IntComun.escapar(c.version) + ' — ' +
                    IntComun.escapar(c.modo) + ' ' + IntComun.escapar(c.frecuenciaDialHz) + ' Hz ' + IntComun.escapar(c.indicativoPropio) + ' ' + IntComun.escapar(c.localizadorPropio) + '</li>';
            }).join('')
            : '<li>' + IntComun.escapar(IntComun.t('Int_I_SinClientes')) + '</li>';
    }

    function pintarUdp(a) {
        el('udp-emisor').checked = a.emisorActivo;
        el('udp-destinos').value = (a.destinos || []).join('\n');
        el('udp-multicast').checked = a.multicastActivo;
        el('udp-grupo').value = a.grupoMulticast;
        el('udp-esquema').value = String(a.esquemaMaximo);
        el('udp-ordenes-locales').checked = a.permitirOrdenesTransmisionLocales;
        el('udp-ordenes-red').checked = a.permitirOrdenesTransmisionDesdeRed;
        el('udp-demo').checked = a.permitirEmisionDeDemo;
        el('udp-receptor').checked = a.receptorActivo;
        el('udp-puerto').value = a.puertoReceptor;
        el('udp-red').checked = a.escucharEnRed;
        el('udp-receptor-multicast').checked = a.receptorMulticast;
        el('udp-limite').value = a.maxDatagramasPorSegundo;
        el('udp-bytes').value = a.maxBytesDatagrama;
        el('udp-tolerancia').value = a.toleranciaDuplicadoMin;
        el('udp-guardar-contactos').checked = a.guardarContactosRecibidos;
        el('udp-aviso-red').hidden = !a.escucharEnRed;
    }

    function cuerpoUdp() {
        return {
            emisorActivo: marcado('udp-emisor'),
            destinos: valor('udp-destinos').split(/\r?\n/).map(function (s) { return s.trim(); }).filter(Boolean),
            multicastActivo: marcado('udp-multicast'),
            grupoMulticast: valor('udp-grupo').trim(),
            idAplicacion: 'RadioAficionado',
            esquemaMaximo: entero('udp-esquema', 3),
            permitirOrdenesTransmisionLocales: marcado('udp-ordenes-locales'),
            permitirOrdenesTransmisionDesdeRed: marcado('udp-ordenes-red'),
            permitirEmisionDeDemo: marcado('udp-demo'),
            receptorActivo: marcado('udp-receptor'),
            puertoReceptor: entero('udp-puerto', 2237),
            escucharEnRed: marcado('udp-red'),
            receptorMulticast: marcado('udp-receptor-multicast'),
            maxDatagramasPorSegundo: entero('udp-limite', 100),
            maxBytesDatagrama: entero('udp-bytes', 2048),
            toleranciaDuplicadoMin: entero('udp-tolerancia', 5),
            guardarContactosRecibidos: marcado('udp-guardar-contactos')
        };
    }

    function lineaMonitor(e) {
        const hora = new Date(e.hora).toLocaleTimeString([], { hour12: false });
        return '<div class="int-monitor-linea"><span>' + IntComun.escapar(hora) + '</span><span class="int-monitor-dir int-monitor-dir--' + IntComun.escapar(e.direccion) + '">' + IntComun.escapar(e.direccion) + '</span><span>' +
            IntComun.escapar(e.tipo) + '</span><span>' + IntComun.escapar(e.remoto) + '</span><span>' + IntComun.escapar(e.bytes) + ' B</span><span>' + IntComun.escapar(e.resumen) + '</span></div>';
    }

    function pintarMonitor() {
        const cont = el('int-monitor');
        el('int-monitor-vacio').hidden = lineasMonitor.length !== 0;
        cont.hidden = lineasMonitor.length === 0;
        cont.innerHTML = lineasMonitor.map(lineaMonitor).join('');
        cont.scrollTop = cont.scrollHeight;
    }

    function agregarLinea(e) {
        if (monitorPausado) { return; }
        lineasMonitor.push(e);
        while (lineasMonitor.length > 300) { lineasMonitor.shift(); }
        pintarMonitor();
    }

    function cargarEstado(conAjustes) {
        return IntComun.pedir('/api/interop/udp/estado').then(function (r) {
            if (!r.ok) { return r; }
            pintarEstado(r.datos);
            // Los campos del formulario solo se rellenan al cargar y tras guardar: nunca mientras se edita.
            if (conAjustes) { pintarUdp(r.datos.ajustes); }
            return r;
        });
    }

    function cargarMonitor() {
        return IntComun.pedir('/api/interop/udp/monitor?max=300').then(function (r) {
            if (!r.ok) { return; }
            lineasMonitor.length = 0;
            r.datos.forEach(function (e) { lineasMonitor.push(e); });
            pintarMonitor();
        });
    }

    function probarUdp() {
        IntComun.pedir('/api/interop/udp/probar', 'POST').then(function (r) {
            el('int-probar-resultado').hidden = false;
            el('int-probar-lista').innerHTML = r.ok ? r.datos.map(filaDiagnostico).join('') : '<li>' + IntComun.escapar(IntComun.mensajeDe(r)) + '</li>';
        });
    }

    // ------------------------------------------------------------ Roster y mapa

    function cargarRoster() {
        return IntComun.pedir('/api/roster/ajustes').then(function (r) {
            if (!r.ok) { return; }
            const ro = r.datos.roster;
            const ma = r.datos.mapa;
            el('ros-caducidad').value = ro.caducidadMin;
            el('ros-alertas').checked = ro.alertas.activas;
            el('ros-sonido').checked = ro.alertas.sonido;
            el('ros-maximo').value = ro.alertas.maximoPorMinuto;
            el('ros-repeticion').value = ro.alertas.repeticionMin;
            document.querySelectorAll('[data-ros-categoria]').forEach(function (c) {
                c.checked = ro.alertas.categorias.indexOf(c.getAttribute('data-ros-categoria')) !== -1;
            });
            el('map-edad').value = ma.edadMaxMin;
            el('map-color').value = ma.colorPor;
            el('map-trayectos').checked = ma.mostrarTrayectos;
            el('map-gris').checked = ma.mostrarLineaGris;
            el('map-teselas').checked = ma.teselasEnLinea;
        });
    }

    function guardarRoster() {
        const categorias = [];
        document.querySelectorAll('[data-ros-categoria]').forEach(function (c) { if (c.checked) { categorias.push(c.getAttribute('data-ros-categoria')); } });
        IntComun.pedir('/api/roster/ajustes', 'PUT', {
            roster: {
                caducidadMin: entero('ros-caducidad', 15),
                presets: [],
                alertas: { activas: marcado('ros-alertas'), sonido: marcado('ros-sonido'), categorias: categorias, maximoPorMinuto: entero('ros-maximo', 6), repeticionMin: entero('ros-repeticion', 10) }
            },
            mapa: {
                edadMaxMin: entero('map-edad', 30), colorPor: valor('map-color'), mostrarTrayectos: marcado('map-trayectos'),
                mostrarLineaGris: marcado('map-gris'), teselasEnLinea: marcado('map-teselas')
            }
        }).then(function (r) { resultado(r, IntComun.t('Int_Guardado')); });
    }

    // ------------------------------------------------------------ Grabar y reproducir

    function cargarGrabaciones() {
        return IntComun.pedir('/api/interop/udp/grabaciones').then(function (r) {
            if (!r.ok) { return; }
            const d = r.datos;
            el('grab-estado').textContent = d.grabando ? IntComun.t('Int_I_Grab_Grabando', d.actual, d.registros) : (d.reproduciendo ? IntComun.t('Int_I_Grab_Reproduciendo') : '');
            el('grab-vacio').hidden = d.ficheros.length !== 0;
            el('grab-fichero').innerHTML = d.ficheros.map(function (f) {
                return '<option value="' + IntComun.escapar(f.nombre) + '">' + IntComun.escapar(f.nombre) + ' (' + Math.round(f.bytes / 1024) + ' KB)</option>';
            }).join('');
        });
    }

    // ------------------------------------------------------------ N1MM+

    function cargarN1mm() {
        return IntComun.pedir('/api/interop/n1mm/ajustes').then(function (r) {
            if (!r.ok) { return; }
            const a = r.datos;
            el('n1-emision').checked = a.emisionActiva;
            el('n1-destino').value = a.destinoEmision;
            el('n1-recepcion').checked = a.recepcionActiva;
            el('n1-puerto').value = a.puertoRecepcion;
            el('n1-red').checked = a.escucharEnRed;
        });
    }

    function guardarN1mm() {
        IntComun.pedir('/api/interop/n1mm/ajustes', 'PUT', {
            emisionActiva: marcado('n1-emision'), destinoEmision: valor('n1-destino').trim(), recepcionActiva: marcado('n1-recepcion'),
            puertoRecepcion: entero('n1-puerto', 12060), escucharEnRed: marcado('n1-red'), maxDatagramasPorSegundo: 100, maxBytes: 16384
        }).then(function (r) { resultado(r, IntComun.t('Int_Guardado')); });
    }

    // ------------------------------------------------------------ Wavelog

    function cargarWavelog(soloContadores) {
        return IntComun.pedir('/api/interop/wavelog/estado').then(function (r) {
            if (!r.ok) { return; }
            const e = r.datos.estado;
            const a = r.datos.ajustes;
            if (!soloContadores) {
                el('wl-activo').checked = a.activo;
                el('wl-auto').checked = a.modoAutomatico;
                el('wl-perfil').value = a.perfilEstacion;
                el('wl-lote').value = a.tamanoLote;
                if (e.direccion && !el('wl-url').value) { el('wl-url').value = e.direccion; }
            }
            el('wl-cred-estado').textContent = e.configurado ? IntComun.t('Int_I_Wl_ClaveGuardada') : IntComun.t('Int_I_Wl_SinConfigurar');
            const cont = [['Int_I_Wl_Pendientes', e.pendientes], ['Int_I_Wl_Enviados', e.enviados], ['Int_I_Wl_Duplicados', e.duplicados], ['Int_I_Wl_Rechazados', e.rechazados]];
            el('wl-contadores').innerHTML = cont.map(function (c) {
                return '<span class="int-contador">' + IntComun.escapar(IntComun.t(c[0])) + ': <strong>' + IntComun.escapar(c[1]) + '</strong></span>';
            }).join('') + (r.datos.subiendo || e.enCurso ? ' <span class="ra-estado ra-estado--info">' + IntComun.escapar(IntComun.t('Int_I_Wl_EnCurso')) + '</span>' : '') +
                (e.pausadoHasta ? ' <span class="ra-estado ra-estado--aviso">' + IntComun.escapar(IntComun.t('Int_I_Wl_Pausado', new Date(e.pausadoHasta).toLocaleTimeString([], { hour12: false }))) + '</span>' : '');
            el('wl-ultimo').textContent = e.ultimoResumen ? IntComun.t('Int_I_Wl_Ultimo') + ': ' + e.ultimoResumen : '';
        });
    }

    function guardarWavelog() {
        IntComun.pedir('/api/interop/wavelog/ajustes', 'PUT', {
            activo: marcado('wl-activo'), modoAutomatico: marcado('wl-auto'), perfilEstacion: valor('wl-perfil').trim(),
            tamanoLote: entero('wl-lote', 100), esperaInicialSeg: 30, esperaMaximaSeg: 900, maximoIntentos: 8
        }).then(function (r) { resultado(r, IntComun.t('Int_Guardado')); cargarWavelog(false); });
    }

    function guardarCredenciales() {
        IntComun.pedir('/api/interop/wavelog/credenciales', 'PUT', { url: valor('wl-url').trim(), clave: valor('wl-clave') }).then(function (r) {
            el('wl-clave').value = '';
            resultado(r, IntComun.t('Int_I_Wl_Credenciales'));
            cargarWavelog();
        });
    }

    function eliminarCredenciales() {
        IntComun.pedir('/api/interop/wavelog/credenciales', 'DELETE').then(function (r) {
            el('wl-url').value = '';
            resultado(r, IntComun.t('Int_I_Wl_Eliminadas'));
            cargarWavelog();
        });
    }

    function subirWavelog(conRango) {
        const cuerpo = { desde: null, hasta: null, forzar: false };
        if (conRango) { cuerpo.desde = valor('wl-desde'); cuerpo.hasta = valor('wl-hasta'); cuerpo.forzar = marcado('wl-forzar'); }
        IntComun.pedir('/api/interop/wavelog/subir', 'POST', cuerpo).then(function (r) {
            resultado(r, IntComun.t('Int_I_Wl_Iniciada'));
            window.setTimeout(function () { cargarWavelog(true); }, 1500);
        });
    }

    // ------------------------------------------------------------ ADIF y prefijos

    function cargarAdif() {
        return IntComun.pedir('/api/interop/adif/ajustes').then(function (r) {
            if (!r.ok) { return; }
            const a = r.datos.ajustes;
            el('adif-perfil').value = a.perfil;
            el('adif-carpeta').value = a.carpetaVigilada;
            el('adif-vigilancia').checked = a.vigilanciaActiva;
            el('adif-tolerancia').value = a.toleranciaDuplicadoMin;
            el('adif-version').textContent = IntComun.t('Int_I_Adif_Version', r.datos.versionAdif);
            const res = r.datos.resumenes || [];
            el('adif-carpeta-resumenes').innerHTML = res.length
                ? res.map(function (x) {
                    return '<li><strong>' + IntComun.escapar(x.fichero) + '</strong> ' + (x.error ? IntComun.escapar(x.error) : IntComun.escapar(IntComun.t('Int_I_Adif_Resumen', x.nuevos, x.duplicados, x.rechazados))) + '</li>';
                }).join('')
                : '<li>' + IntComun.escapar(IntComun.t('Int_I_Adif_SinResumenes')) + '</li>';
        });
    }

    function guardarAdif() {
        IntComun.pedir('/api/interop/adif/ajustes', 'PUT', {
            perfil: valor('adif-perfil'), carpetaVigilada: valor('adif-carpeta').trim(), vigilanciaActiva: marcado('adif-vigilancia'), toleranciaDuplicadoMin: entero('adif-tolerancia', 5)
        }).then(function (r) { resultado(r, IntComun.t('Int_Guardado')); });
    }

    function importarAdif() {
        const archivo = el('adif-archivo').files[0];
        if (!archivo) { return; }
        const datos = new FormData();
        datos.append('archivo', archivo);
        IntComun.pedir('/api/interop/adif/importar', 'POST', datos).then(function (r) {
            if (!r.ok) { el('adif-resumen').textContent = IntComun.t('Int_Error', IntComun.mensajeDe(r)); el('adif-detalles').innerHTML = ''; return; }
            el('adif-resumen').textContent = IntComun.t('Int_I_Adif_Resumen', r.datos.nuevos, r.datos.duplicados, r.datos.rechazados);
            el('adif-detalles').innerHTML = (r.datos.detalles || []).map(function (d) { return '<li>' + IntComun.escapar(d) + '</li>'; }).join('');
        });
    }

    function exportarAdif() {
        const partes = ['perfil=' + encodeURIComponent(valor('adif-perfil'))];
        if (valor('adif-desde')) { partes.push('desde=' + encodeURIComponent(valor('adif-desde'))); }
        if (valor('adif-hasta')) { partes.push('hasta=' + encodeURIComponent(valor('adif-hasta'))); }
        window.location.href = '/api/interop/adif/exportar?' + partes.join('&');
    }

    function cargarPrefijos() {
        return IntComun.pedir('/api/interop/prefijos').then(function (r) {
            if (!r.ok) { return; }
            el('pref-estado').textContent = r.datos.personalizada ? IntComun.t('Int_I_Pref_Cargada', r.datos.version, r.datos.entidades) : IntComun.t('Int_I_Pref_Interna');
            if (r.datos.ruta) { el('pref-ruta').value = r.datos.ruta; }
        });
    }

    function cargarPrefijosFichero() {
        IntComun.pedir('/api/interop/prefijos/cargar', 'POST', { ruta: valor('pref-ruta').trim() }).then(function (r) {
            if (resultado(r, '')) { cargarPrefijos(); }
        });
    }

    function restablecerPrefijos() {
        IntComun.pedir('/api/interop/prefijos/restablecer', 'POST').then(function (r) {
            resultado(r, IntComun.t('Int_I_Pref_Interna'));
            cargarPrefijos();
        });
    }

    // ------------------------------------------------------------ Arranque

    function cargarTodo() {
        el('int-estado-carga').hidden = false;
        el('int-estado-error').hidden = true;
        return cargarEstado(true).then(function (r) {
            el('int-estado-carga').hidden = true;
            if (!r.ok) {
                el('int-estado-error-texto').textContent = IntComun.t('Int_ErrorCarga', IntComun.mensajeDe(r));
                el('int-estado-error').hidden = false;
                return;
            }
            cargarMonitor();
            cargarRoster();
            cargarGrabaciones();
            cargarN1mm();
            cargarWavelog();
            cargarAdif();
            cargarPrefijos();
        }).catch(function (err) {
            el('int-estado-carga').hidden = true;
            el('int-estado-error-texto').textContent = IntComun.t('Int_ErrorCarga', String(err));
            el('int-estado-error').hidden = false;
        });
    }

    function init() {
        el('int-estado-reintentar').addEventListener('click', cargarTodo);
        el('udp-red').addEventListener('change', function (ev) { el('udp-aviso-red').hidden = !ev.target.checked; });
        el('udp-guardar').addEventListener('click', function () {
            IntComun.pedir('/api/interop/udp/ajustes', 'PUT', cuerpoUdp()).then(function (r) { if (resultado(r, IntComun.t('Int_Guardado'))) { window.setTimeout(function () { cargarEstado(true); }, 800); } });
        });
        el('int-udp-probar').addEventListener('click', probarUdp);
        el('int-monitor-pausar').addEventListener('click', function (ev) {
            monitorPausado = !monitorPausado;
            ev.target.textContent = monitorPausado ? IntComun.t('Int_I_Monitor_Reanudar') : IntComun.t('Int_I_Monitor_Pausar');
            ev.target.setAttribute('aria-pressed', monitorPausado ? 'true' : 'false');
        });
        el('int-monitor-limpiar').addEventListener('click', function () {
            IntComun.pedir('/api/interop/udp/monitor/limpiar', 'POST').then(function () { lineasMonitor.length = 0; pintarMonitor(); cargarEstado(false); });
        });
        el('int-monitor-copiar').addEventListener('click', function () {
            IntComun.pedir('/api/interop/udp/monitor/texto').then(function (r) {
                if (navigator.clipboard && navigator.clipboard.writeText) {
                    navigator.clipboard.writeText(r.texto || '').then(function () { mensaje(IntComun.t('Int_I_Monitor_Copiado'), 'correcto'); });
                }
            });
        });
        el('ros-guardar').addEventListener('click', guardarRoster);
        el('grab-iniciar').addEventListener('click', function () {
            const nombre = valor('grab-nombre').trim();
            IntComun.pedir('/api/interop/udp/grabaciones/iniciar', 'POST', { nombre: nombre || null }).then(function (r) {
                if (resultado(r, r.ok ? IntComun.t('Int_I_Grab_Iniciada', r.datos.nombre) : '')) { cargarGrabaciones(); }
            });
        });
        el('grab-detener').addEventListener('click', function () {
            IntComun.pedir('/api/interop/udp/grabaciones/detener', 'POST').then(function (r) { resultado(r, IntComun.t('Int_I_Grab_Detenida')); cargarGrabaciones(); });
        });
        el('grab-reproducir').addEventListener('click', function () {
            IntComun.pedir('/api/interop/udp/grabaciones/reproducir', 'POST', { nombre: valor('grab-fichero'), velocidad: parseFloat(valor('grab-velocidad')) || 1 }).then(function (r) {
                resultado(r, r.ok ? IntComun.t('Int_I_Grab_ReproduccionIniciada', r.datos.mensajes) : '');
            });
        });
        el('grab-detener-repro').addEventListener('click', function () {
            IntComun.pedir('/api/interop/udp/grabaciones/detener-reproduccion', 'POST').then(function (r) { resultado(r, IntComun.t('Int_I_Grab_Detenida')); });
        });
        el('n1-guardar').addEventListener('click', guardarN1mm);
        el('wl-guardar').addEventListener('click', guardarWavelog);
        el('wl-guardar-cred').addEventListener('click', guardarCredenciales);
        el('wl-eliminar-cred').addEventListener('click', eliminarCredenciales);
        el('wl-probar').addEventListener('click', function () {
            IntComun.pedir('/api/interop/wavelog/probar', 'POST').then(function (r) { resultado(r, IntComun.t('Int_I_Wl_ProbarOk')); });
        });
        el('wl-subir').addEventListener('click', function () { subirWavelog(false); });
        el('wl-reenviar').addEventListener('click', function () { subirWavelog(true); });
        el('adif-guardar').addEventListener('click', guardarAdif);
        el('adif-importar').addEventListener('click', importarAdif);
        el('adif-exportar').addEventListener('click', exportarAdif);
        el('pref-cargar').addEventListener('click', cargarPrefijosFichero);
        el('pref-restablecer').addEventListener('click', restablecerPrefijos);

        IntComun.conectarHub('/hubs/roster', {
            EntradaMonitor: agregarLinea,
            DiagnosticoCambiado: function () { cargarEstado(false); }
        }, function (estado) { IntComun.pintarConexion('int-conexion', estado); });

        cargarTodo();
        window.setInterval(function () { cargarEstado(false); }, 10000);
        window.setInterval(function () { cargarWavelog(true); }, 5000);
    }

    return { init: init };
})();

document.addEventListener('DOMContentLoaded', Interop.init);
