'use strict';

/**
 * Calidad de decodificadores: banco de pruebas, informes, motor externo opcional de WSJT-X, historial y WAV sueltos.
 * Los textos salen del diccionario i18n de la pagina (cal-textos); los colores, de los tokens del tema (--tema-*).
 * Todas las peticiones llevan la cabecera del panel (X-Panel-Rig) que exige la API local.
 */
const Calidad = (function () {
    const MODOS = ['FT8', 'FT4', 'JT65', 'JT9', 'Q65', 'WSPR', 'JT4', 'FST4', 'MSK144', 'QRA64'];
    let textos = {};
    let estado = null;
    let informeActual = null;
    let temporizador = null;

    function el(id) { return document.getElementById(id); }

    function cargarTextos() {
        const nodo = el('cal-textos');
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

    /** Traduce un codigo con prefijo (estado, motivo...): usa la clave prefijo+codigo y, si no existe, el codigo tal cual. */
    function traducir(prefijo, codigo) {
        if (codigo === null || codigo === undefined || codigo === '') { return ''; }
        const clave = prefijo + codigo;
        return tieneTexto(clave) ? t(clave) : String(codigo);
    }

    /** Traduce un motivo (puede venir como "generador:codigo"). */
    function motivo(codigo) {
        if (!codigo) { return ''; }
        const partes = String(codigo).split(':');
        if (partes[0] === 'generador') { return t('Cal_Motivo_generador', traducir('Cal_Motivo_', partes.slice(1).join(':'))); }
        return traducir('Cal_Motivo_', codigo);
    }

    /** Traduce un aviso con argumentos separados por dos puntos ("motor_externo_fallo:251012_173230:tiempo_agotado"). */
    function aviso(codigo) {
        const partes = String(codigo).split(':');
        const clave = 'Cal_Aviso_' + partes[0];
        if (!tieneTexto(clave)) { return String(codigo); }
        const args = partes.slice(1).map(function (p, i) {
            return (partes[0] === 'motor_externo_fallo' && i === 1) || partes[0] === 'motor_externo_no_disponible' || partes[0] === 'propio_no_disponible' ? motivo(p) : p;
        });
        return t.apply(null, [clave].concat(args));
    }

    function crear(etiqueta, atributos, hijos) {
        const nodo = document.createElement(etiqueta);
        Object.keys(atributos || {}).forEach(function (k) {
            if (k === 'texto') { nodo.textContent = atributos[k]; } else { nodo.setAttribute(k, atributos[k]); }
        });
        (hijos || []).forEach(function (h) { nodo.appendChild(typeof h === 'string' ? document.createTextNode(h) : h); });
        return nodo;
    }

    function vaciar(nodo) { while (nodo.firstChild) { nodo.removeChild(nodo.firstChild); } }

    function mensaje(texto, tipo) {
        const nodo = el('cal-mensaje');
        if (!texto) { nodo.hidden = true; return; }
        nodo.textContent = texto;
        nodo.setAttribute('data-tipo', tipo || 'info');
        nodo.hidden = false;
    }

    function textoError(error) {
        const codigo = error && error.codigo ? error.codigo : 'error_interno';
        return traducir('Cal_Err_', codigo);
    }

    function pedir(url, metodo, cuerpo) {
        const opciones = { method: metodo || 'GET', headers: { 'X-Panel-Rig': '1' } };
        if (cuerpo instanceof FormData) {
            opciones.body = cuerpo;
        } else if (cuerpo !== undefined) {
            opciones.headers['Content-Type'] = 'application/json';
            opciones.body = JSON.stringify(cuerpo);
        }
        return fetch(url, opciones).then(function (resp) {
            return resp.text().then(function (texto) {
                let datos = null;
                if (texto) { try { datos = JSON.parse(texto); } catch (e) { datos = null; } }
                if (!resp.ok) {
                    const error = new Error('http_' + resp.status);
                    error.codigo = datos && datos.codigoMensaje ? datos.codigoMensaje : 'error_interno';
                    error.datos = datos;
                    throw error;
                }
                return datos;
            });
        });
    }

    function fmtPorcentaje(valor) {
        if (valor === null || valor === undefined) { return '-'; }
        return (valor * 100).toFixed(1) + ' %';
    }

    function fmtNumero(valor) {
        if (valor === null || valor === undefined) { return '-'; }
        return String(Math.round(valor * 100) / 100);
    }

    function celda(texto, clase) {
        const td = crear('td', { texto: texto === null || texto === undefined ? '' : String(texto) });
        if (clase) { td.className = clase; }
        return td;
    }

    function cabecera(clave, clase) {
        const th = crear('th', { scope: 'col', texto: t(clave) });
        if (clase) { th.className = clase; }
        return th;
    }

    function tabla(titulo, columnas) {
        const tbl = crear('table', { 'class': 'cal-tabla' });
        tbl.appendChild(crear('caption', { texto: titulo }));
        const fila = crear('tr');
        columnas.forEach(function (c) { fila.appendChild(cabecera(c[0], c[1])); });
        tbl.appendChild(crear('thead', {}, [fila]));
        const cuerpo = crear('tbody');
        tbl.appendChild(cuerpo);
        const envoltorio = crear('div', { 'class': 'cal-tabla-contenedor' }, [tbl]);
        return { envoltorio: envoltorio, cuerpo: cuerpo };
    }

    // ------------------------------------------------------------------ motor y ajustes

    function modosConocidos() {
        const lista = MODOS.slice();
        if (estado && estado.propios) {
            estado.propios.forEach(function (p) { if (lista.indexOf(p.modo) < 0) { lista.push(p.modo); } });
        }
        return lista.filter(function (m) {
            const propio = estado && estado.propios && estado.propios.some(function (p) { return p.modo === m; });
            const externo = estado && estado.motor && estado.motor.modos && estado.motor.modos.indexOf(m) >= 0;
            return propio || externo;
        });
    }

    function pintarMotor() {
        const m = estado.motor;
        const nodo = el('cal-motor-estado');
        if (m.disponible) {
            nodo.textContent = t('Cal_Motor_Disponible', m.version || '?', m.carpeta || '');
            nodo.className = 'ra-estado ra-estado--info';
        } else {
            nodo.textContent = t('Cal_Motor_NoDisponible', motivo(m.motivo));
            nodo.className = 'ra-estado ra-estado--aviso';
        }
        el('cal-licencia').textContent = t('Cal_Licencia_Aviso') + ' ' + t('Cal_Motor_VersionProbada', m.versionProbada);
        const cambio = el('cal-version-cambiada');
        cambio.hidden = !m.versionCambiada;
        if (m.versionCambiada) { el('cal-version-texto').textContent = t('Cal_Motor_VersionCambiada', m.versionAnterior, m.version); }

        const sug = el('cal-sugerencias');
        vaciar(sug);
        (estado.sugerencias || []).forEach(function (s) {
            const texto = s.motivo === 'propio_no_disponible' ? t('Cal_Sugerencia_PropioNoDisponible', s.modo, s.puntos) : t('Cal_Sugerencia_RecuperaMas', s.modo, s.puntos);
            sug.appendChild(crear('li', { texto: texto }));
        });

        const cuerpo = el('cal-motor-filas');
        vaciar(cuerpo);
        modosConocidos().forEach(function (modo) {
            const propio = (estado.propios || []).find(function (p) { return p.modo === modo; });
            const capacidad = propio ? traducir('Cal_Capacidad_', propio.capacidad) + (propio.motivo ? ' (' + motivo(propio.motivo) + ')' : '') : traducir('Cal_Capacidad_', 'NoDisponible');
            const externoOk = m.disponible && m.modos.indexOf(modo) >= 0;
            const select = crear('select', { 'class': 'form-select form-select-sm', 'data-modo': modo, 'aria-label': t('Cal_Col_Motor') + ' ' + modo });
            ['Propio', 'ExternoWsjtx', 'Ambos'].forEach(function (valor) {
                const opcion = crear('option', { value: valor, texto: t('Cal_Motor_' + valor) });
                if ((valor !== 'Propio') && !externoOk) { opcion.disabled = true; }
                select.appendChild(opcion);
            });
            select.value = (estado.ajustes.motorPorModo && estado.ajustes.motorPorModo[modo]) || 'Propio';
            if (select.value !== (estado.ajustes.motorPorModo && estado.ajustes.motorPorModo[modo]) && select.value !== 'Propio') { select.value = 'Propio'; }
            const fila = crear('tr');
            fila.appendChild(crear('th', { scope: 'row', texto: modo }));
            fila.appendChild(celda(capacidad));
            const td = crear('td');
            td.appendChild(select);
            fila.appendChild(td);
            cuerpo.appendChild(fila);
        });

        el('cal-perfil').value = estado.ajustes.perfil;
        el('cal-umbral-sugerencia').value = estado.ajustes.umbralSugerenciaPuntos;
        el('cal-carpeta-wsjtx').value = estado.ajustes.carpetaWsjtx || '';
        el('cal-carpeta-wav').value = estado.ajustes.carpetaWav || '';
    }

    function guardarAjustes() {
        const motores = {};
        document.querySelectorAll('#cal-motor-filas select').forEach(function (s) { motores[s.getAttribute('data-modo')] = s.value; });
        const cuerpo = {
            motorPorModo: motores,
            perfil: el('cal-perfil').value,
            umbralSugerenciaPuntos: parseFloat(el('cal-umbral-sugerencia').value),
            carpetaWsjtx: el('cal-carpeta-wsjtx').value.trim() || null,
            carpetaWav: el('cal-carpeta-wav').value.trim() || null
        };
        pedir('/api/calidad/ajustes', 'PUT', cuerpo).then(function () {
            mensaje(t('Cal_Guardado'), 'ok');
            return cargarEstado();
        }).catch(function (e) { mensaje(textoError(e), 'error'); });
    }

    /** El motor del panel de WAV sueltos sigue la eleccion guardada para el modo (Propio, motor de WSJT-X o ambos). */
    function aplicarMotorPorModo() {
        if (!estado || !estado.ajustes || !estado.ajustes.motorPorModo) { return; }
        const guardado = estado.ajustes.motorPorModo[el('cal-wav-modo').value];
        if (guardado) { el('cal-wav-motor').value = guardado; }
    }

    function marcarVersionVista() {
        pedir('/api/calidad/motor/version-vista', 'POST').then(cargarEstado).catch(function (e) { mensaje(textoError(e), 'error'); });
    }

    // ------------------------------------------------------------------ medicion

    function pintarMedicion(m) {
        const nodo = el('cal-medicion-estado');
        const progreso = el('cal-progreso');
        const enCurso = m.estado === 'en_curso';
        el('cal-btn-medir').disabled = enCurso;
        el('cal-btn-cancelar').disabled = !enCurso;
        progreso.hidden = !enCurso;
        if (enCurso) {
            progreso.value = m.total > 0 ? Math.round(m.hecho * 100 / m.total) : 0;
            nodo.textContent = t('Cal_Medicion_en_curso', traducir('Cal_Fase_', m.fase), m.hecho, m.total, m.detalle || '');
        } else if (m.estado === 'terminada') {
            nodo.textContent = t('Cal_Medicion_terminada', m.idInforme);
        } else if (m.estado === 'cancelada') {
            nodo.textContent = t('Cal_Medicion_cancelada');
        } else if (m.estado === 'error') {
            nodo.textContent = t('Cal_Medicion_error', traducir('Cal_Err_', m.error));
        } else {
            nodo.textContent = t('Cal_Medicion_inactiva');
        }
    }

    function sondearMedicion() {
        pedir('/api/calidad/medicion').then(function (m) {
            pintarMedicion(m);
            if (m.estado === 'en_curso') {
                temporizador = setTimeout(sondearMedicion, 2000);
            } else {
                temporizador = null;
                if (m.estado === 'terminada') {
                    cargarInformes(m.idInforme).then(function () { return verInforme(m.idInforme); });
                    cargarEstado();
                }
            }
        }).catch(function (e) { mensaje(textoError(e), 'error'); });
    }

    function medir() {
        const densidades = el('cal-densidades').value.split(',').map(function (x) { return parseInt(x.trim(), 10); }).filter(function (x) { return !isNaN(x); });
        const cuerpo = {
            titulo: el('cal-titulo').value.trim() || null,
            material: el('cal-material').value,
            modos: ['FT8'],
            maximoPeriodos: parseInt(el('cal-max-periodos').value, 10),
            casosPorNivel: parseInt(el('cal-casos').value, 10),
            snrMinimo: parseInt(el('cal-snr-min').value, 10),
            snrMaximo: parseInt(el('cal-snr-max').value, 10),
            paso: parseInt(el('cal-paso').value, 10),
            densidades: densidades.length ? densidades : [1],
            referenciaViva: el('cal-viva').checked
        };
        mensaje('');
        pedir('/api/calidad/medir', 'POST', cuerpo).then(function (m) {
            pintarMedicion(m);
            if (temporizador === null) { temporizador = setTimeout(sondearMedicion, 1500); }
        }).catch(function (e) { mensaje(textoError(e), 'error'); });
    }

    function cancelarMedicion() {
        pedir('/api/calidad/medicion/cancelar', 'POST').then(pintarMedicion).catch(function (e) { mensaje(textoError(e), 'error'); });
    }

    // ------------------------------------------------------------------ informes

    function cargarInformes(seleccionar) {
        return pedir('/api/calidad/informes').then(function (lista) {
            const a = el('cal-informe-a');
            const b = el('cal-informe-b');
            const antesA = a.value;
            const antesB = b.value;
            vaciar(a);
            vaciar(b);
            lista.forEach(function (i) {
                const texto = i.titulo + ' (' + i.fecha + ')';
                a.appendChild(crear('option', { value: i.id, texto: texto }));
                b.appendChild(crear('option', { value: i.id, texto: texto }));
            });
            el('cal-informes-vacio').hidden = lista.length > 0;
            el('cal-informes-form').hidden = lista.length === 0;
            if (lista.length > 0) {
                b.value = seleccionar || antesB || lista[0].id;
                a.value = antesA || (lista.length > 1 ? lista[1].id : lista[0].id);
                actualizarEnlaces(b.value);
            }
        }).catch(function (e) { mensaje(textoError(e), 'error'); });
    }

    function actualizarEnlaces(id) {
        const idioma = (document.documentElement.lang || 'es').substring(0, 2);
        ['csv', 'md', 'html', 'json'].forEach(function (f) {
            const enlace = el('cal-exp-' + f);
            enlace.href = '/api/calidad/informes/' + encodeURIComponent(id) + '/exportar?formato=' + f + '&idioma=' + idioma;
        });
    }

    function etiquetaFuente(f) { return traducir('Cal_Fuente_', f); }

    function pintarInforme(informe) {
        informeActual = informe;
        const raiz = el('cal-informe');
        vaciar(raiz);
        el('cal-seccion-informe').hidden = false;

        // Resumen hablado (accesible).
        raiz.appendChild(crear('h4', { texto: t('Cal_Informe_ResumenHablado') }));
        const ul = crear('ul');
        informe.modos.forEach(function (r) {
            const frase = r.estado === 'medido'
                ? t('Cal_Habla_Medido', r.modo, etiquetaFuente(r.fuente), r.material, fmtPorcentaje(r.recuperacion), r.referencia, r.extras)
                : t('Cal_Habla_Otro', r.modo, etiquetaFuente(r.fuente), r.material, traducir('Cal_Estado_', r.estado) + (r.motivo ? ' (' + motivo(r.motivo) + ')' : ''));
            ul.appendChild(crear('li', { texto: frase }));
        });
        raiz.appendChild(ul);

        // Tabla resumen.
        const res = tabla(t('Cal_Sec_Informe') + ': ' + informe.titulo, [
            ['Cal_Col_Modo'], ['Cal_Col_Fuente'], ['Cal_Col_Material'], ['Cal_Col_Referencia'], ['Cal_Col_Estado'],
            ['Cal_Col_Periodos', 'n'], ['Cal_Col_RefMensajes', 'n'], ['Cal_Col_Obtenidos', 'n'], ['Cal_Col_Perdidos', 'n'],
            ['Cal_Col_Extras', 'n'], ['Cal_Col_Plausibles', 'n'], ['Cal_Col_Recuperacion', 'n']
        ]);
        informe.modos.forEach(function (r) {
            const fila = crear('tr');
            fila.appendChild(crear('th', { scope: 'row', texto: r.modo }));
            fila.appendChild(celda(etiquetaFuente(r.fuente)));
            fila.appendChild(celda(r.material));
            fila.appendChild(celda(traducir('Cal_Ref_', r.tipoReferencia)));
            const estadoCelda = crear('td');
            const etiqueta = crear('span', { 'class': 'cal-estado', 'data-estado': r.estado, texto: traducir('Cal_Estado_', r.estado) + (r.motivo ? ' (' + motivo(r.motivo) + ')' : '') });
            estadoCelda.appendChild(etiqueta);
            fila.appendChild(estadoCelda);
            [r.periodos, r.referencia, r.obtenidos, r.perdidos, r.extras, r.extrasPlausibles].forEach(function (v) { fila.appendChild(celda(v, 'n')); });
            fila.appendChild(celda(fmtPorcentaje(r.recuperacion), 'n'));
            res.cuerpo.appendChild(fila);
        });
        raiz.appendChild(res.envoltorio);

        if (informe.curvas && informe.curvas.length) { pintarCurvas(raiz, informe.curvas); }
        pintarDetalle(raiz, informe.periodos || []);

        if (informe.omitidos && informe.omitidos.length) {
            raiz.appendChild(crear('h4', { texto: t('Cal_Omitidos') }));
            const cuenta = {};
            informe.omitidos.forEach(function (o) { cuenta[o.motivo] = (cuenta[o.motivo] || 0) + 1; });
            const lista = crear('ul');
            Object.keys(cuenta).sort().forEach(function (k) { lista.appendChild(crear('li', { texto: traducir('Cal_Omitido_', k) + ': ' + cuenta[k] })); });
            raiz.appendChild(lista);
        }

        if (informe.avisos && informe.avisos.length) {
            raiz.appendChild(crear('h4', { texto: t('Cal_Avisos') }));
            const lista = crear('ul');
            informe.avisos.slice(0, 50).forEach(function (a) { lista.appendChild(crear('li', { texto: aviso(a) })); });
            raiz.appendChild(lista);
        }

        const costes = tabla(t('Cal_Costes'), [['Cal_Col_Modo'], ['Cal_Col_Fuente'], ['Cal_Col_Periodos', 'n'], ['Cal_Col_Segundos', 'n'], ['Cal_Col_SegundosMax', 'n'], ['Cal_Col_Memoria', 'n'], ['Cal_Col_Retardo', 'n']]);
        (informe.costes || []).forEach(function (c) {
            const fila = crear('tr');
            fila.appendChild(crear('th', { scope: 'row', texto: c.modo }));
            fila.appendChild(celda(etiquetaFuente(c.fuente)));
            [c.periodos, fmtNumero(c.segundosMedios), fmtNumero(c.segundosMaximos), fmtNumero(c.memoriaMaximaMb), fmtNumero(c.retardoMedioSegundos)].forEach(function (v) { fila.appendChild(celda(v, 'n')); });
            costes.cuerpo.appendChild(fila);
        });
        raiz.appendChild(costes.envoltorio);

        raiz.appendChild(crear('h4', { texto: t('Cal_Entorno') }));
        raiz.appendChild(crear('p', { 'class': 'cal-nota', texto: 'UTC ' + informe.entorno.fechaUtc + ' - ' + informe.entorno.equipo + ' (' + informe.entorno.sistemaOperativo + ') - WSJT-X ' + (informe.entorno.versionMotorExterno || '-') + ' - ' + informe.entorno.parametros }));
        const cabeza = el('cal-h-informe');
        if (cabeza) { cabeza.focus(); }
    }

    function pintarCurvas(raiz, curvas) {
        raiz.appendChild(crear('h4', { texto: t('Cal_Curvas') }));
        const ancho = 640; const alto = 260; const margen = 44;
        let minimo = Infinity; let maximo = -Infinity;
        curvas.forEach(function (c) { c.puntos.forEach(function (p) { minimo = Math.min(minimo, p.snrDb); maximo = Math.max(maximo, p.snrDb); }); });
        if (!isFinite(minimo)) { return; }
        if (maximo - minimo < 1) { maximo = minimo + 1; }
        const ns = 'http://www.w3.org/2000/svg';
        const descripcion = curvas.map(function (c) {
            return t('Cal_Curva_Umbrales', c.modo, etiquetaFuente(c.fuente), c.densidad, c.umbral50 === null ? t('Cal_Curva_SinUmbral') : fmtNumero(c.umbral50), c.umbral90 === null ? t('Cal_Curva_SinUmbral') : fmtNumero(c.umbral90));
        });
        const svg = document.createElementNS(ns, 'svg');
        svg.setAttribute('class', 'cal-grafica');
        svg.setAttribute('viewBox', '0 0 ' + ancho + ' ' + alto);
        svg.setAttribute('role', 'img');
        svg.setAttribute('aria-label', t('Cal_Curva_Descripcion', descripcion.join(' ')));
        function linea(x1, y1, x2, y2, clase) {
            const l = document.createElementNS(ns, 'line');
            l.setAttribute('x1', x1); l.setAttribute('y1', y1); l.setAttribute('x2', x2); l.setAttribute('y2', y2); l.setAttribute('class', clase);
            svg.appendChild(l);
        }
        function texto(x, y, contenido, clase) {
            const tx = document.createElementNS(ns, 'text');
            tx.setAttribute('x', x); tx.setAttribute('y', y); tx.textContent = contenido;
            if (clase) { tx.setAttribute('class', clase); }
            svg.appendChild(tx);
        }
        linea(margen, alto - margen, ancho - 10, alto - margen, 'eje');
        linea(margen, 10, margen, alto - margen, 'eje');
        texto(4, 16, '100 %'); texto(4, alto - margen, '0 %'); texto(ancho / 2 - 20, alto - 8, t('Cal_Col_Snr'));
        texto(margen, alto - margen + 14, fmtNumero(minimo)); texto(ancho - 40, alto - margen + 14, fmtNumero(maximo));
        curvas.forEach(function (c, indice) {
            const n = (indice % 4) + 1;
            const puntos = c.puntos.map(function (p) {
                const x = margen + ((p.snrDb - minimo) / (maximo - minimo)) * (ancho - margen - 10);
                const y = (alto - margen) - p.probabilidad * (alto - margen - 10);
                return x.toFixed(1) + ',' + y.toFixed(1);
            }).join(' ');
            const pl = document.createElementNS(ns, 'polyline');
            pl.setAttribute('points', puntos); pl.setAttribute('class', 'serie serie-' + n);
            const titulo = document.createElementNS(ns, 'title');
            titulo.textContent = c.modo + '/' + etiquetaFuente(c.fuente) + '/' + c.densidad;
            pl.appendChild(titulo);
            svg.appendChild(pl);
            texto(ancho - 190, 20 + indice * 14, c.modo + '/' + etiquetaFuente(c.fuente) + '/' + c.densidad + ' (' + n + ')', 'leyenda-' + n);
        });
        raiz.appendChild(svg);
        const ul = crear('ul');
        descripcion.forEach(function (d) { ul.appendChild(crear('li', { texto: d })); });
        raiz.appendChild(ul);

        curvas.forEach(function (c) {
            const tb = tabla(c.modo + '/' + etiquetaFuente(c.fuente) + '/' + c.densidad, [['Cal_Col_Snr', 'n'], ['Cal_Col_Intentos', 'n'], ['Cal_Col_Probabilidad', 'n']]);
            c.puntos.forEach(function (p) {
                const fila = crear('tr');
                fila.appendChild(celda(fmtNumero(p.snrDb), 'n')); fila.appendChild(celda(p.intentos, 'n')); fila.appendChild(celda(fmtPorcentaje(p.probabilidad), 'n'));
                tb.cuerpo.appendChild(fila);
            });
            raiz.appendChild(tb.envoltorio);
        });
    }

    function pintarDetalle(raiz, periodos) {
        raiz.appendChild(crear('h4', { texto: t('Cal_Detalle') }));
        if (periodos.length === 0) { raiz.appendChild(crear('p', { 'class': 'cal-nota', texto: t('Cal_Detalle_Vacio') })); return; }
        const tb = tabla(t('Cal_Detalle'), [['Cal_Col_Modo'], ['Cal_Col_Periodo'], ['Cal_Col_Texto'], ['Cal_Col_Acciones']]);
        periodos.slice(0, 300).forEach(function (p) {
            const fila = crear('tr');
            fila.appendChild(celda(p.modo + '/' + etiquetaFuente(p.fuente) + '/' + traducir('Cal_Ref_', p.tipoReferencia)));
            fila.appendChild(crear('th', { scope: 'row', texto: p.idPeriodo }));
            const lineas = crear('td');
            p.perdidos.forEach(function (m) {
                const d = crear('div', { 'class': 'cal-detalle-linea', 'data-tipo': 'perdido', texto: t('Cal_Perdido') + ': ' + m });
                const dorado = crear('button', { type: 'button', 'class': 'btn btn-sm btn-outline-light', texto: t('Cal_Btn_Dorado') });
                dorado.addEventListener('click', function () { marcarDorado(p, m); });
                d.appendChild(document.createTextNode(' '));
                d.appendChild(dorado);
                lineas.appendChild(d);
            });
            p.extras.forEach(function (m) { lineas.appendChild(crear('div', { 'class': 'cal-detalle-linea', 'data-tipo': 'extra', texto: t('Cal_Extra') + ': ' + m })); });
            fila.appendChild(lineas);
            const acciones = crear('td');
            const escuchar = crear('button', { type: 'button', 'class': 'btn btn-sm btn-outline-light', texto: t('Cal_Btn_Escuchar') });
            escuchar.addEventListener('click', function () { escucharPeriodo(p.idPeriodo, acciones); });
            const espectro = crear('button', { type: 'button', 'class': 'btn btn-sm btn-outline-light', texto: t('Cal_Btn_Espectro') });
            espectro.addEventListener('click', function () { verEspectro(p.idPeriodo, acciones); });
            acciones.appendChild(escuchar);
            acciones.appendChild(document.createTextNode(' '));
            acciones.appendChild(espectro);
            fila.appendChild(acciones);
            tb.cuerpo.appendChild(fila);
        });
        raiz.appendChild(tb.envoltorio);
    }

    function escucharPeriodo(id, destino) {
        fetch('/api/calidad/audio/' + encodeURIComponent(id), { headers: { 'X-Panel-Rig': '1' } }).then(function (resp) {
            if (!resp.ok) { throw Object.assign(new Error('http'), { codigo: 'no_encontrado' }); }
            return resp.blob();
        }).then(function (blob) {
            const audio = crear('audio', { controls: 'controls', 'aria-label': t('Cal_Btn_Escuchar') + ' ' + id });
            audio.src = URL.createObjectURL(blob);
            destino.appendChild(audio);
            audio.play().catch(function () { /* el navegador puede exigir un gesto: el usuario usa los controles */ });
        }).catch(function (e) { mensaje(textoError(e), 'error'); });
    }

    function verEspectro(id, destino) {
        pedir('/api/calidad/espectro/' + encodeURIComponent(id)).then(function (datos) {
            const ns = 'http://www.w3.org/2000/svg';
            const svg = document.createElementNS(ns, 'svg');
            svg.setAttribute('class', 'cal-espectro');
            svg.setAttribute('viewBox', '0 0 300 100');
            svg.setAttribute('preserveAspectRatio', 'none');
            svg.setAttribute('role', 'img');
            svg.setAttribute('aria-label', t('Cal_Espectro_Descripcion', id));
            const puntos = datos.magnitudes.map(function (m, i) { return i + ',' + (100 - m * 95).toFixed(1); }).join(' ');
            const pl = document.createElementNS(ns, 'polyline');
            pl.setAttribute('points', puntos);
            svg.appendChild(pl);
            destino.appendChild(svg);
        }).catch(function (e) { mensaje(textoError(e), 'error'); });
    }

    function marcarDorado(periodo, lineaMensaje) {
        const idx = lineaMensaje.lastIndexOf(' @ ');
        const texto = idx > 0 ? lineaMensaje.substring(0, idx) : lineaMensaje;
        pedir('/api/calidad/casos-dorados', 'POST', { modo: periodo.modo, fuente: periodo.fuente, idPeriodo: periodo.idPeriodo, texto: texto }).then(function () {
            mensaje(t('Cal_Dorados_Anadido'), 'ok');
            return cargarDorados();
        }).catch(function (e) { mensaje(textoError(e), 'error'); });
    }

    function verInforme(id) {
        if (!id) { return Promise.resolve(); }
        actualizarEnlaces(id);
        return pedir('/api/calidad/informes/' + encodeURIComponent(id)).then(pintarInforme).catch(function (e) { mensaje(textoError(e), 'error'); });
    }

    function comparar() {
        const a = el('cal-informe-a').value;
        const b = el('cal-informe-b').value;
        pedir('/api/calidad/comparar?antes=' + encodeURIComponent(a) + '&despues=' + encodeURIComponent(b)).then(function (c) {
            const raiz = el('cal-comparacion');
            vaciar(raiz);
            raiz.appendChild(crear('h4', { texto: t('Cal_Comparacion') }));
            const tb = tabla(t('Cal_Comparacion'), [['Cal_Col_Modo'], ['Cal_Col_Recuperacion', 'n'], ['Cal_Col_Recuperacion', 'n'], ['Cal_Col_Extras', 'n'], ['Cal_Comparacion_Veredicto']]);
            c.modos.forEach(function (d) {
                const fila = crear('tr');
                fila.appendChild(crear('th', { scope: 'row', texto: d.clave }));
                fila.appendChild(celda(fmtPorcentaje(d.recuperacionAntes), 'n'));
                fila.appendChild(celda(fmtPorcentaje(d.recuperacionDespues), 'n'));
                fila.appendChild(celda(d.extrasAntes + ' -> ' + d.extrasDespues, 'n'));
                fila.appendChild(celda(traducir('Cal_Veredicto_', d.veredicto)));
                tb.cuerpo.appendChild(fila);
            });
            raiz.appendChild(tb.envoltorio);
            raiz.appendChild(crear('p', { 'class': 'cal-nota', texto: t('Cal_Comparacion_Periodos', c.periodos.length) }));
        }).catch(function (e) { mensaje(textoError(e), 'error'); });
    }

    function verificar() {
        pedir('/api/calidad/informes/' + encodeURIComponent(el('cal-informe-b').value) + '/verificacion').then(function (v) {
            const raiz = el('cal-comparacion');
            vaciar(raiz);
            raiz.appendChild(crear('p', { 'class': 'ra-estado ' + (v.correcto ? 'ra-estado--info' : 'ra-estado--aviso'), texto: v.correcto ? t('Cal_Verificacion_Ok') : t('Cal_Verificacion_Fallo', v.incumplimientos.length) }));
            const ul = crear('ul');
            v.incumplimientos.forEach(function (i) { ul.appendChild(crear('li', { texto: i.clave + ': ' + i.detalle })); });
            raiz.appendChild(ul);
        }).catch(function (e) { mensaje(textoError(e), 'error'); });
    }

    // ------------------------------------------------------------------ historial

    function cargarDias() {
        return pedir('/api/calidad/historial/dias').then(function (dias) {
            const cuerpo = el('cal-dias-filas');
            vaciar(cuerpo);
            el('cal-dias-vacio').hidden = dias.length > 0;
            el('cal-tabla-dias').hidden = dias.length === 0;
            dias.forEach(function (d) {
                const fila = crear('tr');
                fila.appendChild(crear('th', { scope: 'row', texto: d.dia }));
                fila.appendChild(celda(d.rx, 'n'));
                fila.appendChild(celda(d.tx, 'n'));
                const acciones = crear('td');
                const boton = crear('button', { type: 'button', 'class': 'btn btn-sm btn-outline-light', texto: t('Cal_Btn_CompararDia') });
                boton.addEventListener('click', function () { compararDia(d.dia, boton); });
                acciones.appendChild(boton);
                fila.appendChild(acciones);
                cuerpo.appendChild(fila);
            });
        }).catch(function (e) { mensaje(textoError(e), 'error'); });
    }

    function compararDia(dia, boton) {
        boton.disabled = true;
        pedir('/api/calidad/historial/dia/' + encodeURIComponent(dia) + '/comparar', 'POST').then(function (r) {
            boton.disabled = false;
            return cargarInformes(r.id).then(function () { return verInforme(r.id); });
        }).catch(function (e) { boton.disabled = false; mensaje(textoError(e), 'error'); });
    }

    function importarFichero() {
        const entrada = el('cal-historial-fichero');
        if (!entrada.files || entrada.files.length === 0) { return; }
        const datos = new FormData();
        datos.append('fichero', entrada.files[0]);
        pedir('/api/calidad/historial/importar', 'POST', datos).then(function (r) {
            const nodo = el('cal-historial-resumen');
            nodo.textContent = t('Cal_Hist_Resumen', r.lineas, r.validas, r.descartadas, r.duplicadas);
            nodo.hidden = false;
            return cargarDias();
        }).catch(function (e) { mensaje(textoError(e), 'error'); });
    }

    function importarLocal() {
        pedir('/api/calidad/historial/importar-local', 'POST').then(function (r) {
            const nodo = el('cal-historial-resumen');
            nodo.textContent = t('Cal_Hist_ResumenLocal', r.ficheros, r.lineas, r.validas, r.descartadas, r.duplicadas);
            nodo.hidden = false;
            return cargarDias();
        }).catch(function (e) { mensaje(textoError(e), 'error'); });
    }

    // ------------------------------------------------------------------ WAV suelto

    function decodificarWav(fichero) {
        const datos = new FormData();
        datos.append('fichero', fichero);
        datos.append('modo', el('cal-wav-modo').value);
        datos.append('motor', el('cal-wav-motor').value);
        const raiz = el('cal-wav-resultado');
        vaciar(raiz);
        raiz.appendChild(crear('p', { 'class': 'ra-estado ra-estado--info', texto: t('Cal_Cargando') }));
        pedir('/api/calidad/decodificar-wav', 'POST', datos).then(function (r) {
            pintarWav(r);
        }).catch(function (e) {
            vaciar(raiz);
            raiz.appendChild(crear('p', { 'class': 'ra-estado ra-estado--aviso', role: 'alert', texto: textoError(e) }));
            if (e.datos && e.datos.avisos) { e.datos.avisos.forEach(function (a) { raiz.appendChild(crear('p', { 'class': 'cal-nota', texto: aviso(a) })); }); }
        });
    }

    function pintarWav(r) {
        const raiz = el('cal-wav-resultado');
        vaciar(raiz);
        (r.avisos || []).forEach(function (a) { raiz.appendChild(crear('p', { 'class': 'ra-estado ra-estado--aviso', texto: aviso(a) })); });
        if (r.mensajes.length === 0) { raiz.appendChild(crear('p', { 'class': 'cal-nota', texto: t('Cal_Wav_Sin') })); return; }
        raiz.appendChild(crear('p', { 'class': 'cal-nota', texto: t('Cal_Wav_Resultado', r.mensajes.length) }));
        const tb = tabla(t('Cal_Sec_Wav'), [['Cal_Col_Frecuencia', 'n'], ['Cal_Col_Snr', 'n'], ['Cal_Col_Dt', 'n'], ['Cal_Col_Texto'], ['Cal_Col_Fuentes']]);
        r.mensajes.forEach(function (m) {
            const fila = crear('tr');
            fila.appendChild(celda(m.frecuenciaHz, 'n')); fila.appendChild(celda(m.snr, 'n')); fila.appendChild(celda(m.deltaTiempo, 'n'));
            fila.appendChild(celda(m.texto));
            fila.appendChild(celda(m.fuentes.map(etiquetaFuente).join(' + ')));
            tb.cuerpo.appendChild(fila);
        });
        raiz.appendChild(tb.envoltorio);
    }

    // ------------------------------------------------------------------ salud, reloj y casos dorados

    function cargarSalud() {
        pedir('/api/calidad/salud').then(function (s) {
            const cuerpo = el('cal-salud-filas');
            vaciar(cuerpo);
            el('cal-salud-vacio').hidden = s.estados.length > 0;
            el('cal-tabla-salud').hidden = s.estados.length === 0;
            s.estados.forEach(function (e) {
                const fila = crear('tr');
                fila.appendChild(crear('th', { scope: 'row', texto: e.banda }));
                [e.horaUtc, e.periodos, e.media, e.consecutivos].forEach(function (v) { fila.appendChild(celda(v, 'n')); });
                cuerpo.appendChild(fila);
            });
            const lista = el('cal-salud-avisos');
            vaciar(lista);
            s.avisos.forEach(function (a) { lista.appendChild(crear('li', { texto: t('Cal_Salud_Aviso', a.horaUtc, a.banda, a.actual, a.media) })); });
        }).catch(function () { /* la salud es informativa: un fallo no interrumpe la pantalla */ });
        pedir('/api/calidad/reloj').then(function (r) {
            const nodo = el('cal-reloj');
            if (r.comprobado) {
                nodo.textContent = r.excedeUmbral ? t('Cal_Reloj_Desfasado', r.desfaseSegundos) : t('Cal_Reloj_Ok', r.desfaseSegundos);
                nodo.className = 'ra-estado ' + (r.excedeUmbral ? 'ra-estado--aviso' : 'ra-estado--info');
            } else {
                nodo.textContent = t('Cal_Reloj_NoComprobado', motivo(r.motivo) || r.motivo || '');
                nodo.className = 'ra-estado ra-estado--info';
            }
        }).catch(function () { /* informativo */ });
    }

    function cargarDorados() {
        return pedir('/api/calidad/casos-dorados').then(function (casos) {
            const lista = el('cal-dorados');
            vaciar(lista);
            el('cal-dorados-vacio').hidden = casos.length > 0;
            casos.forEach(function (c) { lista.appendChild(crear('li', { texto: c.modo + '/' + etiquetaFuente(c.fuente) + ' ' + c.idPeriodo + ': ' + c.texto })); });
        }).catch(function () { /* informativo */ });
    }

    // ------------------------------------------------------------------ arranque

    function cargarEstado() {
        return pedir('/api/calidad/estado').then(function (e) {
            estado = e;
            pintarMotor();
            aplicarMotorPorModo();
            pintarMedicion(e.medicion);
            if (e.medicion.estado === 'en_curso' && temporizador === null) { temporizador = setTimeout(sondearMedicion, 2000); }
        }).catch(function (e) {
            el('cal-motor-estado').textContent = t('Cal_ErrorCarga', textoError(e));
            el('cal-motor-estado').className = 'ra-estado ra-estado--aviso';
        });
    }

    function enlazarEventos() {
        el('cal-btn-guardar-ajustes').addEventListener('click', guardarAjustes);
        el('cal-btn-version-vista').addEventListener('click', marcarVersionVista);
        el('cal-btn-medir').addEventListener('click', medir);
        el('cal-btn-cancelar').addEventListener('click', cancelarMedicion);
        el('cal-btn-ver').addEventListener('click', function () { verInforme(el('cal-informe-b').value); });
        el('cal-informe-b').addEventListener('change', function () { actualizarEnlaces(el('cal-informe-b').value); });
        el('cal-btn-comparar').addEventListener('click', comparar);
        el('cal-btn-verificar').addEventListener('click', verificar);
        el('cal-wav-modo').addEventListener('change', aplicarMotorPorModo);
        el('cal-btn-importar').addEventListener('click', importarFichero);
        el('cal-btn-importar-local').addEventListener('click', importarLocal);

        const zona = el('cal-zona-wav');
        const entrada = el('cal-wav-fichero');
        ['dragenter', 'dragover'].forEach(function (nombre) {
            zona.addEventListener(nombre, function (ev) { ev.preventDefault(); zona.setAttribute('data-sobre', '1'); });
        });
        ['dragleave', 'drop'].forEach(function (nombre) {
            zona.addEventListener(nombre, function (ev) { ev.preventDefault(); zona.removeAttribute('data-sobre'); });
        });
        zona.addEventListener('drop', function (ev) {
            if (ev.dataTransfer && ev.dataTransfer.files && ev.dataTransfer.files.length > 0) { decodificarWav(ev.dataTransfer.files[0]); }
        });
        zona.addEventListener('click', function () { entrada.click(); });
        zona.addEventListener('keydown', function (ev) { if (ev.key === 'Enter' || ev.key === ' ') { ev.preventDefault(); entrada.click(); } });
        entrada.addEventListener('change', function () { if (entrada.files.length > 0) { decodificarWav(entrada.files[0]); } });
    }

    function iniciar() {
        if (!el('cal-raiz')) { return; }
        cargarTextos();
        enlazarEventos();
        cargarEstado().then(function () { return cargarInformes(); }).then(function () { return cargarDias(); });
        cargarDorados();
        cargarSalud();
        setInterval(cargarSalud, 30000);
    }

    document.addEventListener('DOMContentLoaded', iniciar);
    return { iniciar: iniciar, traducir: traducir, aviso: aviso };
})();
