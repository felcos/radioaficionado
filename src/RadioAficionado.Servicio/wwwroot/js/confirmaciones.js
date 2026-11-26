'use strict';

/**
 * Panel de confirmaciones de QSO: ajustes y credenciales por servicio, probar, vista previa,
 * enviar, descargar, QSL en papel, automatizacion y avisos. Textos via ConfComun (i18n).
 */
const Confirmaciones = (function () {
    const t = ConfComun.t;
    const API = '/api/confirmaciones';
    const SERVICIOS = ['LoTW', 'EQsl', 'ClubLog', 'QslPapel'];
    let ajustesActuales = null;
    let ocupado = false;

    function porId(id) { return document.getElementById(id); }

    function mostrarMensaje(texto, tipo) {
        const caja = porId('conf-mensaje');
        if (!caja) { return; }
        caja.textContent = texto;
        caja.className = 'conf-mensaje conf-mensaje-' + (tipo || 'info');
        caja.hidden = false;
    }

    function limpiarElemento(el) {
        while (el.firstChild) { el.removeChild(el.firstChild); }
    }

    function crear(etiqueta, clase, texto) {
        const el = document.createElement(etiqueta);
        if (clase) { el.className = clase; }
        if (texto !== undefined && texto !== null) { el.textContent = texto; }
        return el;
    }

    // ---------------------------------------------------------------- Carga

    function cargarTodo() {
        porId('conf-estado-carga').hidden = false;
        porId('conf-estado-error').hidden = true;
        porId('conf-contenido').hidden = true;

        return Promise.all([
            ConfComun.pedir(API + '/resumen'),
            ConfComun.pedir(API + '/ajustes'),
            ConfComun.pedir(API + '/avisos'),
            ConfComun.pedir(API + '/qsl-papel/pendientes')
        ]).then(function (r) {
            const fallo = r.find(function (x) { return !x.ok; });
            if (fallo) { throw new Error(ConfComun.mensajeDe(fallo)); }
            ajustesActuales = r[1].datos;
            pintarResumen(r[0].datos);
            pintarAjustes(r[1].datos);
            pintarAvisos(r[2].datos || []);
            pintarPapel(r[3].datos);
            porId('conf-estado-carga').hidden = true;
            porId('conf-contenido').hidden = false;
        }).catch(function (e) {
            porId('conf-estado-carga').hidden = true;
            porId('conf-estado-error-texto').textContent = t('Conf_Error_Carga', e.message);
            porId('conf-estado-error').hidden = false;
        });
    }

    // ---------------------------------------------------------------- Resumen

    function pintarResumen(resumen) {
        const cont = porId('conf-tarjetas');
        limpiarElemento(cont);
        resumen.servicios.forEach(function (s) {
            const tarjeta = crear('article', 'conf-tarjeta');
            tarjeta.setAttribute('data-servicio', s.servicio);

            const cab = crear('header', 'conf-tarjeta-cab');
            cab.appendChild(crear('strong', null, t('Conf_Servicio_' + s.servicio)));
            const estadoTexto = s.configurado ? '✓ ' + t('Conf_Configurado') : '⚠ ' + t('Conf_SinConfigurar');
            cab.appendChild(crear('span', 'conf-etiqueta ' + (s.configurado ? 'conf-ok' : 'conf-aviso'), estadoTexto));
            tarjeta.appendChild(cab);

            if (s.pausado) {
                tarjeta.appendChild(crear('p', 'conf-etiqueta conf-aviso', '⏸ ' + t('Conf_Pausado', formatearHora(s.pausadoHasta))));
            }
            if (s.enCurso) {
                tarjeta.appendChild(crear('p', 'conf-etiqueta conf-info', '➤ ' + t('Conf_EnCurso')));
            }

            const lista = crear('dl', 'conf-contadores');
            agregarContador(lista, t('Conf_Contador_PorEnviar'), s.pendientesDeEnviar);
            agregarContador(lista, t('Conf_Contador_Enviados'), s.enviados);
            if (s.servicio !== 'ClubLog') {
                agregarContador(lista, t('Conf_Contador_Confirmados'), s.confirmados);
            }
            agregarContador(lista, t('Conf_Contador_Rechazados'), s.rechazados);
            tarjeta.appendChild(lista);

            if (s.servicio !== 'QslPapel') {
                const botones = crear('div', 'conf-botones');
                botones.appendChild(boton(t('Conf_Btn_Probar'), function () { probar(s.servicio); }));
                botones.appendChild(boton(t('Conf_Btn_VistaPrevia'), function () { vistaPrevia(s.servicio); }));
                botones.appendChild(boton(t('Conf_Btn_Enviar'), function () { enviar(s.servicio); }));
                if (s.servicio !== 'ClubLog') {
                    botones.appendChild(boton(t('Conf_Btn_Descargar'), function () { descargar(s.servicio); }));
                }
                tarjeta.appendChild(botones);
            }

            cont.appendChild(tarjeta);
        });
    }

    function agregarContador(lista, etiqueta, valor) {
        lista.appendChild(crear('dt', null, etiqueta));
        lista.appendChild(crear('dd', null, String(valor)));
    }

    function formatearHora(iso) {
        if (!iso) { return ''; }
        const f = new Date(iso);
        return isNaN(f.getTime()) ? iso : f.toLocaleTimeString();
    }

    function boton(texto, accion) {
        const b = crear('button', 'btn btn-sm btn-outline-light', texto);
        b.type = 'button';
        b.addEventListener('click', accion);
        return b;
    }

    // ---------------------------------------------------------------- Ajustes

    function valorDe(id) { const el = porId(id); return el ? el.value : ''; }

    function pintarAjustes(datos) {
        const a = datos.ajustes;
        porId('conf-lotw-usuario').value = a.loTWUsuario || '';
        porId('conf-lotw-ruta').value = a.loTWRutaTqsl || '';
        porId('conf-lotw-indicativo').value = a.loTWIndicativoPropio || '';
        porId('conf-lotw-ubicacion').value = a.loTWNombreUbicacion || '';
        porId('conf-lotw-plantilla').value = a.loTWPlantillaArgumentos || '';
        porId('conf-lotw-tiempo').value = a.loTWTiempoEsperaSegundos;
        porId('conf-eqsl-usuario').value = a.eQslUsuario || '';
        porId('conf-clublog-email').value = a.clubLogEmail || '';
        porId('conf-clublog-indicativo').value = a.clubLogIndicativo || '';

        ['conf-lotw-password', 'conf-eqsl-password', 'conf-clublog-password', 'conf-clublog-apikey'].forEach(function (id) {
            porId(id).value = '';
        });

        pintarCredencial('conf-lotw-credencial', datos.tieneContrasena.LoTW);
        pintarCredencial('conf-eqsl-credencial', datos.tieneContrasena.EQsl);
        pintarCredencial('conf-clublog-credencial', datos.tieneContrasena.ClubLog);
        const clave = porId('conf-clublog-clave');
        clave.textContent = (datos.tieneClaveApi ? '✓ ' + t('Conf_ClaveApi_Guardada') : '⚠ ' + t('Conf_ClaveApi_Ausente'));

        const tqsl = porId('conf-tqsl-estado');
        tqsl.textContent = datos.tqsl.detectada
            ? '✓ ' + t('Conf_Tqsl_Detectada') + ': ' + datos.tqsl.ruta
            : '⚠ ' + t('Conf_Tqsl_Ausente') + '. ' + datos.tqsl.mensaje;

        pintarUbicaciones(a.loTWUbicaciones || []);

        const auto = a.automatizacion;
        porId('conf-auto-modo').value = auto.modoEnvio;
        porId('conf-auto-intervalo-envio').value = auto.intervaloEnvioMinutos;
        porId('conf-auto-descarga').checked = !!auto.descargaPeriodica;
        porId('conf-auto-intervalo-descarga').value = auto.intervaloDescargaHoras;
        porId('conf-auto-avisar').checked = !!auto.avisarNovedades;
        document.querySelectorAll('[data-conf-auto-envio]').forEach(function (c) {
            c.checked = auto.serviciosEnvio.indexOf(c.getAttribute('data-conf-auto-envio')) >= 0;
        });
        document.querySelectorAll('[data-conf-auto-descarga]').forEach(function (c) {
            c.checked = auto.serviciosDescarga.indexOf(c.getAttribute('data-conf-auto-descarga')) >= 0;
        });
    }

    function pintarCredencial(id, existe) {
        porId(id).textContent = existe
            ? '✓ ' + t('Conf_Credencial_Guardada')
            : '⚠ ' + t('Conf_Credencial_Ausente');
    }

    function pintarUbicaciones(lista) {
        const cont = porId('conf-ubicaciones');
        limpiarElemento(cont);
        lista.forEach(function (u) { anadirFilaUbicacion(u.indicativo, u.nombreUbicacion); });
    }

    function anadirFilaUbicacion(indicativo, nombre) {
        const fila = crear('div', 'conf-fila conf-ubicacion');
        const ind = crear('input', 'form-control form-control-sm');
        ind.type = 'text';
        ind.maxLength = 20;
        ind.value = indicativo || '';
        ind.setAttribute('aria-label', t('Conf_Campo_Indicativo'));
        ind.setAttribute('data-conf-ub-ind', '1');
        const nom = crear('input', 'form-control form-control-sm');
        nom.type = 'text';
        nom.maxLength = 100;
        nom.value = nombre || '';
        nom.setAttribute('aria-label', t('Conf_Campo_Ubicacion'));
        nom.setAttribute('data-conf-ub-nom', '1');
        fila.appendChild(ind);
        fila.appendChild(nom);
        fila.appendChild(boton(t('Conf_Btn_Quitar'), function () { fila.remove(); }));
        porId('conf-ubicaciones').appendChild(fila);
    }

    function recogerAjustes() {
        const ubicaciones = [];
        document.querySelectorAll('#conf-ubicaciones .conf-ubicacion').forEach(function (fila) {
            const ind = fila.querySelector('[data-conf-ub-ind]').value.trim();
            const nom = fila.querySelector('[data-conf-ub-nom]').value.trim();
            if (ind || nom) { ubicaciones.push({ indicativo: ind, nombreUbicacion: nom }); }
        });

        const serviciosEnvio = [];
        document.querySelectorAll('[data-conf-auto-envio]').forEach(function (c) {
            if (c.checked) { serviciosEnvio.push(c.getAttribute('data-conf-auto-envio')); }
        });
        const serviciosDescarga = [];
        document.querySelectorAll('[data-conf-auto-descarga]').forEach(function (c) {
            if (c.checked) { serviciosDescarga.push(c.getAttribute('data-conf-auto-descarga')); }
        });

        return {
            loTWUsuario: valorDe('conf-lotw-usuario'),
            loTWRutaTqsl: valorDe('conf-lotw-ruta'),
            loTWIndicativoPropio: valorDe('conf-lotw-indicativo'),
            loTWNombreUbicacion: valorDe('conf-lotw-ubicacion'),
            loTWPlantillaArgumentos: valorDe('conf-lotw-plantilla'),
            loTWTiempoEsperaSegundos: parseInt(valorDe('conf-lotw-tiempo'), 10) || 120,
            loTWUbicaciones: ubicaciones,
            eQslUsuario: valorDe('conf-eqsl-usuario'),
            clubLogEmail: valorDe('conf-clublog-email'),
            clubLogIndicativo: valorDe('conf-clublog-indicativo'),
            automatizacion: {
                modoEnvio: valorDe('conf-auto-modo'),
                intervaloEnvioMinutos: parseInt(valorDe('conf-auto-intervalo-envio'), 10) || 60,
                descargaPeriodica: porId('conf-auto-descarga').checked,
                intervaloDescargaHoras: parseInt(valorDe('conf-auto-intervalo-descarga'), 10) || 12,
                serviciosEnvio: serviciosEnvio,
                serviciosDescarga: serviciosDescarga,
                avisarNovedades: porId('conf-auto-avisar').checked
            }
        };
    }

    // ---------------------------------------------------------------- Acciones

    /** Ejecuta una accion evitando dobles pulsaciones y mostrando el resultado. */
    function ejecutar(accion) {
        if (ocupado) { return Promise.resolve(); }
        ocupado = true;
        document.body.style.cursor = 'progress';
        return accion().catch(function (e) {
            mostrarMensaje(t('Conf_Error_Accion', e.message), 'error');
        }).then(function () {
            ocupado = false;
            document.body.style.cursor = '';
        });
    }

    function guardarAjustes() {
        return ejecutar(function () {
            return ConfComun.pedir(API + '/ajustes', 'PUT', recogerAjustes()).then(function (r) {
                if (!r.ok) { mostrarMensaje(t('Conf_Error_Accion', ConfComun.mensajeDe(r)), 'error'); return null; }
                mostrarMensaje(t('Conf_Config_Guardada'), 'ok');
                return cargarTodo();
            });
        });
    }

    function guardarSecreto(servicio, nombre, idCampo) {
        const campo = porId(idCampo);
        const secreto = campo.value;
        return ejecutar(function () {
            // Primero se guardan los ajustes: la credencial se asocia al usuario/correo configurado.
            return ConfComun.pedir(API + '/ajustes', 'PUT', recogerAjustes()).then(function (ra) {
                if (!ra.ok) { throw new Error(ConfComun.mensajeDe(ra)); }
                return ConfComun.pedir(API + '/credenciales/' + servicio, 'PUT', { nombre: nombre, secreto: secreto });
            }).then(function (r) {
                campo.value = '';
                if (!r.ok) { mostrarMensaje(t('Conf_Error_Accion', ConfComun.mensajeDe(r)), 'error'); return null; }
                mostrarMensaje(t('Conf_Credencial_OK'), 'ok');
                return cargarTodo();
            });
        });
    }

    function eliminarCredenciales(servicio) {
        if (!window.confirm(t('Conf_Confirmar_Eliminar'))) { return Promise.resolve(); }
        return ejecutar(function () {
            return ConfComun.pedir(API + '/credenciales/' + servicio, 'DELETE').then(function (r) {
                mostrarMensaje(r.ok ? ConfComun.mensajeDe(r) : t('Conf_Error_Accion', ConfComun.mensajeDe(r)), r.ok ? 'ok' : 'error');
                return r.ok ? cargarTodo() : null;
            });
        });
    }

    function probar(servicio) {
        return ejecutar(function () {
            return ConfComun.pedir(API + '/probar/' + servicio, 'POST').then(function (r) {
                if (!r.ok) { mostrarMensaje(t('Conf_Error_Accion', ConfComun.mensajeDe(r)), 'error'); return; }
                if (r.datos.correcto) {
                    mostrarMensaje(t('Conf_Servicio_' + servicio) + ': ' + t('Conf_Prueba_OK'), 'ok');
                } else {
                    mostrarMensaje(t('Conf_Servicio_' + servicio) + ': ' + r.datos.problemas.join(' '), 'aviso');
                }
            });
        });
    }

    function vistaPrevia(servicio) {
        return ejecutar(function () {
            return ConfComun.pedir(API + '/vista-previa/' + servicio).then(function (r) {
                if (!r.ok) { mostrarMensaje(t('Conf_Error_Accion', ConfComun.mensajeDe(r)), 'error'); return; }
                const d = r.datos;
                porId('conf-vista').hidden = false;
                porId('conf-vista-resumen').textContent =
                    t('Conf_Servicio_' + servicio) + ' — ' + t('Conf_Vista_Resumen', d.paraEnviar, d.yaEnviados, d.totalIncidencias);
                const lista = porId('conf-vista-incidencias');
                limpiarElemento(lista);
                if (d.incidencias.length === 0) {
                    lista.appendChild(crear('li', 'conf-vacio', t('Conf_Vacio_Incidencias')));
                }
                d.incidencias.forEach(function (i) {
                    lista.appendChild(crear('li', null, '⚠ ' + i.mensaje));
                });
            });
        });
    }

    function enviar(servicio) {
        if (!window.confirm(t('Conf_Confirmar_Enviar', t('Conf_Servicio_' + servicio)))) { return Promise.resolve(); }
        return ejecutar(function () {
            return ConfComun.pedir(API + '/enviar/' + servicio, 'POST').then(function (r) {
                const d = r.datos || {};
                if (r.status === 409 || r.status === 503) {
                    mostrarMensaje(d.mensaje || t('Conf_Error_Accion', 'HTTP ' + r.status), 'aviso');
                } else if (!r.ok) {
                    mostrarMensaje(t('Conf_Error_Accion', ConfComun.mensajeDe(r)), 'error');
                } else {
                    mostrarMensaje(t('Conf_Env_Resumen', d.enviados, d.rechazados, d.pendientes) + (d.mensaje ? ' — ' + d.mensaje : ''), d.rechazados > 0 ? 'aviso' : 'ok');
                }
                return cargarTodo();
            });
        });
    }

    function descargar(servicio) {
        return ejecutar(function () {
            return ConfComun.pedir(API + '/descargar/' + servicio, 'POST').then(function (r) {
                if (!r.ok) { mostrarMensaje(t('Conf_Error_Accion', ConfComun.mensajeDe(r)), 'error'); return null; }
                const d = r.datos;
                mostrarMensaje(t('Conf_Desc_Resumen', d.descargadas, d.nuevasConfirmadas, d.yaConfirmadas, d.ignoradas, d.duplicadas), 'ok');
                return cargarTodo();
            });
        });
    }

    // ---------------------------------------------------------------- Papel y avisos

    function pintarPapel(datos) {
        porId('conf-papel-total-enviar').textContent = '(' + datos.totalPorEnviar + ')';
        porId('conf-papel-total-recibir').textContent = '(' + datos.totalPorRecibir + ')';
        llenarListaPapel('conf-papel-enviar', datos.porEnviar, 'enviada', 'Conf_Btn_MarcarEnviada');
        llenarListaPapel('conf-papel-recibir', datos.porRecibir, 'recibida', 'Conf_Btn_MarcarRecibida');
    }

    function llenarListaPapel(id, contactos, accion, claveBoton) {
        const lista = porId(id);
        limpiarElemento(lista);
        if (!contactos || contactos.length === 0) {
            lista.appendChild(crear('li', 'conf-vacio', t('Conf_Vacio_Papel')));
            return;
        }
        contactos.slice(0, 50).forEach(function (c) {
            const li = crear('li', 'conf-papel-item');
            li.appendChild(crear('span', 'dato-radio', c.fechaHora + ' ' + c.indicativo + ' ' + c.banda + ' ' + c.modo));
            li.appendChild(boton(t(claveBoton), function () { marcarPapel(c.id, accion); }));
            lista.appendChild(li);
        });
    }

    function marcarPapel(id, accion) {
        return ejecutar(function () {
            return ConfComun.pedir(API + '/qsl-papel/' + encodeURIComponent(id) + '/' + accion, 'POST').then(function (r) {
                mostrarMensaje(r.ok ? t('Conf_Papel_Marcada') : t('Conf_Error_Accion', ConfComun.mensajeDe(r)), r.ok ? 'ok' : 'error');
                return cargarTodo();
            });
        });
    }

    function pintarAvisos(avisos) {
        const lista = porId('conf-avisos');
        limpiarElemento(lista);
        if (avisos.length === 0) {
            lista.appendChild(crear('li', 'conf-vacio', t('Conf_Vacio_Avisos')));
            return;
        }
        const simbolos = { Informacion: 'ℹ', Advertencia: '⚠', Error: '✖' };
        avisos.forEach(function (a) {
            const li = crear('li', 'conf-aviso-item conf-nivel-' + a.nivel.toLowerCase());
            const fecha = new Date(a.fecha);
            li.textContent = (simbolos[a.nivel] || '') + ' ' + (isNaN(fecha.getTime()) ? '' : fecha.toLocaleString() + ' — ') + a.mensaje;
            lista.appendChild(li);
        });
    }

    function marcarAvisosLeidos() {
        return ejecutar(function () {
            return ConfComun.pedir(API + '/avisos/leidos', 'POST').then(function () { return cargarTodo(); });
        });
    }

    // ---------------------------------------------------------------- Arranque

    function init() {
        if (!porId('conf-raiz')) { return; }

        porId('conf-reintentar').addEventListener('click', cargarTodo);
        porId('conf-guardar-ajustes').addEventListener('click', guardarAjustes);
        porId('conf-anadir-ubicacion').addEventListener('click', function () { anadirFilaUbicacion('', ''); });
        porId('conf-leer-avisos').addEventListener('click', marcarAvisosLeidos);

        document.querySelectorAll('[data-conf-guardar-secreto]').forEach(function (b) {
            b.addEventListener('click', function () {
                guardarSecreto(b.getAttribute('data-conf-guardar-secreto'), b.getAttribute('data-conf-nombre'), b.getAttribute('data-conf-campo'));
            });
        });
        document.querySelectorAll('[data-conf-eliminar]').forEach(function (b) {
            b.addEventListener('click', function () { eliminarCredenciales(b.getAttribute('data-conf-eliminar')); });
        });

        cargarTodo();
    }

    return { init: init, cargar: cargarTodo, servicios: SERVICIOS };
})();

document.addEventListener('DOMContentLoaded', Confirmaciones.init);
