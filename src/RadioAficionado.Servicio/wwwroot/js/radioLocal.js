'use strict';

/**
 * Transporte local de la pantalla de radio: API REST del propio Servicio (loopback).
 * Los textos salen del nodo JSON "rig-textos" (recursos es/en del Servicio) y definen RigI18n.
 * La aprobacion de perfiles lleva ademas el token de sesion local (solo lo recibe esta pagina, servida a este mismo equipo).
 */
const RigI18n = (function () {
    let textos = null;

    function cargar() {
        if (textos !== null) { return textos; }
        textos = {};
        const nodo = document.getElementById('rig-textos');
        if (nodo) {
            try { textos = JSON.parse(nodo.textContent || '{}'); } catch (e) { textos = {}; }
        }
        return textos;
    }

    /** Devuelve el texto de la clave sustituyendo {0}, {1}... por los argumentos. */
    function t(clave) {
        const mapa = cargar();
        let texto = Object.prototype.hasOwnProperty.call(mapa, clave) ? mapa[clave] : clave;
        for (let i = 1; i < arguments.length; i++) {
            texto = texto.split('{' + (i - 1) + '}').join(String(arguments[i]));
        }
        return texto;
    }

    return { t: t };
})();

const TransporteLocalRig = (function () {
    const API = '/api/control-rig';

    function token() {
        const meta = document.querySelector('meta[name="ra-token-local"]');
        return meta ? meta.getAttribute('content') || '' : '';
    }

    function pedir(ruta, metodo, cuerpo, conToken) {
        const cabeceras = { 'X-Panel-Rig': '1' };
        const opciones = { method: metodo || 'GET', headers: cabeceras };
        if (cuerpo !== undefined) {
            cabeceras['Content-Type'] = 'application/json';
            opciones.body = JSON.stringify(cuerpo);
        }
        if (conToken) { cabeceras['X-Token-Sesion-Local'] = token(); }

        return fetch(API + ruta, opciones).then(function (resp) {
            return resp.text().then(function (texto) {
                let datos = null;
                try { datos = texto ? JSON.parse(texto) : null; } catch (e) { datos = null; }
                return {
                    ok: resp.ok,
                    codigo: resp.status,
                    datos: datos,
                    mensaje: datos && datos.mensaje ? datos.mensaje : '',
                    codigoMensaje: datos && datos.codigoMensaje ? datos.codigoMensaje : ''
                };
            });
        }, function () {
            return { ok: false, codigo: 0, datos: null, mensaje: RigI18n.t('Rig_Msg_SinConexion'), codigoMensaje: 'sin_conexion' };
        });
    }

    return {
        esLocal: true,
        catalogo: function (forzar) { return pedir('/catalogo?forzar=' + (forzar ? 'true' : 'false')); },
        puertos: function () { return pedir('/puertos'); },
        perfiles: function () { return pedir('/perfiles'); },
        estado: function () { return pedir('/estado'); },
        proponer: function (idHamlib, nombre, modeloNativo) { return pedir('/proponer', 'POST', { idHamlib: idHamlib, nombre: nombre, modeloNativo: modeloNativo }); },
        guardar: function (perfil) { return pedir('/perfiles', 'PUT', perfil); },
        eliminar: function (id, confirmado) { return pedir('/perfiles/' + encodeURIComponent(id) + '?confirmado=' + (confirmado ? 'true' : 'false'), 'DELETE'); },
        activar: function (id, confirmado) { return pedir('/perfiles/' + encodeURIComponent(id) + '/activar?confirmado=' + (confirmado ? 'true' : 'false'), 'POST'); },
        aprobar: function (id) { return pedir('/perfiles/' + encodeURIComponent(id) + '/aprobar', 'POST', undefined, true); },
        desconectar: function () { return pedir('/desconectar', 'POST'); },
        respaldo: function () { return pedir('/respaldo', 'POST'); },
        probarCat: function (perfil) { return pedir('/probar-cat', 'POST', perfil); },
        // La prueba de PTT transmite de verdad: pasa por la ruta nueva, que exige el token de sesion local.
        probarPtt: function (perfil) { return pedir('/ptt/probar', 'POST', { perfil: perfil, enSeco: false }, true); },
        diagnostico: function () { return pedir('/diagnostico'); },
        auditoria: function () { return pedir('/auditoria'); },
        compartir: function () { return pedir('/compartir'); },
        establecerCompartir: function (habilitado, puerto) { return pedir('/compartir', 'PUT', { habilitado: habilitado, puerto: puerto }); },
        exportar: function () { return pedir('/exportar'); },
        importar: function (texto) { return pedir('/importar', 'POST', { json: texto }); },
        // PTT por tarjeta y por pin (PRP ptt-gpio-cm108): metodos disponibles, dispositivos, prueba, bloqueo, avisos e historial.
        ptt: {
            metodos: function () { return pedir('/ptt/metodos'); },
            dispositivos: function (todos) { return pedir('/ptt/dispositivos?todos=' + (todos ? 'true' : 'false'), 'GET', undefined, true); },
            probar: function (perfil, enSeco) { return pedir('/ptt/probar', 'POST', { perfil: perfil, enSeco: !!enSeco }, true); },
            estado: function () { return pedir('/ptt/estado'); },
            avisos: function (desde) { return pedir('/ptt/avisos?desde=' + (desde || 0)); },
            bloqueo: function (bloqueado) { return pedir('/ptt/bloqueo', 'PUT', { bloqueado: !!bloqueado }, true); },
            confirmarArranque: function () { return pedir('/ptt/confirmar-arranque', 'POST', undefined, true); },
            historial: function () { return pedir('/ptt/historial?maximo=100'); },
            exportarHistorial: function () { return pedir('/ptt/historial/exportar'); }
        }
    };
})();

document.addEventListener('DOMContentLoaded', function () {
    const raiz = document.getElementById('rig-raiz');
    if (raiz) { RadioConfigUi.montar(raiz, TransporteLocalRig); }
});
