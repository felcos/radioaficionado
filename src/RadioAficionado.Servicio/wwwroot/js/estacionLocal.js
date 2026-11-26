'use strict';

/**
 * Pantalla local de la estacion compartida (PC de casa). Habla solo con la API del propio Servicio: funciona sin internet.
 * Las acciones que cambian privilegios o cortan llevan el token de sesion local (solo lo recibe esta pagina, servida a este mismo equipo).
 */
const EstacionLocal = (function () {
    const API = '/api/estacion-compartida';
    const INTERVALO_MS = 3000;
    const PRESENCIA_MS = 15000;

    let textos = {};

    function el(id) {
        return document.getElementById(id);
    }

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
                return { ok: resp.ok, datos: datos };
            });
        }, function () {
            return { ok: false, datos: null, sinConexion: true };
        });
    }

    function aviso(texto, error) {
        const caja = el('estl-aviso');
        caja.textContent = texto;
        caja.className = 'estl-aviso ' + (error ? 'estl-error' : 'estl-ok');
    }

    function pastilla(texto, clase) {
        const span = document.createElement('span');
        span.className = 'estl-pastilla ' + clase;
        span.textContent = texto;
        return span;
    }

    function boton(texto, clase, accion) {
        const b = document.createElement('button');
        b.type = 'button';
        b.className = clase;
        b.textContent = texto;
        b.addEventListener('click', accion);
        return b;
    }

    function accionar(ruta, metodo, cuerpo) {
        return pedir(ruta, metodo, cuerpo, true).then(function (r) {
            aviso(r.ok ? textos.hecho : (r.sinConexion ? textos.sinConexion : textos.error), !r.ok);
            refrescar();
        });
    }

    function rellenar(idLista, idVacio, filas) {
        const lista = el(idLista);
        lista.replaceChildren();
        filas.forEach(function (f) { lista.appendChild(f); });
        el(idVacio).hidden = filas.length > 0;
    }

    function pintar(estado) {
        const caja = el('estl-estado');
        caja.replaceChildren();
        caja.appendChild(pastilla(estado.habilitada ? textos.compartida : textos.noCompartida, estado.habilitada ? 'estl-ok' : 'estl-error'));
        caja.appendChild(pastilla(estado.estricto ? textos.estricto : textos.noEstricto, estado.estricto ? 'estl-ok' : 'estl-aviso'));
        if (estado.corte) { caja.appendChild(pastilla(estado.corteLocal ? textos.corteLocal : textos.corteActivo, 'estl-error')); }
        caja.appendChild(pastilla(estado.propietarioPresente ? textos.presente : textos.ausente, estado.propietarioPresente ? 'estl-ok' : 'estl-aviso'));
        if (estado.firmaInvalida) { aviso(textos.firmaInvalida, true); }

        rellenar('estl-pendientes', 'estl-pendientes-vacio', (estado.pendientes || []).map(function (p) {
            const li = document.createElement('li');
            const nombre = document.createElement('strong');
            nombre.textContent = p.indicativo || p.usuarioId;
            li.appendChild(nombre);
            li.appendChild(document.createTextNode(' ' + p.rol + ' - ' + textos.permisos + ' ' + (p.permisos || []).join(', ')));
            li.appendChild(boton(textos.aprobar, 'btn-principal', function () { accionar('/aprobar/' + encodeURIComponent(p.usuarioId), 'POST'); }));
            li.appendChild(boton(textos.bloquear, 'btn-peligro', function () { accionar('/bloquear/' + encodeURIComponent(p.usuarioId), 'POST'); }));
            return li;
        }));

        rellenar('estl-miembros', 'estl-miembros-vacio', (estado.miembros || []).map(function (m) {
            const li = document.createElement('li');
            const nombre = document.createElement('strong');
            nombre.textContent = m.indicativo || m.usuarioId;
            li.appendChild(nombre);
            li.appendChild(document.createTextNode(' ' + m.rol + ' ' + m.estado + (m.conectado ? ' - ' + textos.conectado : '')));
            li.appendChild(boton(textos.retirar, 'btn-secundario', function () { accionar('/retirar/' + encodeURIComponent(m.usuarioId), 'POST'); }));
            li.appendChild(boton(textos.bloquear, 'btn-peligro', function () { accionar('/bloquear/' + encodeURIComponent(m.usuarioId), 'POST'); }));
            return li;
        }));

        rellenar('estl-bloqueados', 'estl-bloqueados-vacio', (estado.bloqueados || []).map(function (id) {
            const li = document.createElement('li');
            li.appendChild(document.createTextNode(id + ' '));
            li.appendChild(boton(textos.desbloquear, 'btn-secundario', function () { accionar('/desbloquear/' + encodeURIComponent(id), 'POST'); }));
            return li;
        }));

        const turno = estado.turno || {};
        el('estl-titular').textContent = turno.titular ? turno.titular + (turno.suspendido ? ' (' + textos.suspendido + ')' : '') : textos.libre;
        el('estl-cola').textContent = String((turno.cola || []).length);
    }

    function refrescar() {
        pedir('/estado').then(function (r) {
            if (r.ok && r.datos) { pintar(r.datos); } else if (r.sinConexion) { aviso(textos.sinConexion, true); }
        });
    }

    function iniciar() {
        if (!el('estl-raiz')) { return; }
        try { textos = JSON.parse(el('estl-textos').textContent || '{}'); } catch (e) { textos = {}; }
        el('estl-corte').addEventListener('click', function () {
            if (window.confirm(textos.confirmarCorte)) { accionar('/corte', 'POST', { activo: true }); }
        });
        el('estl-levantar').addEventListener('click', function () { accionar('/corte', 'POST', { activo: false }); });
        el('estl-tomar').addEventListener('click', function () { accionar('/tomar-radio', 'POST'); });
        el('estl-devolver').addEventListener('click', function () { accionar('/devolver-radio', 'POST'); });
        refrescar();
        setInterval(refrescar, INTERVALO_MS);
        // Mientras esta pantalla esta abierta, el propietario esta presente (modo estricto).
        pedir('/presencia', 'POST');
        setInterval(function () { pedir('/presencia', 'POST'); }, PRESENCIA_MS);
    }

    return { iniciar: iniciar };
})();

document.addEventListener('DOMContentLoaded', EstacionLocal.iniciar);
