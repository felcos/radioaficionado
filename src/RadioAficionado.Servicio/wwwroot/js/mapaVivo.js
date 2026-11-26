'use strict';

/**
 * Mapa en vivo de decodificaciones: estaciones por cuadricula coloreadas por necesidad o por banda, con su edad,
 * trayectos desde la estacion propia y linea gris. El fondo es local (contornos de paises, dominio publico) y
 * todos los colores salen de la paleta del tema activo (cambian en caliente, sin recargar).
 */
const MapaVivo = (function () {
    const estaciones = new Map();
    const elementos = new Map();
    let mapa = null;
    let capaBase = null;
    let capaTeselas = null;
    let capaGris = null;
    let capaLineas = null;
    let capaMarcadores = null;
    let marcadorQth = null;
    let qth = null;
    let ajustes = { edadMaxMin: 30, colorPor: 'necesidad', mostrarTrayectos: true, mostrarLineaGris: true, teselasEnLinea: false };

    // Indice (0-7) de la serie de la paleta de datos que colorea cada banda (los colores NO se escriben aqui).
    const serieBanda = {
        '160m': 4, '80m': 1, '60m': 5, '40m': 6, '30m': 7, '20m': 0, '17m': 2,
        '15m': 3, '12m': 4, '10m': 5, '6m': 6, '2m': 7, '70cm': 1
    };

    function el(id) { return document.getElementById(id); }

    function colorDeBanda(banda) {
        const p = RaTemas.paleta();
        const i = serieBanda[banda];
        return i === undefined ? p.textoTenue : p.series[i];
    }

    /** Estilo de necesidad: color del tema + forma (radio, borde y trazo) para no depender solo del color. */
    function estiloNecesidad(e) {
        const p = RaTemas.paleta();
        const c = e.categorias;
        function tiene(n) { return c.indexOf(n) !== -1; }
        if (tiene('EntidadNueva')) { return { color: p.correcto, radio: 9, borde: 3, trazo: null, clave: 'EntidadNueva' }; }
        if (tiene('EntidadNuevaEnBanda') || tiene('EntidadNuevaEnModo')) { return { color: p.info, radio: 7, borde: 3, trazo: null, clave: 'EntidadNuevaEnBanda' }; }
        if (tiene('ZonaCqNueva') || tiene('CuadriculaNueva') || tiene('CuadriculaNuevaEnBanda') || tiene('ContinenteNuevo')) { return { color: p.aviso, radio: 6, borde: 2, trazo: null, clave: 'CuadriculaNueva' }; }
        if (tiene('YaConfirmado')) { return { color: p.textoTenue, radio: 4, borde: 2, trazo: '2 3', clave: 'YaConfirmado' }; }
        if (tiene('YaTrabajado')) { return { color: p.textoTenue, radio: 4, borde: 1, trazo: '2 3', clave: 'YaTrabajado' }; }
        return { color: p.texto, radio: 4, borde: 1, trazo: null, clave: '' };
    }

    function estiloDe(e) {
        if (ajustes.colorPor === 'banda') {
            const color = colorDeBanda(e.banda);
            return { color: color, radio: e.esNecesaria ? 7 : 4, borde: e.esNecesaria ? 3 : 1, trazo: null, clave: '' };
        }
        return estiloNecesidad(e);
    }

    /** Opacidad segun la edad: plena hasta la mitad de la edad maxima y despues se atenua hasta desaparecer. */
    function opacidadPorEdad(edadSegundos) {
        const maximo = ajustes.edadMaxMin * 60;
        const mitad = maximo / 2;
        if (edadSegundos <= mitad) { return 1; }
        if (edadSegundos >= maximo) { return 0; }
        return Math.max(0.15, 1 - (edadSegundos - mitad) / mitad);
    }

    function edadDe(e) {
        return Math.max(0, Math.round((Date.now() - new Date(e.ultimaVez).getTime()) / 1000));
    }

    function estiloPais() {
        const p = RaTemas.paleta();
        return { color: p.bordeSuave, weight: 0.8, fillColor: p.fondoElevado, fillOpacity: 1 };
    }

    function urlTeselas() {
        const variante = RaTemas.esquema() === 'oscuro' ? 'dark_all' : 'light_all';
        return 'https://{s}.basemaps.cartocdn.com/' + variante + '/{z}/{x}/{y}{r}.png';
    }

    function iniciarMapa() {
        if (mapa || typeof L === 'undefined') { return; }
        mapa = L.map('int-mapa-vivo', { center: [30, 0], zoom: 2, minZoom: 1, maxZoom: 10, worldCopyJump: true, zoomControl: true, attributionControl: false });
        capaGris = L.layerGroup().addTo(mapa);
        capaLineas = L.layerGroup().addTo(mapa);
        capaMarcadores = L.layerGroup().addTo(mapa);

        fetch('/lib/mapa-base/paises-110m.geojson').then(function (r) { return r.json(); }).then(function (datos) {
            capaBase = L.geoJSON(datos, { style: estiloPais, interactive: false }).addTo(mapa);
            capaBase.bringToBack();
        }).catch(function () { /* sin fondo local: el mapa sigue funcionando con las estaciones */ });
    }

    function ponerTeselas() {
        if (!mapa) { return; }
        if (ajustes.teselasEnLinea) {
            if (!capaTeselas) {
                capaTeselas = L.tileLayer(urlTeselas(), { subdomains: 'abcd', maxZoom: 10 }).addTo(mapa);
                capaTeselas.bringToBack();
            } else {
                capaTeselas.setUrl(urlTeselas());
            }
        } else if (capaTeselas) {
            mapa.removeLayer(capaTeselas);
            capaTeselas = null;
        }
    }

    function ponerQth() {
        if (!mapa) { return; }
        if (marcadorQth) { mapa.removeLayer(marcadorQth); marcadorQth = null; }
        el('int-aviso-qth').hidden = !!qth;
        if (!qth) { return; }
        const color = RaTemas.paleta().error;
        marcadorQth = L.circleMarker([qth.latitud, qth.longitud], { radius: 6, weight: 3, color: color, fillColor: color, fillOpacity: 0.9 }).addTo(mapa);
        marcadorQth.bindTooltip(qth.localizador || '');
    }

    function textoPopup(e) {
        const necesidades = e.categorias.map(function (c) { return IntComun.t('Int_Cat_' + c); }).join(', ');
        return '<strong>' + IntComun.escapar(e.indicativo) + '</strong><br>' +
            IntComun.escapar(IntComun.t('Int_Mapa_Popup', e.entidad || '?', e.banda || '?', e.snr)) + '<br>' +
            IntComun.escapar(e.cuadricula || '') + (necesidades ? '<br>' + IntComun.escapar(necesidades) : '');
    }

    function quitar(clave) {
        const par = elementos.get(clave);
        if (!par) { return; }
        if (par.marcador) { capaMarcadores.removeLayer(par.marcador); }
        if (par.linea) { capaLineas.removeLayer(par.linea); }
        elementos.delete(clave);
    }

    function dibujar(e) {
        quitar(e.clave);
        if (!mapa || e.latitud === null || e.longitud === null) { return; }
        const opacidad = opacidadPorEdad(edadDe(e));
        if (opacidad <= 0) { return; }
        const estilo = estiloDe(e);
        const marcador = L.circleMarker([e.latitud, e.longitud], {
            radius: estilo.radio, weight: estilo.borde, color: estilo.color, fillColor: estilo.color,
            opacity: opacidad, fillOpacity: opacidad * (estilo.trazo ? 0.2 : 0.6), dashArray: estilo.trazo
        });
        marcador.bindPopup(textoPopup(e));
        marcador.bindTooltip(e.indicativo);
        marcador.addTo(capaMarcadores);

        let linea = null;
        const dibujarTrayecto = ajustes.mostrarTrayectos && qth && typeof L.Geodesic !== 'undefined' && (estaciones.size <= 150 || e.esNecesaria);
        if (dibujarTrayecto) {
            linea = new L.Geodesic([[qth.latitud, qth.longitud], [e.latitud, e.longitud]], { weight: 1, opacity: opacidad * 0.6, color: estilo.color, steps: 24 });
            linea.addTo(capaLineas);
        }
        elementos.set(e.clave, { marcador: marcador, linea: linea });
    }

    function pintarTodo() {
        capaMarcadores.clearLayers();
        capaLineas.clearLayers();
        elementos.clear();
        estaciones.forEach(function (e) { dibujar(e); });
        pintarLeyenda();
        actualizarEstados();
    }

    function actualizarEstados() {
        let visibles = 0;
        estaciones.forEach(function (e) { if (e.latitud !== null && opacidadPorEdad(edadDe(e)) > 0) { visibles++; } });
        el('int-m-total').textContent = IntComun.t('Int_Mapa_Estaciones', visibles);
        el('int-estado-vacio').hidden = visibles !== 0;
    }

    function pintarLeyenda() {
        const cont = el('int-leyenda');
        const p = RaTemas.paleta();
        const partes = [];
        if (ajustes.colorPor === 'banda') {
            Object.keys(serieBanda).forEach(function (b) {
                partes.push({ color: colorDeBanda(b), texto: b, trazo: false });
            });
        } else {
            partes.push({ color: p.correcto, texto: '★ ' + IntComun.t('Int_Cat_EntidadNueva'), trazo: false });
            partes.push({ color: p.info, texto: '◆ ' + IntComun.t('Int_Cat_EntidadNuevaEnBanda'), trazo: false });
            partes.push({ color: p.aviso, texto: '▦ ' + IntComun.t('Int_Cat_CuadriculaNueva'), trazo: false });
            partes.push({ color: p.textoTenue, texto: '✓ ' + IntComun.t('Int_Cat_YaTrabajado'), trazo: true });
        }
        cont.innerHTML = '';
        partes.forEach(function (parte) {
            const item = document.createElement('span');
            item.className = 'int-leyenda-item';
            const marca = document.createElement('span');
            marca.className = 'int-leyenda-marca';
            marca.style.background = parte.trazo ? 'transparent' : parte.color;
            marca.style.borderColor = parte.color;
            if (parte.trazo) { marca.style.borderStyle = 'dotted'; }
            item.appendChild(marca);
            item.appendChild(document.createTextNode(' ' + parte.texto));
            cont.appendChild(item);
        });
    }

    /** Linea gris: region nocturna calculada con la posicion del sol (aproximacion astronomica estandar). */
    function pintarLineaGris() {
        if (!mapa) { return; }
        capaGris.clearLayers();
        if (!ajustes.mostrarLineaGris) { return; }
        const rad = Math.PI / 180;
        const ahora = new Date();
        const n = ahora.getTime() / 86400000 + 2440587.5 - 2451545.0;
        const mediaL = (280.46 + 0.9856474 * n) % 360;
        const g = ((357.528 + 0.9856003 * n) % 360) * rad;
        const lambda = (mediaL + 1.915 * Math.sin(g) + 0.02 * Math.sin(2 * g)) * rad;
        const eps = (23.439 - 0.0000004 * n) * rad;
        let dec = Math.asin(Math.sin(eps) * Math.sin(lambda));
        if (Math.abs(dec) < 0.0001) { dec = 0.0001; }
        const ascension = Math.atan2(Math.cos(eps) * Math.sin(lambda), Math.cos(lambda));
        const gmst = ((18.697374558 + 24.06570982441908 * n) % 24) * 15;
        let lonSol = ascension / rad - gmst;
        lonSol = ((lonSol + 540) % 360) - 180;

        const puntos = [];
        for (let lon = -180; lon <= 180; lon += 2) {
            const h = (lon - lonSol) * rad;
            const lat = Math.atan(-Math.cos(h) / Math.tan(dec)) / rad;
            puntos.push([lat, lon]);
        }
        const polo = dec > 0 ? -90 : 90;
        puntos.push([polo, 180]);
        puntos.push([polo, -180]);
        const p = RaTemas.paleta();
        L.polygon(puntos, { color: p.borde, weight: 1, dashArray: '4 4', fillColor: p.fondoHundido, fillOpacity: 0.45, interactive: false }).addTo(capaGris);
    }

    function cargar() {
        el('int-estado-carga').hidden = false;
        el('int-estado-error').hidden = true;
        return IntComun.pedir('/api/roster/mapa').then(function (r) {
            el('int-estado-carga').hidden = true;
            if (!r.ok) {
                el('int-estado-error-texto').textContent = IntComun.t('Int_ErrorCarga', IntComun.mensajeDe(r));
                el('int-estado-error').hidden = false;
                return;
            }
            ajustes = r.datos.ajustes;
            qth = r.datos.qth && r.datos.qth.latitud !== null ? r.datos.qth : null;
            el('int-m-color').value = ajustes.colorPor;
            el('int-m-trayectos').checked = ajustes.mostrarTrayectos;
            el('int-m-gris').checked = ajustes.mostrarLineaGris;
            estaciones.clear();
            r.datos.estaciones.forEach(function (e) { estaciones.set(e.clave, e); });
            ponerTeselas();
            ponerQth();
            pintarLineaGris();
            pintarTodo();
        }).catch(function (err) {
            el('int-estado-carga').hidden = true;
            el('int-estado-error-texto').textContent = IntComun.t('Int_ErrorCarga', String(err));
            el('int-estado-error').hidden = false;
        });
    }

    function guardarPreferencia() {
        // Solo cambia la vista local; las preferencias persistentes se guardan en Interoperabilidad.
        pintarTodo();
        pintarLineaGris();
    }

    function refrescarEdad() {
        const maximo = ajustes.edadMaxMin * 60;
        estaciones.forEach(function (e, clave) {
            if (edadDe(e) > maximo) { estaciones.delete(clave); quitar(clave); }
            else { dibujar(e); }
        });
        actualizarEstados();
    }

    function init() {
        iniciarMapa();
        el('int-estado-reintentar').addEventListener('click', cargar);
        el('int-m-color').addEventListener('change', function (ev) { ajustes.colorPor = ev.target.value; guardarPreferencia(); });
        el('int-m-trayectos').addEventListener('change', function (ev) { ajustes.mostrarTrayectos = ev.target.checked; guardarPreferencia(); });
        el('int-m-gris').addEventListener('change', function (ev) { ajustes.mostrarLineaGris = ev.target.checked; pintarLineaGris(); });

        RaTemas.alCambiar(function () {
            if (capaBase) { capaBase.setStyle(estiloPais); }
            ponerTeselas();
            ponerQth();
            pintarLineaGris();
            pintarTodo();
        });

        IntComun.conectarHub('/hubs/roster', {
            EstacionActualizada: function (dto) {
                estaciones.set(dto.clave, dto);
                dibujar(dto);
                actualizarEstados();
            },
            EstacionesCaducadas: function (claves) {
                claves.forEach(function (c) { estaciones.delete(c); quitar(c); });
                actualizarEstados();
            },
            RosterLimpiado: function () {
                estaciones.clear();
                pintarTodo();
            }
        }, function (estado, recargar) {
            IntComun.pintarConexion('int-conexion', estado);
            if (recargar) { cargar(); }
        });

        cargar();
        window.setInterval(refrescarEdad, 15000);
        window.setInterval(pintarLineaGris, 60000);
    }

    return { init: init };
})();

document.addEventListener('DOMContentLoaded', MapaVivo.init);
