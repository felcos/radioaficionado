'use strict';

/**
 * Seguimiento de satelites: pasos, Doppler automatico, rotor, alertas, ajustes y autodiagnostico.
 * Los textos salen del diccionario i18n de la pagina (seg-textos); los colores, de los tokens del tema (--tema-*).
 * Las ordenes (iniciar, pausar, emergencia...) viajan por la API local con la cabecera del panel; el hub es solo de lectura.
 */
const Seguimiento = (function () {
    let textos = {};
    let catalogo = [];
    let ajustes = null;
    let estado = null;
    let estadoPrevio = null;
    let pasoActivo = null;
    let traza = null;
    let mapa = null;
    let capaTraza = null;
    let marcador = null;
    let huella = null;
    let ultimoLocutor = 0;
    let conexion = null;

    function el(id) { return document.getElementById(id); }

    function cargarTextos() {
        const nodo = el('seg-textos');
        if (nodo) {
            try { textos = JSON.parse(nodo.textContent || '{}'); } catch (e) { textos = {}; }
        }
    }

    /** Devuelve el texto de la clave sustituyendo {0}, {1}... por los argumentos. */
    function t(clave) {
        let texto = Object.prototype.hasOwnProperty.call(textos, clave) ? textos[clave] : clave;
        for (let i = 1; i < arguments.length; i++) {
            texto = texto.split('{' + (i - 1) + '}').join(String(arguments[i]));
        }
        return texto;
    }

    function tieneTexto(clave) { return Object.prototype.hasOwnProperty.call(textos, clave); }

    function pedir(url, metodo, cuerpo) {
        const opciones = { method: metodo || 'GET', headers: { 'X-Panel-Rig': '1' } };
        if (cuerpo !== undefined) {
            opciones.headers['Content-Type'] = 'application/json';
            opciones.body = JSON.stringify(cuerpo);
        }
        return fetch(url, opciones).then(function (resp) {
            return resp.text().then(function (texto) {
                let datos = null;
                try { datos = texto ? JSON.parse(texto) : null; } catch (e) { datos = null; }
                return { ok: resp.ok, status: resp.status, datos: datos };
            });
        });
    }

    function textoError(respuesta) {
        const datos = respuesta && respuesta.datos ? respuesta.datos : {};
        const codigo = datos.codigo || '';
        const detalle = datos.detalle !== undefined && datos.detalle !== null ? datos.detalle : (datos.campos ? datos.campos.join(', ') : '');
        const clave = 'Seg_Err_' + codigo;
        if (tieneTexto(clave)) { return t(clave, detalle); }
        return t('Seg_Err_otro', codigo || respuesta.status);
    }

    function mensaje(texto, tipo) {
        const nodo = el('seg-mensaje');
        nodo.className = 'ra-estado ra-estado--' + (tipo || 'info') + ' seg-mensaje';
        nodo.textContent = texto;
        nodo.hidden = !texto;
    }

    function fmt(valor, decimales) {
        return Number(valor).toLocaleString(document.documentElement.lang || undefined, { minimumFractionDigits: decimales, maximumFractionDigits: decimales });
    }

    function fmtHz(hz) {
        return t('Seg_Hz', Number(hz).toLocaleString(document.documentElement.lang || undefined));
    }

    function fmtDuracion(segundos) {
        const s = Math.max(0, Math.round(segundos));
        return t('Seg_MinSeg', Math.floor(s / 60), s % 60);
    }

    function color(token, respaldo) {
        const valor = getComputedStyle(document.documentElement).getPropertyValue(token).trim();
        return valor || respaldo;
    }

    // ------------------------------------------------------------------ carga inicial

    function init() {
        cargarTextos();
        el('seg-btn-pausar').addEventListener('click', function () { orden('pausar'); });
        el('seg-btn-reanudar').addEventListener('click', function () { orden('reanudar'); });
        el('seg-btn-detener').addEventListener('click', function () { orden('detener'); });
        el('seg-btn-emergencia').addEventListener('click', emergencia);
        el('seg-btn-ajustar').addEventListener('click', ajustarBajada);
        el('seg-btn-pasos').addEventListener('click', cargarPasos);
        el('seg-btn-imprimir').addEventListener('click', function () { window.print(); });
        el('seg-btn-diagnostico').addEventListener('click', autodiagnostico);
        el('seg-btn-guardar').addEventListener('click', guardarAjustes);
        el('seg-btn-exportar').addEventListener('click', exportarAjustes);
        el('seg-importar-archivo').addEventListener('change', importarAjustes);
        el('seg-btn-fav').addEventListener('click', anadirFavorito);
        el('seg-btn-rotor-probar').addEventListener('click', probarRotor);
        el('seg-btn-zona').addEventListener('click', confirmarZona);
        el('seg-btn-tle-actualizar').addEventListener('click', actualizarElementos);
        el('seg-tle-archivo').addEventListener('change', importarElementos);
        el('seg-a-automatico').addEventListener('change', avisarAutomatico);
        el('seg-f-satelite').addEventListener('change', function () { alElegirSatelite(); cargarPasos(); });
        ['seg-f-elev', 'seg-f-horas', 'seg-f-desde', 'seg-f-hasta', 'seg-f-dia', 'seg-f-alta'].forEach(function (id) {
            el(id).addEventListener('change', cargarPasos);
        });
        document.addEventListener('keydown', atajos);

        pintarEstado(null);
        conectarHub();
        Promise.all([cargarCatalogo(), cargarAjustes()]).then(function () {
            cargarPasos();
            cargarEstado();
            cargarAlertas();
            cargarResumenes();
        });
        setInterval(cargarAlertas, 15000);
        setInterval(function () { if (!estado || estado.estado === 'inactivo' || estado.estado === 'finalizado') { cargarPasos(); } }, 120000);
    }

    function conectarHub() {
        if (typeof signalR === 'undefined') { pintarConexion('desconectado'); return; }
        conexion = new signalR.HubConnectionBuilder()
            .withUrl('/hubs/seguimiento')
            .withAutomaticReconnect([0, 1000, 3000, 5000, 10000, 15000])
            .build();
        conexion.on('EstadoSeguimiento', function (datos) { pintarEstado(datos); });
        conexion.on('AlertaPaso', function (alerta) { alAlerta(alerta); });
        conexion.onreconnecting(function () { pintarConexion('reconectando'); });
        conexion.onreconnected(function () { pintarConexion('conectado'); cargarEstado(); });
        conexion.onclose(function () { pintarConexion('desconectado'); setTimeout(arrancarHub, 5000); });
        arrancarHub();
    }

    function arrancarHub() {
        conexion.start().then(function () { pintarConexion('conectado'); }).catch(function () {
            pintarConexion('desconectado');
            setTimeout(arrancarHub, 5000);
        });
    }

    function pintarConexion(modo) {
        const nodo = el('seg-conexion');
        const mapaClases = { conectado: ['Seg_Conexion_Conectado', 'correcto'], reconectando: ['Seg_Conexion_Reconectando', 'aviso'], desconectado: ['Seg_Conexion_Desconectado', 'error'] };
        const par = mapaClases[modo] || mapaClases.desconectado;
        nodo.className = 'ra-estado ra-estado--' + par[1];
        nodo.textContent = t(par[0]);
    }

    function cargarCatalogo() {
        return pedir('/api/satelites/catalogo').then(function (r) {
            if (!r.ok || !r.datos) { return; }
            catalogo = r.datos.satelites || [];
            const filtro = el('seg-f-satelite');
            const favorito = el('seg-fav-satelite');
            filtro.innerHTML = '';
            favorito.innerHTML = '';
            const todos = document.createElement('option');
            todos.value = '';
            todos.textContent = t('Seg_F_Todos');
            filtro.appendChild(todos);
            catalogo.forEach(function (s) {
                [filtro, favorito].forEach(function (lista) {
                    const o = document.createElement('option');
                    o.value = String(s.norad);
                    o.textContent = s.nombre;
                    lista.appendChild(o);
                });
            });
            alElegirSatelite();
        });
    }

    function alElegirSatelite() {
        const norad = parseInt(el('seg-f-satelite').value, 10);
        const lista = el('seg-o-transpondedor');
        lista.innerHTML = '';
        const recomendado = document.createElement('option');
        recomendado.value = '';
        recomendado.textContent = t('Seg_O_Recomendado');
        lista.appendChild(recomendado);
        const sat = catalogo.find(function (s) { return s.norad === norad; });
        el('seg-elementos-estado').textContent = '';
        if (sat) {
            sat.transpondedores.forEach(function (tr) {
                const o = document.createElement('option');
                o.value = tr.nombre;
                o.textContent = tr.nombre + (tr.verificado ? '' : ' *');
                lista.appendChild(o);
            });
            if (sat.elementos) {
                let texto = t('Seg_E_Estado_' + sat.elementos.nivel);
                if (sat.elementos.dias !== null && sat.elementos.dias !== undefined) { texto += ' (' + t('Seg_E_Edad', fmt(sat.elementos.dias, 1)) + ')'; }
                el('seg-elementos-estado').textContent = texto + ' · * ' + t('Seg_E_NoVerificado');
            }
        }
    }

    // ------------------------------------------------------------------ pasos

    function paramsPasos() {
        const p = new URLSearchParams();
        const norad = el('seg-f-satelite').value;
        if (norad) { p.set('norad', norad); }
        if (el('seg-f-elev').value !== '') { p.set('elevacionMinima', el('seg-f-elev').value); }
        p.set('horas', el('seg-f-horas').value || '24');
        p.set('horaDesde', el('seg-f-desde').value || '0');
        p.set('horaHasta', el('seg-f-hasta').value || '0');
        if (el('seg-f-dia').checked) { p.set('soloDia', 'true'); }
        if (el('seg-f-alta').checked) { p.set('soloAlta', 'true'); }
        return p;
    }

    function estadoPasos(texto, esError) {
        const nodo = el('seg-pasos-estado');
        nodo.textContent = texto;
        nodo.className = 'seg-estado' + (esError ? ' seg-estado-error' : '');
        nodo.hidden = !texto;
        nodo.setAttribute('role', esError ? 'alert' : 'status');
    }

    function cargarPasos() {
        estadoPasos(t('Seg_Cargando'), false);
        el('seg-tabla-pasos').hidden = true;
        const parametros = paramsPasos();
        el('seg-btn-ics').href = '/api/satelites/pasos.ics?' + parametros.toString();
        return pedir('/api/satelites/pasos?' + parametros.toString()).then(function (r) {
            if (!r.ok || !r.datos) {
                estadoPasos(t('Seg_ErrorCarga', textoError(r)), true);
                return;
            }
            if (r.datos.requiereUbicacion) { estadoPasos(t('Seg_SinUbicacion'), true); return; }
            pintarPasos(r.datos.pases || []);
        }).catch(function (e) { estadoPasos(t('Seg_ErrorCarga', String(e)), true); });
    }

    function pintarPasos(lista) {
        const cuerpo = el('seg-pasos');
        cuerpo.innerHTML = '';
        if (lista.length === 0) {
            estadoPasos(t('Seg_SinPasos'), false);
            el('seg-tabla-pasos').hidden = true;
            return;
        }
        estadoPasos('', false);
        el('seg-tabla-pasos').hidden = false;
        lista.forEach(function (p) {
            const fila = document.createElement('tr');
            const celdas = [p.satelite, hora(p.aos), hora(p.los), p.elevacionMaxima + '°', p.direccion, fmtDuracion(p.duracionSegundos)];
            celdas.forEach(function (texto) {
                const td = document.createElement('td');
                td.textContent = texto;
                fila.appendChild(td);
            });
            const accion = document.createElement('td');
            const boton = document.createElement('button');
            boton.type = 'button';
            boton.className = 'btn btn-sm btn-outline-light';
            boton.textContent = t('Seg_Btn_SeguirPaso');
            boton.addEventListener('click', function (ev) { ev.stopPropagation(); seguir(p); });
            accion.appendChild(boton);
            fila.appendChild(accion);
            fila.addEventListener('click', function () { elegirPaso(p, fila); });
            fila.tabIndex = 0;
            fila.addEventListener('keydown', function (ev) { if (ev.key === 'Enter') { elegirPaso(p, fila); } });
            cuerpo.appendChild(fila);
        });
    }

    function hora(iso) {
        const d = new Date(iso);
        const dos = function (n) { return n < 10 ? '0' + n : String(n); };
        return dos(d.getUTCMonth() + 1) + '-' + dos(d.getUTCDate()) + ' ' + dos(d.getUTCHours()) + ':' + dos(d.getUTCMinutes()) + ':' + dos(d.getUTCSeconds());
    }

    function elegirPaso(paso, fila) {
        pasoActivo = paso;
        document.querySelectorAll('#seg-pasos tr').forEach(function (f) { f.classList.remove('seg-fila-activa'); });
        if (fila) { fila.classList.add('seg-fila-activa'); }
        cargarTraza(paso);
    }

    function cargarTraza(paso) {
        const p = new URLSearchParams({ norad: String(paso.norad), aosUtc: paso.aos, losUtc: paso.los });
        return pedir('/api/satelites/traza?' + p.toString()).then(function (r) {
            if (!r.ok || !r.datos || !r.datos.puntos) { traza = null; pintarCielo(); return; }
            traza = r.datos;
            pintarCielo();
            pintarMapa();
        });
    }

    // ------------------------------------------------------------------ ordenes

    function seguir(paso) {
        const cuerpo = {
            norad: paso.norad,
            transpondedor: el('seg-o-transpondedor').value,
            aosUtc: paso.aos,
            soloMostrar: el('seg-o-solomostrar').checked,
            simulacion: el('seg-o-simulacion').checked,
            factorSimulacion: 60,
            confirmoElementosAntiguos: el('seg-o-elementos').checked,
            confirmoZonaDespejada: false
        };
        elegirPaso(paso, null);
        return pedir('/api/seguimiento-satelites/iniciar', 'POST', cuerpo).then(function (r) {
            if (r.ok) { mensaje('', 'info'); cargarEstado(); } else { mensaje(textoError(r), 'error'); }
        });
    }

    function orden(nombre) {
        return pedir('/api/seguimiento-satelites/' + nombre, 'POST').then(function (r) {
            if (!r.ok) { mensaje(textoError(r), 'error'); } else { mensaje('', 'info'); cargarEstado(); if (nombre === 'detener') { cargarResumenes(); } }
        });
    }

    function emergencia() {
        return pedir('/api/seguimiento-satelites/emergencia', 'POST').then(function (r) {
            if (r.ok) { mensaje(t('Seg_Emergencia_Hecha'), 'aviso'); cargarEstado(); } else { mensaje(textoError(r), 'error'); }
        });
    }

    function ajustarBajada() {
        const khz = parseFloat(el('seg-ajuste-mando').value);
        if (!isFinite(khz)) { return Promise.resolve(); }
        return pedir('/api/seguimiento-satelites/bajada', 'POST', { hz: Math.round(khz * 1000) }).then(function (r) {
            if (!r.ok) { mensaje(textoError(r), 'error'); }
        });
    }

    function atajos(ev) {
        if (!ev.altKey || ev.ctrlKey || ev.metaKey) { return; }
        const tecla = ev.key.toLowerCase();
        if (tecla === 'x') { ev.preventDefault(); emergencia(); }
        else if (tecla === 'p') { ev.preventDefault(); orden('pausar'); }
        else if (tecla === 'r') { ev.preventDefault(); orden('reanudar'); }
        else if (tecla === 's' && pasoActivo) { ev.preventDefault(); seguir(pasoActivo); }
    }

    // ------------------------------------------------------------------ estado en vivo

    function cargarEstado() {
        return pedir('/api/seguimiento-satelites/estado').then(function (r) { if (r.ok && r.datos) { pintarEstado(r.datos); } });
    }

    function pintarEstado(datos) {
        estadoPrevio = estado;
        estado = datos;
        const activo = datos && datos.estado !== 'inactivo';
        el('seg-vacio').hidden = !!activo;
        el('seg-panel').hidden = !activo;
        const nombreEstado = datos ? datos.estado : 'inactivo';
        const clases = { inactivo: 'info', preparando: 'aviso', siguiendo: 'correcto', pausado: 'aviso', emergencia: 'error', finalizado: 'info' };
        const nodo = el('seg-estado');
        nodo.className = 'ra-estado ra-estado--' + (clases[nombreEstado] || 'info');
        let texto = t('Seg_Estado_' + nombreEstado);
        if (datos && datos.motivo && datos.motivo !== 'ninguno' && tieneTexto('Seg_Motivo_' + datos.motivo) && nombreEstado !== 'siguiendo') {
            texto += ': ' + t('Seg_Motivo_' + datos.motivo);
        }
        nodo.textContent = texto;

        const modo = el('seg-modo');
        modo.hidden = !(datos && (datos.soloMostrar || datos.simulacion));
        if (!modo.hidden) { modo.textContent = datos.simulacion ? t('Seg_Modo_Sim') : t('Seg_Modo_Solo'); }

        const enCurso = ['preparando', 'siguiendo'].indexOf(nombreEstado) >= 0;
        el('seg-btn-pausar').disabled = !enCurso;
        el('seg-btn-reanudar').disabled = ['pausado', 'emergencia'].indexOf(nombreEstado) < 0;
        el('seg-btn-detener').disabled = !activo || nombreEstado === 'finalizado';

        const avisos = el('seg-avisos');
        avisos.innerHTML = '';
        if (datos && datos.avisos) {
            datos.avisos.forEach(function (codigo) {
                const li = document.createElement('li');
                li.textContent = tieneTexto('Seg_Av_' + codigo) ? t('Seg_Av_' + codigo) : codigo;
                avisos.appendChild(li);
            });
        }

        if (activo) { pintarDatos(datos); }
        locutor(datos);
        sonidos(datos);
        pintarCielo();
        moverMarcador();
        if (nombreEstado === 'finalizado' && estadoPrevio && estadoPrevio.estado !== 'finalizado') { cargarResumenes(); }
    }

    function pintarDatos(d) {
        function poner(id, valor) { el(id).textContent = valor; }
        poner('seg-d-satelite', d.satelite);
        poner('seg-d-transpondedor', d.transpondedor);
        poner('seg-d-azimut', fmt(d.azimut, 1) + '°');
        poner('seg-d-elevacion', fmt(d.elevacion, 1) + '°');
        poner('seg-d-distancia', t('Seg_Km', fmt(d.distanciaKm, 0)));
        poner('seg-d-velradial', fmt(d.velocidadRadialKmS, 3) + ' km/s');
        poner('seg-d-dopplerb', fmtHz(d.dopplerBajadaHz));
        poner('seg-d-dopplers', fmtHz(d.dopplerSubidaHz));
        poner('seg-d-bajada', fmtHz(d.bajadaHz));
        poner('seg-d-subida', fmtHz(d.subidaHz));
        poner('seg-d-bajadan', fmtHz(d.bajadaNominalHz));
        poner('seg-d-subidan', fmtHz(d.subidaNominalHz));
        poner('seg-d-rotor-objetivo', d.rotorAzimutObjetivo === null || d.rotorAzimutObjetivo === undefined ? '-' : fmt(d.rotorAzimutObjetivo, 1) + '° / ' + fmt(d.rotorElevacionObjetivo, 1) + '°');
        poner('seg-d-rotor', t('Seg_Equipo_' + d.rotor));
        poner('seg-d-radio', t('Seg_Equipo_' + d.radio));
        poner('seg-d-tono', d.tonoAccesoHz ? fmt(d.tonoAccesoHz, 1) + ' Hz' : '-');
        poner('seg-d-inicio', fmtDuracion(d.segundosParaInicio));
        poner('seg-d-restante', fmtDuracion(d.segundosRestantes));
        const campo = el('seg-ajuste-mando');
        if (document.activeElement !== campo && campo.value === '') { campo.value = fmt(d.bajadaNominalHz / 1000, 2).replace(/\s/g, '').replace(',', '.'); }
    }

    function locutor(d) {
        if (!d || d.estado === 'inactivo') { return; }
        const ahora = Date.now();
        if (ahora - ultimoLocutor < 5000) { return; }
        ultimoLocutor = ahora;
        const nodo = el('seg-locutor');
        if (d.estado === 'siguiendo') { nodo.textContent = t('Seg_Locutor', d.satelite, Math.round(d.elevacion), Math.round(d.segundosRestantes)); }
        else if (d.estado === 'preparando') { nodo.textContent = t('Seg_Locutor_Espera', d.satelite, Math.round(d.segundosParaInicio)); }
    }

    function sonidosActivos() {
        return el('seg-sonidos').checked;
    }

    function pitar(frecuencia) {
        try {
            const Contexto = window.AudioContext || window.webkitAudioContext;
            if (!Contexto) { return; }
            const contexto = new Contexto();
            const oscilador = contexto.createOscillator();
            const ganancia = contexto.createGain();
            oscilador.type = 'sine';
            oscilador.frequency.value = frecuencia;
            ganancia.gain.value = 0.08;
            oscilador.connect(ganancia);
            ganancia.connect(contexto.destination);
            oscilador.start();
            oscilador.stop(contexto.currentTime + 0.2);
            oscilador.onended = function () { contexto.close(); };
        } catch (e) { /* sin audio: el aviso visual sigue funcionando */ }
    }

    function sonidos(d) {
        if (!d || !estadoPrevio || !sonidosActivos()) { return; }
        if (estadoPrevio.estado !== 'siguiendo' && d.estado === 'siguiendo') { pitar(880); }
        if (estadoPrevio.estado === 'siguiendo' && d.estado === 'siguiendo' && estadoPrevio.segundosRestantes > 0 && d.segundosRestantes > 0) {
            const mitad = (d.aosUtc && d.losUtc) ? (new Date(d.losUtc) - new Date(d.aosUtc)) / 2000 : 0;
            if (mitad > 0 && estadoPrevio.segundosRestantes > mitad && d.segundosRestantes <= mitad) { pitar(660); }
        }
        if (estadoPrevio.estado === 'siguiendo' && d.estado === 'finalizado') { pitar(440); }
        if (d.estado === 'emergencia' && estadoPrevio.estado !== 'emergencia') { pitar(220); }
    }

    // ------------------------------------------------------------------ vista de cielo y mapa

    function pintarCielo() {
        const lienzo = el('seg-cielo');
        if (!lienzo || !lienzo.getContext) { return; }
        const ctx = lienzo.getContext('2d');
        const w = lienzo.width;
        const h = lienzo.height;
        const cx = w / 2;
        const cy = h / 2;
        const radio = Math.min(cx, cy) - 18;
        ctx.clearRect(0, 0, w, h);
        ctx.strokeStyle = color('--tema-borde', 'currentColor');
        ctx.fillStyle = color('--tema-texto-tenue', 'currentColor');
        ctx.lineWidth = 1;
        [0, 30, 60].forEach(function (el0) {
            ctx.beginPath();
            ctx.arc(cx, cy, radio * (90 - el0) / 90, 0, Math.PI * 2);
            ctx.stroke();
        });
        ctx.beginPath();
        ctx.moveTo(cx - radio, cy); ctx.lineTo(cx + radio, cy);
        ctx.moveTo(cx, cy - radio); ctx.lineTo(cx, cy + radio);
        ctx.stroke();
        ctx.font = '12px sans-serif';
        ctx.textAlign = 'center';
        ctx.fillText('N', cx, cy - radio - 4);

        function punto(az, el1) {
            const r = radio * (90 - Math.max(0, el1)) / 90;
            const a = az * Math.PI / 180;
            return [cx + r * Math.sin(a), cy - r * Math.cos(a)];
        }

        if (traza && traza.puntos && traza.puntos.length > 1) {
            ctx.strokeStyle = color('--tema-acento', 'currentColor');
            ctx.lineWidth = 2;
            ctx.beginPath();
            let primero = true;
            traza.puntos.forEach(function (p) {
                if (p.el < 0) { return; }
                const xy = punto(p.az, p.el);
                if (primero) { ctx.moveTo(xy[0], xy[1]); primero = false; } else { ctx.lineTo(xy[0], xy[1]); }
            });
            ctx.stroke();
        }
        if (estado && estado.estado !== 'inactivo' && estado.elevacion > -5) {
            const xy = punto(estado.azimut, estado.elevacion);
            ctx.fillStyle = estado.elevacion >= 0 ? color('--tema-correcto', 'currentColor') : color('--tema-aviso', 'currentColor');
            ctx.beginPath();
            ctx.arc(xy[0], xy[1], 6, 0, Math.PI * 2);
            ctx.fill();
            ctx.strokeStyle = color('--tema-texto', 'currentColor');
            ctx.lineWidth = 1.5;
            ctx.stroke();
        }
    }

    function crearMapa() {
        if (mapa || typeof L === 'undefined' || !el('seg-mapa')) { return; }
        mapa = L.map('seg-mapa', { center: [30, 0], zoom: 1, minZoom: 1, maxZoom: 6, worldCopyJump: true, attributionControl: false });
        capaTraza = L.layerGroup().addTo(mapa);
        fetch('/lib/mapa-base/paises-110m.geojson').then(function (r) { return r.json(); }).then(function (datos) {
            L.geoJSON(datos, {
                style: function () { return { color: color('--tema-borde', 'currentColor'), weight: 1, fillColor: color('--tema-fondo-elevado', 'currentColor'), fillOpacity: 0.6 }; },
                interactive: false
            }).addTo(mapa).bringToBack();
        }).catch(function () { /* sin fondo local el mapa sigue mostrando la traza */ });
    }

    function pintarMapa() {
        crearMapa();
        if (!mapa || !traza || !traza.puntos) { return; }
        capaTraza.clearLayers();
        marcador = null;
        huella = null;
        const puntos = traza.puntos.map(function (p) { return [p.lat, p.lon]; });
        if (puntos.length > 1) {
            const linea = L.polyline(puntos, { color: color('--tema-acento', 'currentColor'), weight: 3 }).addTo(capaTraza);
            mapa.fitBounds(linea.getBounds(), { maxZoom: 4, padding: [20, 20] });
        }
        if (traza.estacion) {
            L.circleMarker([traza.estacion.lat, traza.estacion.lon], { radius: 6, color: color('--tema-texto', 'currentColor'), fillColor: color('--tema-correcto', 'currentColor'), fillOpacity: 1 }).addTo(capaTraza);
        }
        moverMarcador();
        setTimeout(function () { mapa.invalidateSize(); }, 200);
    }

    function moverMarcador() {
        if (!mapa || !traza || !traza.puntos || traza.puntos.length === 0 || !estado) { return; }
        const ahora = estado.momentoUtc ? new Date(estado.momentoUtc).getTime() : Date.now();
        let mejor = null;
        let distanciaMin = Infinity;
        traza.puntos.forEach(function (p) {
            const d = Math.abs(new Date(p.t).getTime() - ahora);
            if (d < distanciaMin) { distanciaMin = d; mejor = p; }
        });
        if (!mejor || distanciaMin > 120000) { return; }
        const pos = [mejor.lat, mejor.lon];
        const radioKm = 6371 * Math.acos(6371 / (6371 + mejor.alt));
        if (!marcador) {
            marcador = L.circleMarker(pos, { radius: 7, color: color('--tema-texto', 'currentColor'), fillColor: color('--tema-aviso', 'currentColor'), fillOpacity: 1 }).addTo(capaTraza);
            huella = L.circle(pos, { radius: radioKm * 1000, color: color('--tema-acento', 'currentColor'), weight: 1, fillOpacity: 0.08, interactive: false }).addTo(capaTraza);
        } else {
            marcador.setLatLng(pos);
            huella.setLatLng(pos);
            huella.setRadius(radioKm * 1000);
        }
    }

    // ------------------------------------------------------------------ ajustes

    function num(id) { return parseFloat(el(id).value); }

    function aFormulario(a) {
        el('seg-a-elevmin').value = a.elevacionMinima;
        el('seg-a-intervalo').value = a.intervaloSegundos;
        el('seg-a-pasossb').value = a.pasoMinimoHzSsb;
        el('seg-a-pasofm').value = a.pasoMinimoHzFm;
        el('seg-a-antelalerta').value = a.antelacionAlertaMinutos;
        el('seg-a-antelprep').value = a.antelacionPreparacionMinutos;
        el('seg-a-offset').value = a.offsetDopplerHz;
        el('seg-a-desfase').value = a.desfaseTiempoRotorSegundos;
        el('seg-a-elevpred').value = a.elevacionMinimaPredicciones;
        el('seg-a-servidorhora').value = a.servidorHora || '';
        el('seg-a-alertas').checked = !!a.alertasActivadas;
        el('seg-a-descargatle').checked = !!a.descargaAutomaticaTle;
        el('seg-a-automatico').checked = !!a.seguimientoAutomatico;
        const r = a.rotor;
        el('seg-r-activado').checked = !!r.activado;
        el('seg-r-modelo').value = r.modeloHamlib;
        el('seg-r-puertoserie').value = r.puertoSerie || '';
        el('seg-r-baudios').value = r.baudios;
        el('seg-r-puertotcp').value = r.puertoTcp;
        el('seg-r-ruta').value = r.rutaEjecutable || '';
        el('seg-r-azmin').value = r.limites.azimutMinimo;
        el('seg-r-azmax').value = r.limites.azimutMaximo;
        el('seg-r-elmin').value = r.limites.elevacionMinima;
        el('seg-r-elmax').value = r.limites.elevacionMaxima;
        el('seg-r-velaz').value = r.limites.velocidadMaximaAzimut;
        el('seg-r-velel').value = r.limites.velocidadMaximaElevacion;
        el('seg-r-reposoaz').value = r.reposoAzimut === null || r.reposoAzimut === undefined ? '' : r.reposoAzimut;
        el('seg-r-reposoel').value = r.reposoElevacion === null || r.reposoElevacion === undefined ? '' : r.reposoElevacion;
        el('seg-r-soportaaz').checked = !!r.limites.soportaAzimut;
        el('seg-r-soportael').checked = !!r.limites.soportaElevacion;
        el('seg-r-limites').checked = !!r.limites.configurado;
        el('seg-f-elev').value = a.elevacionMinimaPredicciones;
        pintarFavoritos();
    }

    function deFormulario() {
        const reposoAz = el('seg-r-reposoaz').value;
        const reposoEl = el('seg-r-reposoel').value;
        return {
            elevacionMinima: num('seg-a-elevmin'),
            intervaloSegundos: num('seg-a-intervalo'),
            pasoMinimoHzSsb: Math.round(num('seg-a-pasossb')),
            pasoMinimoHzFm: Math.round(num('seg-a-pasofm')),
            antelacionAlertaMinutos: Math.round(num('seg-a-antelalerta')),
            antelacionPreparacionMinutos: Math.round(num('seg-a-antelprep')),
            offsetDopplerHz: Math.round(num('seg-a-offset')),
            desfaseTiempoRotorSegundos: num('seg-a-desfase'),
            elevacionMinimaPredicciones: num('seg-a-elevpred'),
            servidorHora: el('seg-a-servidorhora').value.trim(),
            alertasActivadas: el('seg-a-alertas').checked,
            descargaAutomaticaTle: el('seg-a-descargatle').checked,
            seguimientoAutomatico: el('seg-a-automatico').checked,
            soloMostrar: ajustes ? ajustes.soloMostrar : false,
            favoritos: ajustes ? ajustes.favoritos : [],
            rotor: {
                activado: el('seg-r-activado').checked,
                modeloHamlib: Math.round(num('seg-r-modelo')) || 0,
                puertoSerie: el('seg-r-puertoserie').value.trim(),
                baudios: Math.round(num('seg-r-baudios')) || 0,
                puertoTcp: Math.round(num('seg-r-puertotcp')) || 4533,
                rutaEjecutable: el('seg-r-ruta').value.trim(),
                reposoAzimut: reposoAz === '' ? null : parseFloat(reposoAz),
                reposoElevacion: reposoEl === '' ? null : parseFloat(reposoEl),
                limites: {
                    configurado: el('seg-r-limites').checked,
                    azimutMinimo: num('seg-r-azmin'),
                    azimutMaximo: num('seg-r-azmax'),
                    elevacionMinima: num('seg-r-elmin'),
                    elevacionMaxima: num('seg-r-elmax'),
                    velocidadMaximaAzimut: num('seg-r-velaz'),
                    velocidadMaximaElevacion: num('seg-r-velel'),
                    soportaAzimut: el('seg-r-soportaaz').checked,
                    soportaElevacion: el('seg-r-soportael').checked
                }
            }
        };
    }

    function cargarAjustes() {
        return pedir('/api/seguimiento-satelites/ajustes').then(function (r) {
            if (r.ok && r.datos) { ajustes = r.datos; aFormulario(ajustes); }
        });
    }

    function guardarAjustes() {
        const cuerpo = deFormulario();
        return pedir('/api/seguimiento-satelites/ajustes', 'PUT', cuerpo).then(function (r) {
            if (r.ok) { mensaje(t('Seg_Guardado'), 'correcto'); return cargarAjustes().then(cargarPasos); }
            mensaje(textoError(r), 'error');
            return null;
        });
    }

    function avisarAutomatico() {
        if (el('seg-a-automatico').checked && el('seg-r-activado').checked && !window.confirm(t('Seg_Confirma_Auto'))) {
            el('seg-a-automatico').checked = false;
        }
    }

    function confirmarZona() {
        return pedir('/api/seguimiento-satelites/confirmacion-zona', 'POST').then(function (r) {
            if (r.ok && r.datos) { mensaje(t('Seg_Zona_Confirmada', new Date(r.datos.hastaUtc).toLocaleString()), 'correcto'); } else { mensaje(textoError(r), 'error'); }
        });
    }

    function probarRotor() {
        return guardarAjustes().then(function () {
            return pedir('/api/seguimiento-satelites/rotor/probar', 'POST').then(function (r) {
                if (r.ok && r.datos) { mensaje(t('Seg_R_Probado', r.datos.detalle || '-'), 'correcto'); } else { mensaje(textoError(r), 'error'); }
            });
        });
    }

    function exportarAjustes() {
        const conUbicacion = window.confirm(t('Seg_X_IncluirUbicacion'));
        window.location.href = '/api/seguimiento-satelites/ajustes/exportar?ubicacion=' + (conUbicacion ? 'true' : 'false');
    }

    function importarAjustes(ev) {
        const archivo = ev.target.files && ev.target.files[0];
        if (!archivo) { return; }
        archivo.text().then(function (json) {
            return pedir('/api/seguimiento-satelites/ajustes/importar', 'POST', { json: json });
        }).then(function (r) {
            ev.target.value = '';
            if (r.ok) {
                let texto = t('Seg_Guardado');
                if (r.datos && r.datos.ubicacion) { texto += ' ' + t('Seg_X_UbicacionImportada', fmt(r.datos.ubicacion.latitud, 4) + ', ' + fmt(r.datos.ubicacion.longitud, 4)); }
                mensaje(texto, 'correcto');
                cargarAjustes();
            } else { mensaje(textoError(r), 'error'); }
        });
    }

    // ------------------------------------------------------------------ favoritos

    function pintarFavoritos() {
        const lista = el('seg-favoritos');
        lista.innerHTML = '';
        const favoritos = ajustes && ajustes.favoritos ? ajustes.favoritos : [];
        if (favoritos.length === 0) {
            const li = document.createElement('li');
            li.textContent = t('Seg_Fav_Vacio');
            lista.appendChild(li);
            return;
        }
        favoritos.forEach(function (f, indice) {
            const sat = catalogo.find(function (s) { return s.norad === f.numeroNorad; });
            const li = document.createElement('li');
            li.textContent = (sat ? sat.nombre : String(f.numeroNorad)) + ' — ' +
                t('Seg_Fav_Filtros', f.elevacionMinima, f.soloDia ? t('Seg_Fav_Dia') : '', f.soloAltaElevacion ? t('Seg_Fav_Alta') : '') + ' ';
            const boton = document.createElement('button');
            boton.type = 'button';
            boton.className = 'btn btn-sm btn-outline-light';
            boton.textContent = t('Seg_Btn_Quitar');
            boton.addEventListener('click', function () { ajustes.favoritos.splice(indice, 1); pintarFavoritos(); guardarAjustes(); });
            li.appendChild(boton);
            lista.appendChild(li);
        });
    }

    function anadirFavorito() {
        const norad = parseInt(el('seg-fav-satelite').value, 10);
        if (!norad || !ajustes) { return; }
        ajustes.favoritos = (ajustes.favoritos || []).filter(function (f) { return f.numeroNorad !== norad; });
        ajustes.favoritos.push({
            numeroNorad: norad,
            elevacionMinima: parseFloat(el('seg-fav-elev').value) || 5,
            soloDia: el('seg-fav-dia').checked,
            soloAltaElevacion: el('seg-fav-alta').checked,
            transpondedor: ''
        });
        pintarFavoritos();
        guardarAjustes();
    }

    // ------------------------------------------------------------------ elementos orbitales

    function resultadoElementos(r) {
        const nodo = el('seg-tle-resultado');
        if (!r.datos) { nodo.textContent = textoError(r); return; }
        const d = r.datos;
        if (r.ok && d.exito !== false) {
            const origen = d.origen && tieneTexto('Seg_E_Origen_' + d.origen) ? t('Seg_E_Origen_' + d.origen) : (d.origen || t('Seg_E_Origen_archivo'));
            nodo.textContent = t('Seg_E_Resultado', d.cargados, d.descartados, origen);
        } else if (d.exito === false && d.origen === 'cache') {
            const motivo = d.error && tieneTexto('Seg_Err_' + d.error) ? t('Seg_Err_' + d.error) : t('Seg_E_SinConexion');
            nodo.textContent = t('Seg_E_SinConexion') + ' ' + motivo;
        } else {
            nodo.textContent = textoError(r);
        }
        cargarCatalogo();
    }

    function actualizarElementos() {
        el('seg-tle-resultado').textContent = t('Seg_Cargando');
        return pedir('/api/satelites/elementos/actualizar', 'POST').then(resultadoElementos);
    }

    function importarElementos(ev) {
        const archivo = ev.target.files && ev.target.files[0];
        if (!archivo) { return; }
        archivo.text().then(function (texto) {
            return pedir('/api/satelites/elementos/importar', 'POST', { json: texto });
        }).then(function (r) { ev.target.value = ''; resultadoElementos(r); });
    }

    // ------------------------------------------------------------------ autodiagnostico, alertas y resumenes

    function autodiagnostico() {
        const lista = el('seg-diagnostico');
        lista.innerHTML = '';
        const li0 = document.createElement('li');
        li0.textContent = t('Seg_Cargando');
        lista.appendChild(li0);
        const norad = el('seg-f-satelite').value;
        return pedir('/api/seguimiento-satelites/autodiagnostico' + (norad ? '?norad=' + norad : '')).then(function (r) {
            lista.innerHTML = '';
            if (!r.ok || !r.datos) { mensaje(textoError(r), 'error'); return; }
            r.datos.comprobaciones.forEach(function (c) {
                const li = document.createElement('li');
                li.className = 'seg-diag-' + c.estado;
                const iconos = { ok: '✔', aviso: '⚠', error: '✖', omitido: '○' };
                let texto = iconos[c.estado] + ' ' + t('Seg_D_' + c.id) + ' — ' + t('Seg_Est_' + c.estado);
                if (c.accion && tieneTexto('Seg_Acc_' + c.accion)) { texto += ': ' + t('Seg_Acc_' + c.accion); }
                li.textContent = texto;
                lista.appendChild(li);
            });
        });
    }

    function pintarAlertas(alertas) {
        const lista = el('seg-alertas');
        lista.innerHTML = '';
        if (!alertas || alertas.length === 0) {
            const li = document.createElement('li');
            li.textContent = t('Seg_Alerta_Vacia');
            lista.appendChild(li);
            return;
        }
        alertas.forEach(function (a) {
            const li = document.createElement('li');
            let texto = t('Seg_Alerta_Titulo', a.satelite, fmt(a.minutosRestantes, 0)) + ' — ' + t('Seg_Alerta_Detalle', a.elevacionMaxima, a.direccion, hora(a.aosUtc));
            if (a.seguimientoAutomatico) {
                const clave = 'Seg_Alerta_Auto_' + a.seguimientoAutomatico;
                texto += ' — ' + t('Seg_Alerta_Auto', tieneTexto(clave) ? t(clave) : (tieneTexto('Seg_Err_' + a.seguimientoAutomatico) ? t('Seg_Err_' + a.seguimientoAutomatico) : a.seguimientoAutomatico));
            }
            li.textContent = texto;
            lista.appendChild(li);
        });
    }

    function cargarAlertas() {
        return pedir('/api/seguimiento-satelites/alertas').then(function (r) { if (r.ok && r.datos) { pintarAlertas(r.datos.alertas); } });
    }

    function alAlerta(alerta) {
        mensaje(t('Seg_Alerta_Titulo', alerta.satelite, fmt(alerta.minutosRestantes, 0)) + ' — ' + t('Seg_Alerta_Detalle', alerta.elevacionMaxima, alerta.direccion, hora(alerta.aosUtc)), 'aviso');
        if (sonidosActivos()) { pitar(990); }
        cargarAlertas();
    }

    function cargarResumenes() {
        return pedir('/api/seguimiento-satelites/resumenes?maximo=10').then(function (r) {
            const lista = el('seg-resumenes');
            lista.innerHTML = '';
            const resumenes = r.ok && r.datos ? r.datos.resumenes : [];
            if (!resumenes || resumenes.length === 0) {
                const li = document.createElement('li');
                li.textContent = t('Seg_Res_Vacio');
                lista.appendChild(li);
                return;
            }
            resumenes.forEach(function (x) {
                const li = document.createElement('li');
                const clave = 'Seg_Res_' + x.resultado;
                li.textContent = t('Seg_Res_Linea', hora(x.inicioUtc), x.satelite, x.elevacionMaxima, tieneTexto(clave) ? t(clave) : x.resultado);
                lista.appendChild(li);
            });
        });
    }

    return { init: init };
})();

document.addEventListener('DOMContentLoaded', Seguimiento.init);
