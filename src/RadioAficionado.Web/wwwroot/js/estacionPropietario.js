'use strict';

/**
 * Panel del propietario de la estacion compartida: avisos en directo (entradas, aprobaciones pendientes, cuotas agotadas,
 * protecciones activadas y caducidades), indicador de conexion y copia del enlace de invitacion.
 */
const EstacionPropietario = (function () {
    const CLAVES_CONEXION = {
        conectado: 'js.estacion.conexion.conectado',
        desconectado: 'js.estacion.conexion.desconectado',
        reconectando: 'js.estacion.conexion.reconectando'
    };
    const CLAVES_AVISO = {
        miembro_nuevo: 'js.estacion.avisoProp.miembro_nuevo',
        aprobacion_pendiente: 'js.estacion.avisoProp.aprobacion_pendiente',
        cuota_agotada: 'js.estacion.avisoProp.cuota_agotada',
        proteccion_swr: 'js.estacion.avisoProp.proteccion_swr',
        licencia_caducada: 'js.estacion.avisoProp.licencia_caducada',
        licencia_caduca_pronto: 'js.estacion.avisoProp.licencia_caduca_pronto',
        invitacion_caduca_pronto: 'js.estacion.avisoProp.invitacion_caduca_pronto'
    };
    const CLAVE_AVISO_GENERICO = 'js.estacion.aviso.generico';

    let conexion = null;

    function el(id) {
        return document.getElementById(id);
    }

    function ponerConexion(estado) {
        const pastilla = el('est-conexion');
        if (!pastilla) { return; }
        pastilla.dataset.estado = estado;
        pastilla.textContent = RA.i18n.t(CLAVES_CONEXION[estado] || CLAVES_CONEXION.desconectado);
    }

    function mostrarAviso(aviso) {
        const caja = el('est-avisos');
        if (!caja) { return; }
        const div = document.createElement('div');
        div.className = 'alert alert-info';
        // Seguridad: el texto sale del diccionario; los datos del servidor solo rellenan marcadores como texto.
        div.textContent = RA.i18n.t(CLAVES_AVISO[aviso.codigo] || CLAVE_AVISO_GENERICO, aviso.datos || {});
        caja.prepend(div);
        while (caja.children.length > 8) { caja.removeChild(caja.lastChild); }
    }

    function enlazarCopiar() {
        document.querySelectorAll('[data-copiar]').forEach(function (boton) {
            boton.addEventListener('click', function () {
                const destino = document.querySelector(boton.dataset.copiar);
                if (destino && navigator.clipboard) {
                    navigator.clipboard.writeText(destino.textContent.trim());
                }
            });
        });
    }

    function iniciar() {
        if (!el('est-panel')) { return; }
        enlazarCopiar();
        conexion = new signalR.HubConnectionBuilder()
            .withUrl('/hubs/relay-rig')
            .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
            .configureLogging(signalR.LogLevel.Warning)
            .build();
        conexion.on('RecibirAvisoEstacion', mostrarAviso);
        conexion.on('RecibirConexionServicio', function (conectado) { ponerConexion(conectado ? 'conectado' : 'desconectado'); });
        conexion.onreconnecting(function () { ponerConexion('reconectando'); });
        conexion.onclose(function () { ponerConexion('desconectado'); });
        conexion.start().catch(function () { ponerConexion('desconectado'); });
    }

    return { iniciar: iniciar };
})();

document.addEventListener('DOMContentLoaded', EstacionPropietario.iniciar);
