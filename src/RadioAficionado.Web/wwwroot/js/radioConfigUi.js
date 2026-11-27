'use strict';

/**
 * Pantalla de configuracion de radio estilo WSJT-X (PRP control-rig-hamlib, Fase 5).
 * La usan la app de casa (transporte REST local) y la Web (transporte por el relay SignalR): la interfaz es la misma
 * y solo cambian las capacidades del transporte.
 *
 * Reglas: todo texto sale de RigI18n.t (es/en); el DOM se construye con textContent y nodos (los datos nunca se interpretan como HTML);
 * los colores salen de las variables --tema-* (ver radioConfig.css); el estado nunca va solo por color.
 *
 * Contrato del transporte (todas las llamadas devuelven Promise<{ ok, codigo, datos, mensaje, codigoMensaje }>):
 *   esLocal, catalogo(forzar), puertos(), perfiles() -> { perfiles, activoId }, estado(), proponer(idHamlib, nombre, modeloNativo),
 *   guardar(perfil), eliminar(id, confirmado), activar(id, confirmado), desconectar(), respaldo(), probarCat(perfil), probarPtt(perfil)
 *   y, solo en local: aprobar(id), diagnostico(), auditoria(), compartir(), establecerCompartir(habilitado, puerto), exportar(), importar(texto).
 *   Opcional: alCambiarDisponibilidad(callback) para la Web (radio no disponible).
 *   Solo en local, objeto opcional ptt (PRP ptt-gpio-cm108): metodos(), dispositivos(todos), probar(perfil, enSeco), estado(), avisos(desde),
 *   bloqueo(bloqueado), confirmarArranque(), historial(), exportarHistorial(). Sin el, la pantalla oculta la tarjeta, el pin y el panel de PTT.
 */
const RadioConfigUi = (function () {
    const t = function () { return RigI18n.t.apply(null, arguments); };
    const BAUDIOS = [300, 1200, 2400, 4800, 9600, 19200, 38400, 57600, 115200, 230400];
    const PARIDADES = ['Ninguna', 'Impar', 'Par', 'Marca', 'Espacio'];
    const FLUJOS = ['Ninguno', 'Hardware', 'Software'];
    const LINEAS = ['SinCambio', 'Alta', 'Baja'];
    const METODOS_PTT = ['Cat', 'Dtr', 'Rts', 'Vox', 'TarjetaCm108', 'PinGpio'];
    const METODOS_PTT_DE_HARDWARE = ['TarjetaCm108', 'PinGpio'];
    const CAUSAS_PTT = ['Solicitada', 'LimiteDeTiempo', 'TitularDesconectado', 'SinLatido', 'ConexionPerdida', 'Forzada', 'RadioDesconectado',
        'Error', 'Suspension', 'Bloqueo', 'CierreAplicacion', 'DispositivoDesconectado', 'PttPegado', 'Arranque'];
    const MOTIVOS_PTT = {
        sin_permisos: 'Rig_Ptt_Motivo_SinPermisos', ocupado: 'Rig_Ptt_Motivo_Ocupado', no_existe: 'Rig_Ptt_Motivo_NoExiste',
        solo_linux: 'Rig_Ptt_Motivo_SoloLinux', sin_chips_gpio: 'Rig_Ptt_Motivo_SinChips', no_se_puede_enumerar: 'Rig_Ptt_Motivo_NoSePuedeEnumerar'
    };
    const GUIAS_PTT = { linux_hid: 'Rig_Ptt_Guia_LinuxHid', macos_hid: 'Rig_Ptt_Guia_MacosHid', windows_hid: 'Rig_Ptt_Guia_WindowsHid' };
    const AVISOS_PTT = {
        LimiteProximo: 'Rig_Ptt_Aviso_Limite', DispositivoDesconectado: 'Rig_Ptt_Aviso_Desconectado', PttPegado: 'Rig_Ptt_Aviso_Pegado',
        ArranqueFallido: 'Rig_Ptt_Aviso_Arranque', Bloqueo: 'Rig_Ptt_Aviso_Bloqueo', LiberacionPendiente: 'Rig_Ptt_Aviso_LiberacionPendiente'
    };
    const PTT_BASE = {
        versionEsquema: 1, dispositivo: null, pinTarjeta: 3, chipGpio: null, lineaGpio: 0, polaridadInvertida: false,
        retardoPrevioMs: 0, colaMs: 0, limiteSegundos: 180, deteccionPttPegado: false
    };
    const SPLITS = ['Ninguno', 'Radio', 'Simulado'];
    const ICONOS = { ok: '✓', error: '✖', info: 'ℹ', aviso: '⚠' };

    let transporte = null;
    let raiz = null;
    let estado = {
        catalogo: null, puertos: [], perfiles: [], activoId: null, control: null, compartir: null,
        pttMetodos: null, pttChips: [], pttDispositivos: null, pttVivo: null, pttHistorial: [], pttUltimoAviso: 0
    };
    let temporizadorPtt = null;
    let editando = null;
    let ocupado = false;
    let disponible = true;
    const el = {};

    // ---------------------------------------------------------------- utilidades DOM

    function h(etiqueta, atributos, hijos) {
        const nodo = document.createElement(etiqueta);
        const attrs = atributos || {};
        Object.keys(attrs).forEach(function (k) {
            if (k === 'clase') { nodo.className = attrs[k]; }
            else if (k === 'texto') { nodo.textContent = attrs[k]; }
            else if (k.indexOf('on') === 0) { nodo.addEventListener(k.substring(2), attrs[k]); }
            else if (attrs[k] === true) { nodo.setAttribute(k, ''); }
            else if (attrs[k] !== false && attrs[k] !== null && attrs[k] !== undefined) { nodo.setAttribute(k, String(attrs[k])); }
        });
        (hijos || []).forEach(function (hijo) {
            if (hijo === null || hijo === undefined) { return; }
            nodo.appendChild(typeof hijo === 'string' ? document.createTextNode(hijo) : hijo);
        });
        return nodo;
    }

    function vaciar(nodo) { while (nodo.firstChild) { nodo.removeChild(nodo.firstChild); } }

    function boton(claveTexto, alHacerClic, clase, extra) {
        return h('button', Object.assign({ type: 'button', clase: 'rig-btn ' + (clase || ''), texto: t(claveTexto), onclick: alHacerClic }, extra || {}));
    }

    function campo(id, claveEtiqueta, control, claveAyuda) {
        const ayuda = claveAyuda ? h('p', { clase: 'rig-ayuda-campo', id: id + '-ayuda', texto: t(claveAyuda) }) : null;
        const error = h('p', { clase: 'rig-error-campo', id: id + '-error', role: 'alert', hidden: true });
        control.setAttribute('id', id);
        control.setAttribute('aria-describedby', (claveAyuda ? id + '-ayuda ' : '') + id + '-error');
        return h('div', { clase: 'rig-campo' }, [h('label', { for: id, texto: t(claveEtiqueta) }), control, ayuda, error]);
    }

    function select(opciones, valor) {
        const s = h('select', { clase: 'rig-control' });
        opciones.forEach(function (o) { s.appendChild(h('option', { value: o.valor, texto: o.texto })); });
        if (valor !== undefined) { s.value = valor; }
        return s;
    }

    function numero(min, max, paso) {
        return h('input', { type: 'number', clase: 'rig-control', min: min, max: max, step: paso || 1, inputmode: 'numeric' });
    }

    function opcionesDe(prefijo, valores) {
        return valores.map(function (v) { return { valor: v, texto: t(prefijo + v) }; });
    }

    // ---------------------------------------------------------------- mensajes

    function mostrar(texto, tipo) {
        const caja = el.mensaje;
        vaciar(caja);
        caja.className = 'rig-mensaje rig-mensaje-' + (tipo || 'info');
        caja.setAttribute('role', tipo === 'error' ? 'alert' : 'status');
        caja.appendChild(h('span', { clase: 'rig-icono', 'aria-hidden': 'true', texto: ICONOS[tipo || 'info'] }));
        caja.appendChild(document.createTextNode(' ' + texto));
        caja.hidden = false;
    }

    function textoDeError(r) {
        return (r && r.mensaje) ? r.mensaje : t('Rig_Msg_ErrorHttp', r ? r.codigo : '?');
    }

    function fijarOcupado(valor) {
        ocupado = valor;
        raiz.classList.toggle('rig-ocupado', valor);
        Array.prototype.forEach.call(raiz.querySelectorAll('button[data-rig-accion]'), function (b) {
            b.disabled = valor || !disponible || b.hasAttribute('data-rig-fijo');
        });
    }

    function ejecutar(accion, textoProceso) {
        if (ocupado) { return Promise.resolve(null); }
        fijarOcupado(true);
        if (textoProceso) { mostrar(textoProceso, 'info'); }
        return Promise.resolve().then(accion).then(function (r) { fijarOcupado(false); return r; }, function (e) {
            fijarOcupado(false);
            mostrar(t('Rig_Error_Generico', e && e.message ? e.message : String(e)), 'error');
            return null;
        });
    }

    // ---------------------------------------------------------------- estructura

    function construir() {
        vaciar(raiz);
        raiz.classList.add('rig-raiz');

        el.ayuda = h('details', { clase: 'rig-ayuda' }, [
            h('summary', { texto: t('Rig_Ayuda_Titulo') }),
            h('p', { texto: t(transporte.esLocal ? 'Rig_Ayuda_Texto' : 'Rig_Ayuda_Texto_Remoto') }),
            h('p', { clase: 'rig-ayuda-campo', texto: t('Rig_Ayuda_Probar') })
        ]);
        el.mensaje = h('div', { clase: 'rig-mensaje', role: 'status', 'aria-live': 'polite', hidden: true });
        el.carga = h('div', { clase: 'rig-estado-carga', role: 'status', texto: t('Rig_Cargando') });
        el.errorCarga = h('div', { clase: 'rig-estado-error', role: 'alert', hidden: true }, [
            h('span', { id: 'rig-error-carga-texto' }),
            boton('Rig_Btn_Reintentar', function () { cargarTodo(); })
        ]);
        el.noDisponible = h('div', { clase: 'rig-estado-error', role: 'alert', hidden: true, texto: t('Rig_RadioNoDisponible') });

        el.contenido = h('div', { clase: 'rig-contenido', hidden: true });
        el.estadoSec = h('section', { clase: 'rig-seccion', 'aria-labelledby': 'rig-t-estado' });
        el.perfilesSec = h('section', { clase: 'rig-seccion', 'aria-labelledby': 'rig-t-perfiles' });
        el.editorSec = h('section', { clase: 'rig-seccion', 'aria-labelledby': 'rig-t-editor', hidden: true });
        el.pendientesSec = h('section', { clase: 'rig-seccion', 'aria-labelledby': 'rig-t-pend' });
        el.contenido.appendChild(el.estadoSec);
        el.contenido.appendChild(el.perfilesSec);
        el.contenido.appendChild(el.editorSec);
        el.contenido.appendChild(el.pendientesSec);

        if (transporte.esLocal) {
            el.compartirSec = h('section', { clase: 'rig-seccion', 'aria-labelledby': 'rig-t-comp' });
            el.diagSec = h('section', { clase: 'rig-seccion', 'aria-labelledby': 'rig-t-diag' });
            el.audSec = h('section', { clase: 'rig-seccion', 'aria-labelledby': 'rig-t-aud' });
            el.archSec = h('section', { clase: 'rig-seccion', 'aria-labelledby': 'rig-t-arch' });
            [el.compartirSec, el.diagSec, el.audSec, el.archSec].forEach(function (s) { el.contenido.appendChild(s); });
        }

        if (hayPtt()) {
            el.pttSec = h('section', { clase: 'rig-seccion', 'aria-labelledby': 'rig-t-ptt' });
            el.pttHistSec = h('section', { clase: 'rig-seccion', 'aria-labelledby': 'rig-t-ptthist' });
            el.contenido.insertBefore(el.pttSec, el.perfilesSec);
            el.contenido.appendChild(el.pttHistSec);
        }

        [el.ayuda, el.mensaje, el.carga, el.errorCarga, el.noDisponible, el.contenido].forEach(function (n) { raiz.appendChild(n); });
        construirEditor();
    }

    function titulo(id, clave) { return h('h3', { clase: 'rig-titulo', id: id, texto: t(clave) }); }

    // ---------------------------------------------------------------- carga

    function cargarTodo() {
        el.carga.hidden = false;
        el.errorCarga.hidden = true;
        el.contenido.hidden = true;

        const peticiones = [transporte.catalogo(false), transporte.puertos(), transporte.perfiles(), transporte.estado()];
        if (transporte.esLocal) {
            peticiones.push(transporte.compartir(), transporte.diagnostico(), transporte.auditoria());
        }
        if (hayPtt()) {
            peticiones.push(transporte.ptt.metodos(), transporte.ptt.estado(), transporte.ptt.historial());
        }

        return Promise.all(peticiones).then(function (r) {
            const fallo = r.slice(0, 4).find(function (x) { return !x.ok; });
            if (fallo) { throw new Error(textoDeError(fallo)); }
            estado.catalogo = r[0].datos;
            estado.puertos = r[1].datos || [];
            estado.perfiles = (r[2].datos && r[2].datos.perfiles) || [];
            estado.activoId = (r[2].datos && r[2].datos.activoId) || null;
            estado.control = r[3].datos;
            if (transporte.esLocal) {
                estado.compartir = r[4].ok ? r[4].datos : null;
                estado.diagnostico = r[5].ok ? r[5].datos : null;
                estado.auditoria = r[6].ok ? r[6].datos : null;
            }
            if (hayPtt()) {
                estado.pttMetodos = indexarMetodos(r[7].ok ? r[7].datos : null);
                estado.pttChips = (r[7].ok && r[7].datos && r[7].datos.chipsGpio) || [];
                estado.pttVivo = r[8].ok ? r[8].datos : null;
                estado.pttUltimoAviso = estado.pttVivo ? estado.pttVivo.ultimoAviso || 0 : 0;
                estado.pttHistorial = r[9].ok && r[9].datos ? r[9].datos : [];
                llenarMetodosPtt();
                llenarChips();
            }
            el.carga.hidden = true;
            el.contenido.hidden = false;
            pintarTodo();
        }).catch(function (e) {
            el.carga.hidden = true;
            document.getElementById('rig-error-carga-texto').textContent = t('Rig_Error_Carga', e.message);
            el.errorCarga.hidden = false;
        });
    }

    function recargarParcial() {
        return Promise.all([transporte.perfiles(), transporte.estado()]).then(function (r) {
            if (r[0].ok) {
                estado.perfiles = (r[0].datos && r[0].datos.perfiles) || [];
                estado.activoId = (r[0].datos && r[0].datos.activoId) || null;
            }
            if (r[1].ok) { estado.control = r[1].datos; }
            pintarEstado();
            pintarPerfiles();
            pintarPendientes();
        });
    }

    function pintarTodo() {
        pintarEstado();
        pintarPerfiles();
        pintarPendientes();
        if (transporte.esLocal) {
            pintarCompartir();
            pintarDiagnostico();
            pintarAuditoria();
            pintarArchivo();
        }
        if (hayPtt()) {
            pintarPttVivo();
            pintarHistorialPtt();
            iniciarSondeoPtt();
        }
        fijarOcupado(ocupado);
    }

    // ---------------------------------------------------------------- estado

    function pintarEstado() {
        vaciar(el.estadoSec);
        el.estadoSec.appendChild(titulo('rig-t-estado', 'Rig_Sec_Estado'));
        const c = estado.control || {};
        const activo = estado.perfiles.find(function (p) { return p.id === estado.activoId; });
        const claveEstado = 'Rig_Estado_' + (c.estado || 'Desconectado');
        const clase = c.conectado ? 'ok' : (c.estado === 'Error' ? 'error' : 'info');
        const icono = c.conectado ? '●' : (c.estado === 'Error' ? '✖' : '○');

        el.estadoSec.appendChild(h('p', { clase: 'rig-estado-linea rig-estado-' + clase }, [
            h('span', { clase: 'rig-icono', 'aria-hidden': 'true', texto: icono }),
            ' ' + t(claveEstado) + (activo ? ' · ' + t('Rig_PerfilActivo', activo.nombre) : ' · ' + t('Rig_SinPerfilActivo'))
        ]));
        if (c.modoRespaldo) {
            el.estadoSec.appendChild(h('p', { clase: 'rig-insignia rig-insignia-aviso', texto: '⚠ ' + t('Rig_ModoRespaldo') }));
        }
        if (c.estadoMotor) {
            el.estadoSec.appendChild(h('p', { clase: 'rig-nota', texto: t('Rig_Motor', t('Rig_MotorEstado_' + c.estadoMotor)) }));
        }
        if (c.mensaje) {
            el.estadoSec.appendChild(h('p', { clase: 'rig-nota', texto: c.mensaje }));
        }
        if (estado.catalogo) {
            const origen = t('Rig_Catalogo_' + estado.catalogo.origen);
            el.estadoSec.appendChild(h('p', { clase: 'rig-nota', texto: t('Rig_Catalogo_Info', estado.catalogo.total, origen) + (estado.catalogo.versionMotor ? ' · ' + estado.catalogo.versionMotor : '') }));
        }

        const acciones = h('div', { clase: 'rig-acciones' });
        if (c.conectado) {
            acciones.appendChild(boton('Rig_Btn_Desconectar', alDesconectar, 'rig-btn-secundario', { 'data-rig-accion': 'desconectar' }));
        }
        if (c.respaldoDisponible && typeof transporte.respaldo === 'function') {
            acciones.appendChild(boton('Rig_Btn_Respaldo', alUsarRespaldo, 'rig-btn-secundario', { 'data-rig-accion': 'respaldo' }));
        }
        acciones.appendChild(boton('Rig_Btn_Actualizar', function () { ejecutar(recargarParcial); }, 'rig-btn-secundario', { 'data-rig-accion': 'actualizar' }));
        acciones.appendChild(boton('Rig_Btn_ActualizarCatalogo', alActualizarCatalogo, 'rig-btn-secundario', { 'data-rig-accion': 'catalogo' }));
        el.estadoSec.appendChild(acciones);
    }

    function alDesconectar() {
        if (!window.confirm(t('Rig_Conf_Desconectar'))) { return; }
        ejecutar(function () {
            return transporte.desconectar().then(function (r) {
                mostrar(r.ok ? t('Rig_Msg_Desconectado') : textoDeError(r), r.ok ? 'ok' : 'error');
                return recargarParcial();
            });
        }, t('Rig_Msg_Procesando'));
    }

    function alUsarRespaldo() {
        ejecutar(function () {
            return transporte.respaldo().then(function (r) {
                mostrar(r.ok ? t('Rig_Msg_Respaldo') : textoDeError(r), r.ok ? 'ok' : 'error');
                return recargarParcial();
            });
        }, t('Rig_Msg_Procesando'));
    }

    function alActualizarCatalogo() {
        ejecutar(function () {
            return transporte.catalogo(true).then(function (r) {
                if (r.ok) { estado.catalogo = r.datos; llenarFabricantes(); pintarEstado(); } else { mostrar(textoDeError(r), 'error'); }
            });
        }, t('Rig_Msg_Procesando'));
    }

    // ---------------------------------------------------------------- perfiles

    function origenTexto(p) { return t('Rig_Perfil_Origen_' + (p.origen || 'Local')); }

    function pintarPerfiles() {
        vaciar(el.perfilesSec);
        el.perfilesSec.appendChild(titulo('rig-t-perfiles', 'Rig_Sec_Perfiles'));
        el.perfilesSec.appendChild(boton('Rig_Btn_NuevoPerfil', function () { abrirEditor(null); }, '', { 'data-rig-accion': 'nuevo' }));

        if (estado.perfiles.length === 0) {
            el.perfilesSec.appendChild(h('p', { clase: 'rig-vacio', texto: t('Rig_SinPerfiles') }));
            return;
        }

        const lista = h('ul', { clase: 'rig-lista' });
        estado.perfiles.forEach(function (p) {
            const esActivo = p.id === estado.activoId;
            const pendiente = p.estado === 'Pendiente';
            const insignias = h('span', { clase: 'rig-insignias' });
            if (esActivo) { insignias.appendChild(h('span', { clase: 'rig-insignia rig-insignia-ok', texto: '● ' + t('Rig_Perfil_Activo') })); }
            insignias.appendChild(h('span', {
                clase: 'rig-insignia ' + (pendiente ? 'rig-insignia-aviso' : 'rig-insignia-info'),
                texto: (pendiente ? '⏳ ' : '✓ ') + t(pendiente ? 'Rig_Perfil_Pendiente' : 'Rig_Perfil_Aprobado')
            }));

            const acciones = h('div', { clase: 'rig-acciones' });
            if (!pendiente) {
                acciones.appendChild(boton('Rig_Btn_Activar', function () { activar(p, false); }, '', Object.assign({ 'data-rig-accion': 'activar' }, esActivo ? { disabled: true, 'data-rig-fijo': '1' } : {})));
                acciones.appendChild(boton('Rig_Btn_ProbarCat', function () { probarCatGuardado(p); }, 'rig-btn-secundario', { 'data-rig-accion': 'probar-cat' }));
                acciones.appendChild(boton('Rig_Btn_ProbarPtt', function () { probarPttGuardado(p); }, 'rig-btn-secundario', { 'data-rig-accion': 'probar-ptt' }));
            } else if (transporte.esLocal) {
                acciones.appendChild(boton('Rig_Btn_Aprobar', function () { aprobar(p); }, '', { 'data-rig-accion': 'aprobar' }));
            }
            acciones.appendChild(boton('Rig_Btn_Editar', function () { abrirEditor(p); }, 'rig-btn-secundario', { 'data-rig-accion': 'editar' }));
            acciones.appendChild(boton('Rig_Btn_Eliminar', function () { eliminar(p); }, 'rig-btn-peligro', { 'data-rig-accion': 'eliminar' }));

            lista.appendChild(h('li', { clase: 'rig-tarjeta' + (esActivo ? ' rig-tarjeta-activa' : '') }, [
                h('div', { clase: 'rig-tarjeta-cabecera' }, [h('strong', { texto: p.nombre }), insignias]),
                h('p', { clase: 'rig-nota', texto: (p.descripcionModelo || p.nombreModelo || '') + ' · ' + t('Rig_Perfil_Detalle', p.puerto || t('Rig_Perfil_SinPuerto'), t('Rig_Conexion_' + p.tipoConexion), p.baudios) }),
                h('p', { clase: 'rig-nota', texto: origenTexto(p) }),
                pendiente ? h('p', { clase: 'rig-nota rig-nota-aviso', texto: t('Rig_Aviso_Pendiente') }) : null,
                acciones
            ]));
        });
        el.perfilesSec.appendChild(lista);
    }

    function activar(p, confirmado) {
        ejecutar(function () {
            return transporte.activar(p.id, confirmado).then(function (r) {
                if (!r.ok && r.codigoMensaje === 'confirmar_transmitiendo') {
                    fijarOcupado(false);
                    if (window.confirm(t('Rig_Conf_ActivarTransmitiendo'))) { activar(p, true); }
                    return null;
                }
                mostrar(r.ok ? t('Rig_Msg_Activado', p.nombre) : textoDeError(r), r.ok ? 'ok' : 'error');
                return recargarParcial();
            });
        }, t('Rig_Msg_Procesando'));
    }

    function eliminar(p) {
        let texto = t('Rig_Conf_Eliminar', p.nombre);
        if (p.id === estado.activoId) { texto += '\n' + t('Rig_Conf_EliminarActivo'); }
        if (!window.confirm(texto)) { return; }
        ejecutar(function () {
            return transporte.eliminar(p.id, true).then(function (r) {
                mostrar(r.ok ? t('Rig_Msg_Eliminado') : textoDeError(r), r.ok ? 'ok' : 'error');
                if (r.ok && editando && editando.id === p.id) { cerrarEditor(); }
                return recargarParcial();
            });
        }, t('Rig_Msg_Procesando'));
    }

    function aprobar(p) {
        if (!transporte.esLocal || !window.confirm(t('Rig_Conf_Aprobar', p.nombre, origenTexto(p)))) { return; }
        ejecutar(function () {
            return transporte.aprobar(p.id).then(function (r) {
                mostrar(r.ok ? t('Rig_Msg_Aprobado') : textoDeError(r), r.ok ? 'ok' : 'error');
                return recargarParcial();
            });
        }, t('Rig_Msg_Procesando'));
    }

    function probarCatGuardado(p) {
        ejecutar(function () {
            return transporte.probarCat(p).then(mostrarPruebaCat);
        }, t('Rig_Msg_ProbandoCat'));
    }

    function probarPttGuardado(p) {
        if (!window.confirm(t('Rig_Conf_ProbarPtt'))) { return; }
        ejecutar(function () {
            return transporte.probarPtt(p).then(mostrarPruebaPtt);
        }, t('Rig_Msg_ProbandoPtt'));
    }

    function mostrarPruebaCat(r) {
        if (!r.ok) { mostrar(t('Rig_Msg_PruebaCatFallo', textoDeError(r)), 'error'); return; }
        const d = r.datos || {};
        mostrar(d.exito ? t('Rig_Msg_PruebaCatOk', d.frecuenciaHz, d.duracionMs) : t('Rig_Msg_PruebaCatFallo', d.mensaje || ''), d.exito ? 'ok' : 'error');
    }

    function mostrarPruebaPtt(r) {
        if (r.codigo === 423) { mostrar(t('Rig_Ptt_Msg_Bloqueado'), 'aviso'); return; }
        if (!r.ok) { mostrar(t('Rig_Msg_PruebaPttFallo', textoDeError(r)), 'error'); return; }
        const d = r.datos || {};
        mostrar(d.exito ? t('Rig_Msg_PruebaPttOk') : t('Rig_Msg_PruebaPttFallo', d.mensaje || ''), d.exito ? 'ok' : 'error');
    }

    // ---------------------------------------------------------------- pendientes (aprobacion local)

    function pintarPendientes() {
        vaciar(el.pendientesSec);
        el.pendientesSec.appendChild(titulo('rig-t-pend', 'Rig_Sec_Pendientes'));
        el.pendientesSec.appendChild(h('p', { clase: 'rig-ayuda-campo', texto: t(transporte.esLocal ? 'Rig_Pend_Ayuda' : 'Rig_Pend_SoloLocal') }));
        const pendientes = estado.perfiles.filter(function (p) { return p.estado === 'Pendiente'; });
        if (pendientes.length === 0) {
            el.pendientesSec.appendChild(h('p', { clase: 'rig-vacio', texto: t('Rig_Pend_Vacio') }));
            return;
        }

        const lista = h('ul', { clase: 'rig-lista' });
        pendientes.forEach(function (p) {
            const detalle = [
                [t('Rig_Campo_Fabricante'), p.fabricante], [t('Rig_Campo_Modelo'), p.nombreModelo],
                [t('Rig_Campo_Puerto'), p.puerto || t('Rig_Perfil_SinPuerto')], [t('Rig_Campo_Baudios'), p.baudios],
                [t('Rig_Campo_MetodoPtt'), t('Rig_Ptt_' + p.metodoPtt)], [t('Rig_Campo_PuertoPtt'), p.puertoPtt || '-'],
                [t('Rig_Campo_Split'), t('Rig_Split_' + p.split)], [t('Rig_Campo_Transverter'), p.desplazamientoTransverterHz],
                [t('Rig_Ptt_Campo_Limite'), pttDe(p).limiteSegundos]
            ];
            if (p.metodoPtt === 'TarjetaCm108') {
                detalle.push([t('Rig_Ptt_Campo_Dispositivo'), pttDe(p).dispositivo || '-'], [t('Rig_Ptt_Campo_PinTarjeta'), pttDe(p).pinTarjeta]);
            } else if (p.metodoPtt === 'PinGpio') {
                detalle.push([t('Rig_Ptt_Campo_Chip'), pttDe(p).chipGpio || '-'], [t('Rig_Ptt_Campo_Linea'), pttDe(p).lineaGpio]);
            }
            if (pttDe(p).polaridadInvertida) { detalle.push([t('Rig_Ptt_Campo_Polaridad'), '✓']); }
            const tabla = h('dl', { clase: 'rig-detalle' });
            detalle.forEach(function (par) {
                tabla.appendChild(h('dt', { texto: par[0] }));
                tabla.appendChild(h('dd', { texto: String(par[1]) }));
            });
            const acciones = h('div', { clase: 'rig-acciones' });
            if (transporte.esLocal) {
                acciones.appendChild(boton('Rig_Btn_Aprobar', function () { aprobar(p); }, '', { 'data-rig-accion': 'aprobar' }));
            }
            lista.appendChild(h('li', { clase: 'rig-tarjeta' }, [
                h('strong', { texto: p.nombre }), h('p', { clase: 'rig-nota', texto: origenTexto(p) }), tabla, acciones
            ]));
        });
        el.pendientesSec.appendChild(lista);
    }

    // ---------------------------------------------------------------- editor

    function construirEditor() {
        const f = {};
        f.nombre = h('input', { type: 'text', clase: 'rig-control', maxlength: 60, autocomplete: 'off' });
        f.fabricante = select([]);
        f.modelo = select([]);
        f.puerto = select([]);
        f.baudios = select(BAUDIOS.map(function (b) { return { valor: b, texto: String(b) }; }));
        f.bitsDatos = select([{ valor: 7, texto: '7' }, { valor: 8, texto: '8' }]);
        f.paridad = select(opcionesDe('Rig_Paridad_', PARIDADES));
        f.bitsParada = select([{ valor: 1, texto: '1' }, { valor: 2, texto: '2' }]);
        f.flujo = select(opcionesDe('Rig_Flujo_', FLUJOS));
        f.dtr = select(opcionesDe('Rig_Linea_', LINEAS));
        f.rts = select(opcionesDe('Rig_Linea_', LINEAS));
        f.metodoPtt = select(opcionesDe('Rig_Ptt_', METODOS_PTT));
        f.puertoPtt = select([]);
        f.pttDispositivo = select([]);
        f.pttPin = numero(1, 8, 1);
        f.pttChip = select([]);
        f.pttLinea = numero(0, 511, 1);
        f.pttPolaridad = h('input', { type: 'checkbox', clase: 'rig-casilla' });
        f.pttRetardo = numero(0, 2000, 10);
        f.pttCola = numero(0, 2000, 10);
        f.pttLimite = numero(10, 180, 1);
        f.pttPegado = h('input', { type: 'checkbox', clase: 'rig-casilla' });
        f.split = select(opcionesDe('Rig_Split_', SPLITS));
        f.splitDesp = numero(-20000, 20000, 1);
        f.transverter = numero(-300000000000, 300000000000, 1);
        f.polling = numero(100, 5000, 50);
        f.potencia = numero(1, 5000, 1);
        f.civ = numero(0, 255, 1);
        el.campos = f;

        el.avisoModelo = h('p', { clase: 'rig-nota rig-nota-aviso', id: 'rig-aviso-modelo', role: 'status', hidden: true });
        el.avisoEditar = h('p', { clase: 'rig-nota rig-nota-aviso', hidden: true, texto: t('Rig_Aviso_EditarAprobado') });
        el.avisoPrueba = h('p', { clase: 'rig-nota rig-nota-aviso', hidden: true, texto: t('Rig_Aviso_GuardarPrimero') });
        el.resumenErrores = h('p', { clase: 'rig-error-campo', role: 'alert', hidden: true, texto: t('Rig_Val_Corrige') });
        el.resultadoPuertos = h('p', { clase: 'rig-vacio', hidden: true, texto: t('Rig_SinPuertos') });
        el.pttInfoDispositivo = h('p', { clase: 'rig-nota rig-nota-aviso', role: 'status', hidden: true });
        el.pttInfoMetodo = h('p', { clase: 'rig-nota rig-nota-aviso', role: 'status', hidden: true });
        el.pttTodos = h('input', { type: 'checkbox', clase: 'rig-casilla', id: 'rig-f-ptttodos' });
        el.pttGuia = h('p', { clase: 'rig-nota', hidden: true });
        el.pttSoloLocal = h('p', { clase: 'rig-nota', hidden: hayPtt(), texto: t('Rig_Ptt_SoloLocal') });
        el.pttTarjeta = h('div', { clase: 'rig-subgrupo', hidden: true }, [
            campo('rig-f-pttdispositivo', 'Rig_Ptt_Campo_Dispositivo', f.pttDispositivo, 'Rig_Ptt_Ayuda_Dispositivo'),
            el.pttInfoDispositivo,
            h('label', { for: 'rig-f-ptttodos', clase: 'rig-etiqueta-casilla' }, [el.pttTodos, ' ' + t('Rig_Ptt_Campo_MostrarNoVerificados')]),
            boton('Rig_Ptt_Btn_ActualizarDispositivos', alActualizarDispositivos, 'rig-btn-secundario', { 'data-rig-accion': 'ptt-dispositivos' }),
            campo('rig-f-pttpin', 'Rig_Ptt_Campo_PinTarjeta', f.pttPin, 'Rig_Ptt_Ayuda_PinTarjeta')
        ]);
        el.pttGpio = h('div', { clase: 'rig-subgrupo', hidden: true }, [
            campo('rig-f-pttchip', 'Rig_Ptt_Campo_Chip', f.pttChip, 'Rig_Ptt_Ayuda_Chip'),
            campo('rig-f-pttlinea', 'Rig_Ptt_Campo_Linea', f.pttLinea, 'Rig_Ptt_Ayuda_Linea'),
            h('p', { clase: 'rig-nota', texto: t('Rig_Ptt_Guia_Gpio') })
        ]);

        const grupo = function (clave, hijos) {
            return h('fieldset', { clase: 'rig-grupo' }, [h('legend', { texto: t(clave) })].concat(hijos));
        };

        el.formulario = h('form', { clase: 'rig-formulario', novalidate: true, onsubmit: function (ev) { ev.preventDefault(); guardar(); } }, [
            grupo('Rig_Sec_Editor', [
                campo('rig-f-nombre', 'Rig_Campo_Nombre', f.nombre, 'Rig_Ayuda_Nombre'),
                campo('rig-f-fabricante', 'Rig_Campo_Fabricante', f.fabricante, null),
                campo('rig-f-modelo', 'Rig_Campo_Modelo', f.modelo, 'Rig_Ayuda_Modelo'),
                el.avisoModelo,
                boton('Rig_Btn_ProponerValores', function () { proponerValores(true); }, 'rig-btn-secundario', { 'data-rig-accion': 'proponer' })
            ]),
            grupo('Rig_Sec_Comunicacion', [
                campo('rig-f-puerto', 'Rig_Campo_Puerto', f.puerto, 'Rig_Ayuda_Puerto'),
                el.resultadoPuertos,
                boton('Rig_Btn_ActualizarPuertos', alActualizarPuertos, 'rig-btn-secundario', { 'data-rig-accion': 'puertos' }),
                campo('rig-f-baudios', 'Rig_Campo_Baudios', f.baudios, 'Rig_Ayuda_Baudios'),
                campo('rig-f-bitsdatos', 'Rig_Campo_BitsDatos', f.bitsDatos, null),
                campo('rig-f-paridad', 'Rig_Campo_Paridad', f.paridad, null),
                campo('rig-f-bitsparada', 'Rig_Campo_BitsParada', f.bitsParada, null),
                campo('rig-f-flujo', 'Rig_Campo_Flujo', f.flujo, 'Rig_Ayuda_Flujo'),
                campo('rig-f-dtr', 'Rig_Campo_Dtr', f.dtr, 'Rig_Ayuda_Lineas'),
                campo('rig-f-rts', 'Rig_Campo_Rts', f.rts, null),
                campo('rig-f-civ', 'Rig_Campo_Civ', f.civ, null),
                campo('rig-f-polling', 'Rig_Campo_Polling', f.polling, null)
            ]),
            grupo('Rig_Sec_Ptt', [
                campo('rig-f-ptt', 'Rig_Campo_MetodoPtt', f.metodoPtt, 'Rig_Ayuda_Ptt'),
                campo('rig-f-puertoptt', 'Rig_Campo_PuertoPtt', f.puertoPtt, 'Rig_Ayuda_PuertoPtt'),
                el.pttInfoMetodo,
                el.pttSoloLocal,
                el.pttTarjeta,
                el.pttGpio,
                campo('rig-f-potencia', 'Rig_Campo_Potencia', f.potencia, null)
            ]),
            grupo('Rig_Ptt_Sec_Avanzado', [
                h('p', { clase: 'rig-ayuda-campo', texto: t('Rig_Ptt_Ayuda_Avanzado') }),
                campo('rig-f-pttpolaridad', 'Rig_Ptt_Campo_Polaridad', f.pttPolaridad, 'Rig_Ptt_Ayuda_Polaridad'),
                campo('rig-f-pttretardo', 'Rig_Ptt_Campo_Retardo', f.pttRetardo, 'Rig_Ptt_Ayuda_Retardo'),
                campo('rig-f-pttcola', 'Rig_Ptt_Campo_Cola', f.pttCola, 'Rig_Ptt_Ayuda_Cola'),
                campo('rig-f-pttlimite', 'Rig_Ptt_Campo_Limite', f.pttLimite, 'Rig_Ptt_Ayuda_Limite'),
                campo('rig-f-pttpegado', 'Rig_Ptt_Campo_Pegado', f.pttPegado, 'Rig_Ptt_Ayuda_Pegado')
            ]),
            grupo('Rig_Sec_Frecuencia', [
                campo('rig-f-split', 'Rig_Campo_Split', f.split, 'Rig_Ayuda_Split'),
                campo('rig-f-splitdesp', 'Rig_Campo_SplitDesplazamiento', f.splitDesp, null),
                campo('rig-f-transverter', 'Rig_Campo_Transverter', f.transverter, 'Rig_Ayuda_Transverter')
            ]),
            el.resumenErrores,
            el.avisoEditar,
            el.avisoPrueba,
            h('div', { clase: 'rig-acciones' }, [
                boton('Rig_Btn_ProbarCat', alProbarCatBorrador, 'rig-btn-secundario', { 'data-rig-accion': 'probar-cat-borrador' }),
                boton('Rig_Btn_ProbarPtt', alProbarPttBorrador, 'rig-btn-secundario', { 'data-rig-accion': 'probar-ptt-borrador' }),
                hayPtt() ? boton('Rig_Ptt_Btn_ProbarSeco', alProbarPttSecoBorrador, 'rig-btn-secundario', { 'data-rig-accion': 'probar-ptt-seco' }) : null,
                h('button', { type: 'submit', clase: 'rig-btn', texto: t('Rig_Btn_Guardar'), 'data-rig-accion': 'guardar' }),
                boton('Rig_Btn_Cancelar', cerrarEditor, 'rig-btn-secundario')
            ])
        ]);

        el.editorSec.appendChild(titulo('rig-t-editor', 'Rig_Sec_Editor'));
        el.editorSec.appendChild(el.formulario);

        f.fabricante.addEventListener('change', function () { llenarModelos(); });
        f.modelo.addEventListener('change', function () { alElegirModelo(); });
        f.metodoPtt.addEventListener('change', actualizarPuertoPtt);
        f.pttDispositivo.addEventListener('change', actualizarInfoDispositivo);
        llenarMetodosPtt();
        Object.keys(f).forEach(function (k) {
            f[k].addEventListener('input', function () { validarCampo(k); });
            f[k].addEventListener('change', function () { validarCampo(k); });
        });
    }

    function llenarFabricantes() {
        const f = el.campos;
        const actual = f.fabricante.value;
        vaciar(f.fabricante);
        f.fabricante.appendChild(h('option', { value: '', texto: t('Rig_Opcion_Elegir') }));
        ((estado.catalogo && estado.catalogo.fabricantes) || []).forEach(function (fab) {
            f.fabricante.appendChild(h('option', { value: fab, texto: fab }));
        });
        f.fabricante.value = actual;
    }

    function modelosDe(fabricante) {
        return ((estado.catalogo && estado.catalogo.modelos) || []).filter(function (m) { return m.fabricante === fabricante; });
    }

    function llenarModelos(seleccion) {
        const f = el.campos;
        vaciar(f.modelo);
        f.modelo.appendChild(h('option', { value: '', texto: t('Rig_Opcion_Elegir') }));
        modelosDe(f.fabricante.value).forEach(function (m) {
            const prefijo = m.esEstable ? '' : '⚠ ';
            const sufijo = m.esEstable ? '' : ' (' + t('Rig_Estab_' + m.estabilidad) + ')';
            f.modelo.appendChild(h('option', { value: m.idHamlib + '|' + (m.modeloNativo || ''), texto: prefijo + m.nombre + sufijo }));
        });
        if (seleccion) { f.modelo.value = seleccion; }
        actualizarAvisoModelo();
    }

    function modeloElegido() {
        const valor = el.campos.modelo.value;
        if (!valor) { return null; }
        const partes = valor.split('|');
        const id = parseInt(partes[0], 10);
        const nativo = partes[1] || '';
        return modelosDe(el.campos.fabricante.value).find(function (m) { return m.idHamlib === id && (m.modeloNativo || '') === nativo; }) || null;
    }

    function actualizarAvisoModelo() {
        const m = modeloElegido();
        const caja = el.avisoModelo;
        if (!m) { caja.hidden = true; return; }
        if (!m.esEstable) {
            caja.textContent = t('Rig_Aviso_NoEstable', t('Rig_Estab_' + m.estabilidad));
            caja.hidden = false;
        } else if (m.idHamlib === 0) {
            caja.textContent = t('Rig_Aviso_RespaldoSolo');
            caja.hidden = false;
        } else {
            caja.hidden = true;
        }
    }

    function alElegirModelo() {
        actualizarAvisoModelo();
        validarCampo('modelo');
        if (!editando || !editando.id || editando.__nuevo) { proponerValores(false); }
    }

    function proponerValores(confirmar) {
        const m = modeloElegido();
        if (!m) { return; }
        const nombre = el.campos.nombre.value.trim() || m.nombreCompleto;
        ejecutar(function () {
            return transporte.proponer(m.idHamlib, nombre, m.modeloNativo).then(function (r) {
                if (!r.ok || !r.datos) { if (confirmar) { mostrar(textoDeError(r), 'error'); } return; }
                rellenar(Object.assign({}, r.datos, { id: editando ? editando.id : r.datos.id, nombre: el.campos.nombre.value.trim() || r.datos.nombre, puerto: el.campos.puerto.value }), true);
            });
        });
    }

    function llenarPuertos(selector, vacioClave, conVacio) {
        const actual = selector.value;
        vaciar(selector);
        selector.appendChild(h('option', { value: '', texto: t(vacioClave) }));
        estado.puertos.forEach(function (p) {
            selector.appendChild(h('option', { value: p.nombre, texto: p.etiqueta || p.nombre }));
        });
        selector.value = actual;
        if (conVacio) { el.resultadoPuertos.hidden = estado.puertos.length > 0; }
    }

    function alActualizarPuertos() {
        ejecutar(function () {
            return transporte.puertos().then(function (r) {
                if (r.ok) { estado.puertos = r.datos || []; llenarPuertos(el.campos.puerto, 'Rig_Opcion_Elegir', true); llenarPuertos(el.campos.puertoPtt, 'Rig_Opcion_Elegir', false); } else { mostrar(textoDeError(r), 'error'); }
            });
        });
    }

    function actualizarPuertoPtt() {
        const metodo = el.campos.metodoPtt.value;
        const usaLinea = metodo === 'Dtr' || metodo === 'Rts';
        el.campos.puertoPtt.disabled = !usaLinea;
        if (!usaLinea) { el.campos.puertoPtt.value = ''; }
        if (el.pttTarjeta) {
            el.pttTarjeta.hidden = !(hayPtt() && metodo === 'TarjetaCm108');
            el.pttGpio.hidden = !(hayPtt() && metodo === 'PinGpio');
            el.campos.pttPolaridad.disabled = metodo === 'Cat' || metodo === 'Vox';
            if (el.campos.pttPolaridad.disabled) { el.campos.pttPolaridad.checked = false; }
            const info = estado.pttMetodos && estado.pttMetodos[metodo];
            el.pttInfoMetodo.hidden = !(info && !info.disponible);
            if (info && !info.disponible) { el.pttInfoMetodo.textContent = '⚠ ' + t('Rig_Ptt_NoDisponible', t('Rig_Ptt_' + metodo), textoMotivoPtt(info.motivo)); }
            if (el.pttSec) { actualizarInfoDispositivo(); }
        }
    }

    // ---------------------------------------------------------------- PTT por tarjeta y por pin (solo local)

    function hayPtt() { return !!(transporte && transporte.esLocal && transporte.ptt); }

    function textoMotivoPtt(codigo) { return MOTIVOS_PTT[codigo] ? t(MOTIVOS_PTT[codigo]) : (codigo || ''); }

    function indexarMetodos(datos) {
        const mapa = {};
        ((datos && datos.metodos) || []).forEach(function (m) { mapa[m.metodo] = m; });
        return mapa;
    }

    function llenarMetodosPtt() {
        const selector = el.campos && el.campos.metodoPtt;
        if (!selector) { return; }
        const actual = selector.value;
        vaciar(selector);
        METODOS_PTT.forEach(function (m) {
            const hardware = METODOS_PTT_DE_HARDWARE.indexOf(m) >= 0;
            if (hardware && !hayPtt()) { return; }
            const info = estado.pttMetodos && estado.pttMetodos[m];
            const noDisponible = hardware && info && !info.disponible;
            const texto = noDisponible ? t('Rig_Ptt_NoDisponible', t('Rig_Ptt_' + m), textoMotivoPtt(info.motivo)) : t('Rig_Ptt_' + m);
            selector.appendChild(h('option', { value: m, texto: texto, disabled: !!noDisponible }));
        });
        if (actual) { selector.value = actual; }
    }

    function llenarChips() {
        const selector = el.campos && el.campos.pttChip;
        if (!selector) { return; }
        const actual = selector.value;
        vaciar(selector);
        selector.appendChild(h('option', { value: '', texto: t('Rig_Ptt_Opcion_ChipPorDefecto') }));
        (estado.pttChips || []).forEach(function (c) { selector.appendChild(h('option', { value: c, texto: c })); });
        selector.value = actual;
    }

    function textoEstadoDispositivo(d) { return t('Rig_Ptt_Estado_' + d.estado); }

    function llenarDispositivos() {
        const selector = el.campos.pttDispositivo;
        const actual = selector.value;
        vaciar(selector);
        selector.appendChild(h('option', { value: '', texto: t('Rig_Ptt_Opcion_Automatico') }));
        const lista = (estado.pttDispositivos && estado.pttDispositivos.dispositivos) || [];
        lista.forEach(function (d) {
            const inaccesible = d.estado === 'Inaccesible';
            selector.appendChild(h('option', {
                value: d.ruta,
                disabled: inaccesible,
                texto: d.nombre + ' [' + textoEstadoDispositivo(d) + '] ' + d.ruta
            }));
        });
        if (actual && !lista.some(function (d) { return d.ruta === actual; })) {
            selector.appendChild(h('option', { value: actual, texto: t('Rig_Ptt_Dispositivo_NoConectado', actual) }));
        }
        selector.value = actual;
        actualizarInfoDispositivo();
    }

    function actualizarInfoDispositivo() {
        const caja = el.pttInfoDispositivo;
        if (!caja || !el.campos) { return; }
        const lista = (estado.pttDispositivos && estado.pttDispositivos.dispositivos) || [];
        const partes = [];
        const elegido = lista.find(function (d) { return d.ruta === el.campos.pttDispositivo.value; });
        if (elegido && elegido.estado === 'NoVerificado') { partes.push(t('Rig_Ptt_Aviso_NoVerificada')); }
        if (estado.pttDispositivos && estado.pttDispositivos.motivoNoDisponible) { partes.push(textoMotivoPtt(estado.pttDispositivos.motivoNoDisponible)); }
        if (estado.pttDispositivos && !estado.pttDispositivos.motivoNoDisponible && lista.length === 0) { partes.push(t('Rig_Ptt_SinDispositivos')); }
        lista.filter(function (d) { return d.estado === 'Inaccesible'; }).forEach(function (d) {
            partes.push(t('Rig_Ptt_Inaccesible', d.nombre, textoMotivoPtt(d.motivo)));
        });
        const guia = estado.pttDispositivos && estado.pttDispositivos.guiaPermisos;
        if (guia && GUIAS_PTT[guia]) { partes.push(t(GUIAS_PTT[guia])); }
        caja.textContent = partes.join(' ');
        caja.hidden = partes.length === 0;
    }

    function alActualizarDispositivos() {
        ejecutar(function () {
            return transporte.ptt.dispositivos(el.pttTodos.checked).then(function (r) {
                if (r.datos && r.datos.dispositivos) { estado.pttDispositivos = r.datos; llenarDispositivos(); return; }
                mostrar(textoDeError(r), 'error');
            });
        }, t('Rig_Msg_Procesando'));
    }

    function formatoDuracionPtt(ms) {
        return (ms / 1000).toLocaleString(undefined, { maximumFractionDigits: 1 }) + ' s';
    }

    function sonarAviso() {
        try {
            const Contexto = window.AudioContext || window.webkitAudioContext;
            if (!Contexto) { return; }
            const contexto = new Contexto();
            [0, 0.35].forEach(function (retardo) {
                const oscilador = contexto.createOscillator();
                oscilador.frequency.value = 880;
                oscilador.connect(contexto.destination);
                oscilador.start(contexto.currentTime + retardo);
                oscilador.stop(contexto.currentTime + retardo + 0.25);
            });
        } catch (e) { /* sin audio: el aviso visual basta */ }
        try { if (navigator.vibrate) { navigator.vibrate([200, 100, 200]); } } catch (e) { /* sin vibracion */ }
    }

    function pintarPttVivo() {
        if (!el.pttSec) { return; }
        const v = estado.pttVivo || {};
        vaciar(el.pttSec);
        el.pttSec.appendChild(titulo('rig-t-ptt', 'Rig_Ptt_Sec_Vivo'));
        const transmitiendo = !!v.transmitiendo;
        el.pttSec.appendChild(h('p', { clase: 'rig-estado-linea rig-estado-' + (transmitiendo ? 'error' : 'ok'), role: 'status', 'aria-live': 'polite' }, [
            h('span', { clase: 'rig-icono', 'aria-hidden': 'true', texto: transmitiendo ? '▲' : '●' }),
            ' ' + (transmitiendo ? t('Rig_Ptt_Estado_Transmitiendo', v.titular || '', v.limiteSegundos || 180) : t('Rig_Ptt_Estado_Libre'))
        ]));
        const bloqueado = !!v.bloqueado;
        el.pttSec.appendChild(h('p', { clase: 'rig-estado-linea rig-estado-' + (bloqueado ? 'error' : 'info') }, [
            h('span', { clase: 'rig-icono', 'aria-hidden': 'true', texto: bloqueado ? '⛔' : '○' }),
            ' ' + t(bloqueado ? 'Rig_Ptt_Bloqueo_Activo' : 'Rig_Ptt_Bloqueo_Inactivo')
        ]));
        el.pttSec.appendChild(h('p', { clase: 'rig-ayuda-campo', texto: t('Rig_Ptt_Bloqueo_Ayuda') }));
        if (v.arranque === 'Fallido') {
            el.pttSec.appendChild(h('p', { clase: 'rig-error-campo', role: 'alert', texto: '✖ ' + t('Rig_Ptt_Arranque_Fallido') }));
        }
        const acciones = h('div', { clase: 'rig-acciones' }, [
            boton(bloqueado ? 'Rig_Ptt_Btn_Desbloquear' : 'Rig_Ptt_Btn_Bloquear', alCambiarBloqueo, bloqueado ? '' : 'rig-btn-peligro', { 'data-rig-accion': 'ptt-bloqueo' })
        ]);
        if (v.arranque === 'Fallido') {
            acciones.appendChild(boton('Rig_Ptt_Btn_ConfirmarArranque', alConfirmarArranque, '', { 'data-rig-accion': 'ptt-arranque' }));
        }
        el.pttSec.appendChild(acciones);
    }

    function alCambiarBloqueo() {
        const bloquear = !(estado.pttVivo && estado.pttVivo.bloqueado);
        if (bloquear && !window.confirm(t('Rig_Ptt_Conf_Bloquear'))) { return; }
        ejecutar(function () {
            return transporte.ptt.bloqueo(bloquear).then(function (r) {
                if (!r.ok) { mostrar(textoDeError(r), 'error'); return null; }
                estado.pttVivo = Object.assign({}, estado.pttVivo, { bloqueado: !!(r.datos && r.datos.bloqueado) });
                pintarPttVivo();
                return null;
            });
        }, t('Rig_Msg_Procesando'));
    }

    function alConfirmarArranque() {
        if (!window.confirm(t('Rig_Ptt_Conf_ConfirmarArranque'))) { return; }
        ejecutar(function () {
            return transporte.ptt.confirmarArranque().then(function (r) {
                if (!r.ok) { mostrar(textoDeError(r), 'error'); return null; }
                estado.pttVivo = Object.assign({}, estado.pttVivo, { arranque: 'Listo' });
                pintarPttVivo();
                return null;
            });
        }, t('Rig_Msg_Procesando'));
    }

    function iniciarSondeoPtt() {
        if (temporizadorPtt !== null || !hayPtt()) { return; }
        temporizadorPtt = window.setInterval(sondearPtt, 1000);
    }

    function sondearPtt() {
        if (document.hidden || !disponible) { return; }
        Promise.all([transporte.ptt.estado(), transporte.ptt.avisos(estado.pttUltimoAviso)]).then(function (r) {
            if (r[0].ok && r[0].datos) {
                const anterior = estado.pttVivo || {};
                const nuevo = r[0].datos;
                estado.pttVivo = nuevo;
                if (anterior.transmitiendo !== nuevo.transmitiendo || anterior.bloqueado !== nuevo.bloqueado || anterior.arranque !== nuevo.arranque) {
                    pintarPttVivo();
                    if (anterior.transmitiendo && !nuevo.transmitiendo) { recargarHistorialPtt(); }
                }
            }
            if (r[1].ok && r[1].datos) {
                estado.pttUltimoAviso = r[1].datos.ultimo || estado.pttUltimoAviso;
                (r[1].datos.avisos || []).forEach(function (a) {
                    const clave = AVISOS_PTT[a.tipo];
                    if (!clave) { return; }
                    mostrar('⚠ ' + t(clave, a.restanteSegundos === null || a.restanteSegundos === undefined ? '' : a.restanteSegundos), 'aviso');
                    sonarAviso();
                });
            }
        });
    }

    function recargarHistorialPtt() {
        return transporte.ptt.historial().then(function (r) {
            if (r.ok) { estado.pttHistorial = r.datos || []; pintarHistorialPtt(); }
        });
    }

    function pintarHistorialPtt() {
        const s = el.pttHistSec;
        if (!s) { return; }
        vaciar(s);
        s.appendChild(titulo('rig-t-ptthist', 'Rig_Ptt_Sec_Historial'));
        s.appendChild(h('p', { clase: 'rig-ayuda-campo', texto: t('Rig_Ptt_Historial_Ayuda') }));
        const entradas = estado.pttHistorial || [];
        if (entradas.length === 0) {
            s.appendChild(h('p', { clase: 'rig-vacio', texto: t('Rig_Ptt_Historial_Vacio') }));
        } else {
            const cabecera = h('tr', {}, ['Inicio', 'Duracion', 'Metodo', 'Origen', 'Causa'].map(function (c) { return h('th', { scope: 'col', texto: t('Rig_Ptt_Col_' + c) }); }));
            const filas = entradas.slice(0, 50).map(function (e) {
                const anomala = e.causa !== 'Solicitada';
                return h('tr', {}, [
                    h('td', { texto: String(e.inicio).replace('T', ' ').substring(0, 19) }),
                    h('td', { texto: formatoDuracionPtt(e.duracionMs) }),
                    h('td', { texto: t('Rig_Ptt_' + e.metodo) }),
                    h('td', { texto: e.origen }),
                    h('td', { texto: (anomala ? '⚠ ' : '✓ ') + t('Rig_Ptt_Causa_' + e.causa) })
                ]);
            });
            s.appendChild(h('div', { clase: 'rig-tabla-contenedor' }, [h('table', { clase: 'rig-tabla' }, [h('thead', {}, [cabecera]), h('tbody', {}, filas)])]));
        }
        s.appendChild(h('div', { clase: 'rig-acciones' }, [
            boton('Rig_Btn_Actualizar', function () { ejecutar(recargarHistorialPtt); }, 'rig-btn-secundario', { 'data-rig-accion': 'ptt-historial' }),
            boton('Rig_Ptt_Btn_ExportarHistorial', alExportarHistorialPtt, 'rig-btn-secundario', { 'data-rig-accion': 'ptt-exportar' })
        ]));
    }

    function alExportarHistorialPtt() {
        ejecutar(function () {
            return transporte.ptt.exportarHistorial().then(function (r) {
                if (!r.ok || !r.datos) { mostrar(textoDeError(r), 'error'); return; }
                const enlace = h('a', { href: URL.createObjectURL(new Blob([r.datos.csv], { type: 'text/csv' })), download: 'transmisiones-ptt.csv' });
                document.body.appendChild(enlace);
                enlace.click();
                document.body.removeChild(enlace);
                mostrar(t('Rig_Ptt_Msg_Exportado'), 'ok');
            });
        });
    }

    function mostrarPruebaPttSeco(r) {
        if (r.codigo === 423) { mostrar(t('Rig_Ptt_Msg_Bloqueado'), 'aviso'); return; }
        if (!r.ok) { mostrar(t('Rig_Ptt_Msg_SecoFallo', textoDeError(r)), 'error'); return; }
        const d = r.datos || {};
        const leido = function (valor) {
            if (valor === null || valor === undefined) { return t('Rig_Ptt_Leido_NoDisponible'); }
            return t(valor ? 'Rig_Ptt_Leido_Si' : 'Rig_Ptt_Leido_No');
        };
        mostrar(d.exito ? t('Rig_Ptt_Msg_SecoOk', leido(d.estadoLeidoActivo), leido(d.estadoLeidoLiberado)) : t('Rig_Ptt_Msg_SecoFallo', d.mensaje || ''), d.exito ? 'ok' : 'error');
    }

    function alProbarPttSecoBorrador() {
        if (!hayPtt() || !validarTodo()) { return; }
        const perfil = leerFormulario();
        if (!window.confirm(t('Rig_Ptt_Conf_ProbarSeco'))) { return; }
        ejecutar(function () { return transporte.ptt.probar(perfil, true).then(mostrarPruebaPttSeco); }, t('Rig_Msg_ProbandoPtt'));
    }

    function pttDe(p) { return Object.assign({}, PTT_BASE, (p && p.ptt) || {}); }

    function perfilBase() {
        return {
            id: null, nombre: '', fabricante: '', nombreModelo: '', idModeloHamlib: 0, modeloNativo: null, tipoConexion: 'Hamlib',
            puerto: '', baudios: 38400, bitsDeDatos: 8, paridad: 'Ninguna', bitsDeParada: 1, controlFlujo: 'Ninguno',
            estadoDtr: 'SinCambio', estadoRts: 'SinCambio', direccionCiv: null, metodoPtt: 'Cat', puertoPtt: null, split: 'Ninguno',
            desplazamientoSplitSimuladoHz: 0, desplazamientoTransverterHz: 0, intervaloPollingMs: 250, potenciaMaximaVatios: 100,
            hostRigctld: 'localhost', puertoRigctld: 4532, estado: 'Aprobado', origen: 'Local', ptt: Object.assign({}, PTT_BASE)
        };
    }

    function rellenar(p, soloAjustes) {
        const f = el.campos;
        if (!soloAjustes) {
            f.nombre.value = p.nombre || '';
            llenarFabricantes();
            f.fabricante.value = p.fabricante || '';
            llenarModelos(p.idModeloHamlib + '|' + (p.modeloNativo && p.idModeloHamlib === 0 ? p.modeloNativo : (modeloNativoDe(p) || '')));
        }
        llenarPuertos(f.puerto, 'Rig_Opcion_Elegir', true);
        llenarPuertos(f.puertoPtt, 'Rig_Opcion_Elegir', false);
        f.puerto.value = p.puerto || '';
        f.baudios.value = String(p.baudios);
        f.bitsDatos.value = String(p.bitsDeDatos);
        f.paridad.value = p.paridad;
        f.bitsParada.value = String(p.bitsDeParada);
        f.flujo.value = p.controlFlujo;
        f.dtr.value = p.estadoDtr;
        f.rts.value = p.estadoRts;
        f.civ.value = p.direccionCiv === null || p.direccionCiv === undefined ? '' : p.direccionCiv;
        f.polling.value = p.intervaloPollingMs;
        llenarMetodosPtt();
        f.metodoPtt.value = p.metodoPtt;
        f.puertoPtt.value = p.puertoPtt || '';
        const ptt = pttDe(p);
        llenarChips();
        llenarDispositivos();
        if (ptt.dispositivo && !Array.prototype.some.call(f.pttDispositivo.options, function (o) { return o.value === ptt.dispositivo; })) {
            f.pttDispositivo.appendChild(h('option', { value: ptt.dispositivo, texto: t('Rig_Ptt_Dispositivo_NoConectado', ptt.dispositivo) }));
        }
        f.pttDispositivo.value = ptt.dispositivo || '';
        f.pttPin.value = ptt.pinTarjeta;
        if (ptt.chipGpio && !Array.prototype.some.call(f.pttChip.options, function (o) { return o.value === ptt.chipGpio; })) {
            f.pttChip.appendChild(h('option', { value: ptt.chipGpio, texto: ptt.chipGpio }));
        }
        f.pttChip.value = ptt.chipGpio || '';
        f.pttLinea.value = ptt.lineaGpio;
        f.pttPolaridad.checked = !!ptt.polaridadInvertida;
        f.pttRetardo.value = ptt.retardoPrevioMs;
        f.pttCola.value = ptt.colaMs;
        f.pttLimite.value = ptt.limiteSegundos;
        f.pttPegado.checked = !!ptt.deteccionPttPegado;
        f.potencia.value = p.potenciaMaximaVatios;
        f.split.value = p.split;
        f.splitDesp.value = p.desplazamientoSplitSimuladoHz;
        f.transverter.value = p.desplazamientoTransverterHz;
        actualizarPuertoPtt();
        actualizarAvisoModelo();
    }

    function modeloNativoDe(p) {
        const m = modelosDe(p.fabricante).find(function (x) { return x.idHamlib === p.idModeloHamlib && x.idHamlib > 0; });
        return m ? (m.modeloNativo || '') : '';
    }

    function abrirEditor(p) {
        editando = p ? Object.assign({}, p) : Object.assign(perfilBase(), { __nuevo: true });
        const existente = !!(p && p.id);
        el.editorSec.hidden = false;
        rellenar(editando, false);
        el.avisoEditar.hidden = !(transporte.esLocal === false && existente && p.estado === 'Aprobado');
        el.avisoPrueba.hidden = transporte.esLocal || (existente && p.estado === 'Aprobado');
        limpiarErrores();
        el.editorSec.scrollIntoView({ block: 'start' });
        el.campos.nombre.focus();
    }

    function cerrarEditor() {
        editando = null;
        el.editorSec.hidden = true;
        limpiarErrores();
    }

    function leerFormulario() {
        const f = el.campos;
        const m = modeloElegido();
        const base = Object.assign({}, editando || perfilBase());
        delete base.__nuevo;
        delete base.esActivable;
        delete base.descripcionModelo;
        const aNum = function (valor, defecto) { const n = parseInt(valor, 10); return isNaN(n) ? defecto : n; };
        const esNativo = m && m.idHamlib === 0;

        return Object.assign(base, {
            nombre: f.nombre.value.trim(),
            fabricante: m ? m.fabricante : base.fabricante,
            nombreModelo: m ? m.nombre : base.nombreModelo,
            idModeloHamlib: m ? m.idHamlib : base.idModeloHamlib,
            modeloNativo: m ? (m.modeloNativo || null) : base.modeloNativo,
            tipoConexion: esNativo ? 'CatNativo' : (base.tipoConexion === 'CatNativo' && !m ? 'CatNativo' : (base.tipoConexion === 'RigctldExterno' ? 'RigctldExterno' : 'Hamlib')),
            puerto: f.puerto.value,
            baudios: aNum(f.baudios.value, 38400),
            bitsDeDatos: aNum(f.bitsDatos.value, 8),
            paridad: f.paridad.value,
            bitsDeParada: aNum(f.bitsParada.value, 1),
            controlFlujo: f.flujo.value,
            estadoDtr: f.dtr.value,
            estadoRts: f.rts.value,
            direccionCiv: f.civ.value === '' ? null : aNum(f.civ.value, null),
            metodoPtt: f.metodoPtt.value,
            puertoPtt: f.puertoPtt.value || null,
            ptt: leerPtt(base, f, aNum),
            split: f.split.value,
            desplazamientoSplitSimuladoHz: aNum(f.splitDesp.value, 0),
            desplazamientoTransverterHz: aNum(f.transverter.value, 0),
            intervaloPollingMs: aNum(f.polling.value, 250),
            potenciaMaximaVatios: aNum(f.potencia.value, 100)
        });
    }

    function leerPtt(base, f, aNum) {
        const anterior = pttDe(base);
        const comunes = {
            versionEsquema: 1,
            polaridadInvertida: f.pttPolaridad.checked,
            retardoPrevioMs: aNum(f.pttRetardo.value, 0),
            colaMs: aNum(f.pttCola.value, 0),
            limiteSegundos: aNum(f.pttLimite.value, 180),
            deteccionPttPegado: f.pttPegado.checked
        };
        if (!hayPtt()) {
            // En la Web la tarjeta y el pin no se editan: se conservan los valores del perfil.
            return Object.assign({}, anterior, comunes);
        }
        return Object.assign({}, anterior, comunes, {
            dispositivo: f.pttDispositivo.value || null,
            pinTarjeta: aNum(f.pttPin.value, 3),
            chipGpio: f.pttChip.value || null,
            lineaGpio: aNum(f.pttLinea.value, 0)
        });
    }

    // ---------------------------------------------------------------- validacion inmediata

    function erroresDe(p) {
        const e = {};
        if (!p.nombre) { e.nombre = 'Rig_Val_NombreVacio'; }
        else if (p.nombre.length > 60) { e.nombre = 'Rig_Val_NombreLargo'; }
        else if (estado.perfiles.some(function (x) { return x.id !== p.id && x.nombre.toLowerCase() === p.nombre.toLowerCase(); })) { e.nombre = 'Rig_Val_NombreRepetido'; }
        if (!p.nombreModelo) { e.modelo = 'Rig_Val_ModeloVacio'; }
        if (!p.puerto) { e.puerto = 'Rig_Val_PuertoVacio'; }
        if (BAUDIOS.indexOf(p.baudios) < 0) { e.baudios = 'Rig_Val_Baudios'; }
        if (isNaN(p.intervaloPollingMs) || p.intervaloPollingMs < 100 || p.intervaloPollingMs > 5000) { e.polling = 'Rig_Val_Polling'; }
        if (isNaN(p.potenciaMaximaVatios) || p.potenciaMaximaVatios < 1 || p.potenciaMaximaVatios > 5000) { e.potencia = 'Rig_Val_Potencia'; }
        if (p.desplazamientoSplitSimuladoHz < -20000 || p.desplazamientoSplitSimuladoHz > 20000) { e.splitDesp = 'Rig_Val_Split'; }
        if (p.direccionCiv !== null && (p.direccionCiv < 0 || p.direccionCiv > 255)) { e.civ = 'Rig_Val_Civ'; }
        const ptt = pttDe(p);
        if (isNaN(ptt.limiteSegundos) || ptt.limiteSegundos < 10 || ptt.limiteSegundos > 180) { e.pttLimite = 'Rig_Val_PttLimite'; }
        if (isNaN(ptt.retardoPrevioMs) || ptt.retardoPrevioMs < 0 || ptt.retardoPrevioMs > 2000) { e.pttRetardo = 'Rig_Val_PttTiempo'; }
        if (isNaN(ptt.colaMs) || ptt.colaMs < 0 || ptt.colaMs > 2000) { e.pttCola = 'Rig_Val_PttTiempo'; }
        if (p.metodoPtt === 'TarjetaCm108' && (isNaN(ptt.pinTarjeta) || ptt.pinTarjeta < 1 || ptt.pinTarjeta > 8)) { e.pttPin = 'Rig_Val_PttPin'; }
        if (p.metodoPtt === 'PinGpio') {
            if (isNaN(ptt.lineaGpio) || ptt.lineaGpio < 0 || ptt.lineaGpio > 511) { e.pttLinea = 'Rig_Val_PttLinea'; }
            if (ptt.chipGpio && !/^gpiochip[0-9]{1,4}$/.test(ptt.chipGpio)) { e.pttChip = 'Rig_Val_PttChip'; }
        }
        return e;
    }

    function pintarErrorCampo(clave, textoClave) {
        const campoNodo = el.campos[clave];
        if (!campoNodo) { return; }
        const caja = document.getElementById(campoNodo.id + '-error');
        if (textoClave) {
            caja.textContent = '✖ ' + t(textoClave);
            caja.hidden = false;
            campoNodo.setAttribute('aria-invalid', 'true');
        } else {
            caja.hidden = true;
            campoNodo.removeAttribute('aria-invalid');
        }
    }

    function validarCampo(clave) {
        if (!editando) { return; }
        const errores = erroresDe(leerFormulario());
        pintarErrorCampo(clave, errores[clave]);
    }

    function limpiarErrores() {
        Object.keys(el.campos).forEach(function (k) { pintarErrorCampo(k, null); });
        el.resumenErrores.hidden = true;
    }

    function validarTodo() {
        const errores = erroresDe(leerFormulario());
        Object.keys(el.campos).forEach(function (k) { pintarErrorCampo(k, errores[k]); });
        el.resumenErrores.hidden = Object.keys(errores).length === 0;
        return Object.keys(errores).length === 0;
    }

    // ---------------------------------------------------------------- guardar y probar desde el editor

    function guardar() {
        if (!validarTodo()) {
            const primero = Object.keys(el.campos).find(function (k) { return el.campos[k].getAttribute('aria-invalid') === 'true'; });
            if (primero) { el.campos[primero].focus(); }
            return;
        }
        const perfil = leerFormulario();
        if (!transporte.esLocal && editando && editando.estado === 'Aprobado' && editando.id && !window.confirm(t('Rig_Conf_EditarAprobado'))) { return; }

        ejecutar(function () {
            return transporte.guardar(perfil).then(function (r) {
                if (r.ok) {
                    const guardado = r.datos || perfil;
                    mostrar(t(guardado.estado === 'Pendiente' ? 'Rig_Msg_GuardadoPendiente' : 'Rig_Msg_Guardado', perfil.nombre), 'ok');
                    cerrarEditor();
                    return recargarParcial();
                }
                if (r.codigo === 409) { pintarErrorCampo('nombre', 'Rig_Val_NombreRepetido'); }
                mostrar(textoDeError(r), 'error');
                return null;
            });
        }, t('Rig_Msg_Procesando'));
    }

    function alProbarCatBorrador() {
        if (!validarTodo()) { return; }
        const perfil = leerFormulario();
        if (!transporte.esLocal) {
            const guardado = estado.perfiles.find(function (p) { return p.id === perfil.id; });
            if (!guardado || guardado.estado !== 'Aprobado') { mostrar(t('Rig_Aviso_GuardarPrimero'), 'aviso'); return; }
            probarCatGuardado(guardado);
            return;
        }
        ejecutar(function () { return transporte.probarCat(perfil).then(mostrarPruebaCat); }, t('Rig_Msg_ProbandoCat'));
    }

    function alProbarPttBorrador() {
        if (!validarTodo()) { return; }
        const perfil = leerFormulario();
        if (!transporte.esLocal) {
            const guardado = estado.perfiles.find(function (p) { return p.id === perfil.id; });
            if (!guardado || guardado.estado !== 'Aprobado') { mostrar(t('Rig_Aviso_GuardarPrimero'), 'aviso'); return; }
            probarPttGuardado(guardado);
            return;
        }
        if (!window.confirm(t('Rig_Conf_ProbarPtt'))) { return; }
        ejecutar(function () { return transporte.probarPtt(perfil).then(mostrarPruebaPtt); }, t('Rig_Msg_ProbandoPtt'));
    }

    // ---------------------------------------------------------------- compartir, diagnostico, auditoria, archivo (solo local)

    function pintarCompartir() {
        const s = el.compartirSec;
        vaciar(s);
        s.appendChild(titulo('rig-t-comp', 'Rig_Sec_Compartir'));
        s.appendChild(h('p', { clase: 'rig-ayuda-campo', texto: t('Rig_Comp_Ayuda') }));
        s.appendChild(h('p', { clase: 'rig-ayuda-campo', texto: t('Rig_Comp_Limitacion') }));
        const c = estado.compartir || { activo: false, puerto: 4533, error: null };
        const puerto = numero(1024, 65535, 1);
        puerto.value = c.puerto;
        s.appendChild(campo('rig-f-comp-puerto', 'Rig_Comp_Puerto', puerto, null));
        s.appendChild(h('p', { clase: 'rig-estado-linea rig-estado-' + (c.activo ? 'ok' : 'info') }, [
            h('span', { clase: 'rig-icono', 'aria-hidden': 'true', texto: c.activo ? '●' : '○' }),
            ' ' + (c.activo ? t('Rig_Comp_Activo', c.puertoEscucha || c.puerto) : t('Rig_Comp_Inactivo'))
        ]));
        if (c.error) { s.appendChild(h('p', { clase: 'rig-error-campo', role: 'alert', texto: '✖ ' + t('Rig_Comp_Error', c.error) })); }
        s.appendChild(boton(c.activo ? 'Rig_Btn_CompartirDesactivar' : 'Rig_Btn_CompartirActivar', function () {
            const habilitar = !c.activo;
            if (habilitar && !window.confirm(t('Rig_Conf_Compartir'))) { return; }
            ejecutar(function () {
                return transporte.establecerCompartir(habilitar, parseInt(puerto.value, 10) || c.puerto).then(function (r) {
                    if (r.datos) { estado.compartir = r.datos; }
                    if (!r.ok) { mostrar(t('Rig_Comp_Error', (r.datos && r.datos.error) || textoDeError(r)), 'error'); }
                    pintarCompartir();
                });
            }, t('Rig_Msg_Procesando'));
        }, '', { 'data-rig-accion': 'compartir' }));
    }

    function pintarDiagnostico() {
        const s = el.diagSec;
        vaciar(s);
        s.appendChild(titulo('rig-t-diag', 'Rig_Sec_Diagnostico'));
        s.appendChild(h('p', { clase: 'rig-ayuda-campo', texto: t('Rig_Diag_Ayuda') }));
        const texto = (estado.diagnostico && estado.diagnostico.texto) || '';
        const caja = h('pre', { clase: 'rig-diagnostico', tabindex: 0, 'aria-label': t('Rig_Sec_Diagnostico'), texto: texto || t('Rig_Diag_Vacio') });
        s.appendChild(caja);
        s.appendChild(h('div', { clase: 'rig-acciones' }, [
            boton('Rig_Btn_Actualizar', function () {
                ejecutar(function () { return transporte.diagnostico().then(function (r) { if (r.ok) { estado.diagnostico = r.datos; pintarDiagnostico(); } }); });
            }, 'rig-btn-secundario', { 'data-rig-accion': 'diag-actualizar' }),
            boton('Rig_Btn_Copiar', function () { copiar(texto); }, 'rig-btn-secundario', { 'data-rig-accion': 'diag-copiar' })
        ]));
    }

    function copiar(texto) {
        const ok = function () { mostrar(t('Rig_Msg_Copiado'), 'ok'); };
        if (navigator.clipboard && navigator.clipboard.writeText) {
            navigator.clipboard.writeText(texto).then(ok, function () { mostrar(t('Rig_Error_Generico', ''), 'error'); });
        } else {
            const area = h('textarea', { 'aria-hidden': 'true' });
            area.value = texto;
            document.body.appendChild(area);
            area.select();
            try { document.execCommand('copy'); ok(); } catch (e) { mostrar(t('Rig_Error_Generico', e.message), 'error'); }
            document.body.removeChild(area);
        }
    }

    function pintarAuditoria() {
        const s = el.audSec;
        vaciar(s);
        s.appendChild(titulo('rig-t-aud', 'Rig_Sec_Auditoria'));
        s.appendChild(h('p', { clase: 'rig-ayuda-campo', texto: t('Rig_Aud_Ayuda') }));
        const entradas = estado.auditoria || [];
        if (entradas.length === 0) { s.appendChild(h('p', { clase: 'rig-vacio', texto: t('Rig_Aud_Vacio') })); return; }
        const cabecera = h('tr', {}, ['Hora', 'Usuario', 'Accion', 'Resultado', 'Detalle'].map(function (c) { return h('th', { scope: 'col', texto: t('Rig_Aud_Columna_' + c) }); }));
        const filas = entradas.slice(0, 50).map(function (e) {
            const icono = e.resultado === 'ok' ? '✓ ' : (e.resultado === 'rechazado' ? '⛔ ' : '✖ ');
            return h('tr', {}, [h('td', { texto: String(e.hora).replace('T', ' ').substring(0, 19) }), h('td', { texto: e.usuarioId }),
                h('td', { texto: e.accion }), h('td', { texto: icono + e.resultado + ' (' + e.codigoHttp + ')' }), h('td', { texto: e.detalle })]);
        });
        s.appendChild(h('div', { clase: 'rig-tabla-contenedor' }, [h('table', { clase: 'rig-tabla' }, [h('thead', {}, [cabecera]), h('tbody', {}, filas)])]));
    }

    function pintarArchivo() {
        const s = el.archSec;
        vaciar(s);
        s.appendChild(titulo('rig-t-arch', 'Rig_Sec_Archivo'));
        s.appendChild(h('p', { clase: 'rig-ayuda-campo', texto: t('Rig_Archivo_Ayuda') }));
        const archivo = h('input', { type: 'file', accept: 'application/json,.json', clase: 'rig-control', id: 'rig-f-importar', 'aria-label': t('Rig_Btn_Importar') });
        archivo.addEventListener('change', function () {
            const f = archivo.files && archivo.files[0];
            if (!f) { return; }
            if (!window.confirm(t('Rig_Conf_Importar'))) { archivo.value = ''; return; }
            f.text().then(function (texto) {
                try { JSON.parse(texto); } catch (e) { mostrar(t('Rig_Archivo_Invalido'), 'error'); return null; }
                return ejecutar(function () {
                    return transporte.importar(texto).then(function (r) {
                        mostrar(r.ok ? t('Rig_Msg_Importados', (r.datos && r.datos.importados) || 0) : textoDeError(r), r.ok ? 'ok' : 'error');
                        return recargarParcial();
                    });
                }, t('Rig_Msg_Procesando'));
            });
            archivo.value = '';
        });
        s.appendChild(h('div', { clase: 'rig-acciones' }, [
            boton('Rig_Btn_Exportar', function () {
                ejecutar(function () {
                    return transporte.exportar().then(function (r) {
                        if (!r.ok) { mostrar(textoDeError(r), 'error'); return; }
                        const enlace = h('a', { href: URL.createObjectURL(new Blob([r.datos.json], { type: 'application/json' })), download: 'perfiles-radio.json' });
                        document.body.appendChild(enlace);
                        enlace.click();
                        document.body.removeChild(enlace);
                        mostrar(t('Rig_Msg_Exportado'), 'ok');
                    });
                });
            }, 'rig-btn-secundario', { 'data-rig-accion': 'exportar' }),
            h('label', { for: 'rig-f-importar', clase: 'rig-etiqueta-archivo', texto: t('Rig_Btn_Importar') }),
            archivo
        ]));
    }

    // ---------------------------------------------------------------- arranque

    function montar(contenedor, transporteElegido) {
        raiz = contenedor;
        transporte = transporteElegido;
        construir();
        if (typeof transporte.alCambiarDisponibilidad === 'function') {
            transporte.alCambiarDisponibilidad(function (valor) {
                disponible = !!valor;
                el.noDisponible.hidden = disponible;
                fijarOcupado(ocupado);
                if (disponible && !el.contenido.hidden) { recargarParcial(); }
            });
        }
        return cargarTodo();
    }

    return { montar: montar, erroresDe: erroresDe, BAUDIOS: BAUDIOS };
})();
