'use strict';

/**
 * Transporte remoto de la pantalla de radio de la Web: cada operacion es un comando por el relay SignalR (/hubs/relay-rig)
 * hacia la aplicacion de casa, que valida con listas blancas, audita y deja todo perfil nuevo o editado PENDIENTE de aprobacion
 * en el PC de casa. No existe ninguna orden para aprobar desde aqui.
 */
const TransporteRemotoRig = (function () {
    // Valores numericos de TipoComandoRig (un test los fija: no se renumera nada, solo se anade al final).
    const TIPOS = {
        Conectar: 5, Desconectar: 6, ListarCatalogo: 10, ListarPerfiles: 11, GuardarPerfil: 12, EliminarPerfil: 13,
        ActivarPerfil: 14, ProbarCat: 15, ProbarPtt: 16, ObtenerEstadoControlRig: 17, ListarPuertos: 20, ProponerPerfil: 21
    };
    const TIEMPO_MAXIMO_MS = 20000;

    let conexion = null;
    let disponible = false;
    let alCambiar = null;
    let listo = null;
    let avisarListo = null;
    const pendientes = new Map();

    function usuarioId() {
        const campo = document.getElementById('usuarioId');
        return campo ? campo.value : '';
    }

    function resultado(ok, codigo, datos, mensaje, codigoMensaje) {
        return { ok: ok, codigo: codigo, datos: datos, mensaje: mensaje || '', codigoMensaje: codigoMensaje || '' };
    }

    function desdeRespuesta(r) {
        let datos = r.datos || null;
        if (datos && typeof datos.json === 'string') {
            try { datos = JSON.parse(datos.json); } catch (e) { datos = null; }
        }
        return resultado(!!r.exitoso, r.codigoHttp || (r.exitoso ? 200 : 500), datos, r.mensajeError, r.codigoMensaje);
    }

    function iniciar() {
        listo = new Promise(function (resolver) { avisarListo = resolver; });

        conexion = new signalR.HubConnectionBuilder()
            .withUrl('/hubs/relay-rig')
            .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
            .configureLogging(signalR.LogLevel.Warning)
            .build();

        conexion.on('RecibirRespuestaComando', function (respuesta) {
            const espera = pendientes.get(respuesta.comandoId);
            if (espera) {
                pendientes.delete(respuesta.comandoId);
                clearTimeout(espera.temporizador);
                espera.resolver(desdeRespuesta(respuesta));
            }
        });

        conexion.on('RecibirConexionServicio', function (conectado) {
            disponible = !!conectado;
            avisarListo();
            if (alCambiar) { alCambiar(disponible); }
        });

        conexion.onclose(function () {
            disponible = false;
            if (alCambiar) { alCambiar(false); }
            setTimeout(arrancar, 5000);
        });

        arrancar();
        // Si el servidor no informa de la disponibilidad, se sigue adelante pasados 5 s.
        setTimeout(function () { avisarListo(); }, 5000);
    }

    function arrancar() {
        conexion.start().catch(function () { setTimeout(arrancar, 5000); });
    }

    function enviar(tipo, payload) {
        return listo.then(function () {
            if (!disponible || !conexion || conexion.state !== signalR.HubConnectionState.Connected) {
                return resultado(false, 503, null, RigI18n.t('Rig_RadioNoDisponible'), 'radio_no_disponible');
            }

            const id = crypto.randomUUID();
            const comando = { id: id, tipo: TIPOS[tipo], usuarioId: usuarioId(), payload: payload || {}, fechaCreacion: new Date().toISOString() };

            return new Promise(function (resolver) {
                const temporizador = setTimeout(function () {
                    pendientes.delete(id);
                    resolver(resultado(false, 503, null, RigI18n.t('Rig_Msg_SinConexion'), 'sin_conexion'));
                }, TIEMPO_MAXIMO_MS);
                pendientes.set(id, { resolver: resolver, temporizador: temporizador });

                conexion.invoke('EnviarComando', comando).catch(function (err) {
                    pendientes.delete(id);
                    clearTimeout(temporizador);
                    resolver(resultado(false, 503, null, (err && err.message ? err.message : String(err)).replace(/^.*HubException: /, ''), 'sin_conexion'));
                });
            });
        });
    }

    iniciar();

    return {
        esLocal: false,
        alCambiarDisponibilidad: function (callback) { alCambiar = callback; },
        catalogo: function () { return enviar('ListarCatalogo'); },
        puertos: function () { return enviar('ListarPuertos'); },
        perfiles: function () { return enviar('ListarPerfiles'); },
        estado: function () { return enviar('ObtenerEstadoControlRig'); },
        proponer: function (idHamlib, nombre, modeloNativo) {
            const payload = { idHamlib: String(idHamlib), nombre: nombre || '' };
            if (modeloNativo) { payload.modeloNativo = modeloNativo; }
            return enviar('ProponerPerfil', payload);
        },
        guardar: function (perfil) { return enviar('GuardarPerfil', { perfil: JSON.stringify(perfil) }); },
        eliminar: function (id, confirmado) { return enviar('EliminarPerfil', { perfilId: id, confirmado: confirmado ? 'true' : 'false' }); },
        activar: function (id, confirmado) { return enviar('ActivarPerfil', { perfilId: id, confirmado: confirmado ? 'true' : 'false' }); },
        desconectar: function () { return enviar('Desconectar'); },
        probarCat: function (perfil) { return enviar('ProbarCat', { perfilId: perfil.id }); },
        probarPtt: function (perfil) { return enviar('ProbarPtt', { perfilId: perfil.id }); }
    };
})();

document.addEventListener('DOMContentLoaded', function () {
    const raiz = document.getElementById('rig-raiz');
    if (raiz) { RadioConfigUi.montar(raiz, TransporteRemotoRig); }
});
