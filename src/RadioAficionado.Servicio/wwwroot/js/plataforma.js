'use strict';

/**
 * Pantalla de plataforma: copias, exportar e importar la configuracion, credenciales locales, ajustes, diagnostico, extensiones, telemetria y webhooks.
 * Todas las reglas viven en el Servicio; este script pide, pinta y confirma. Los textos vienen localizados en el JSON incrustado (#plat-textos).
 */
const Plataforma = (function () {
    const API = '/api/plataforma';
    const textos = JSON.parse(document.getElementById('plat-textos').textContent);
    const raiz = document.getElementById('plat-raiz');
    const ESTADOS_CAMBIO = ['Nuevo', 'Modificado', 'SinCambios'];
    const ESTADOS_ACTUALIZACION = ['Desactivada', 'SinConexion', 'SinNovedades', 'Disponible', 'Rechazada'];
    let paqueteImportar = null;

    function t(clave, ...args) {
        let texto = textos[clave] || clave;
        args.forEach((valor, i) => { texto = texto.split('{' + i + '}').join(String(valor)); });
        return texto;
    }

    function codigo(c) {
        return textos['Plat_Cod_' + c] || c;
    }

    function mensaje(texto, error) {
        const el = document.getElementById('plat-mensaje');
        el.textContent = texto;
        el.classList.toggle('text-danger', Boolean(error));
    }

    async function api(ruta, opciones) {
        const r = await fetch(API + ruta, opciones);
        let cuerpo = null;
        const tipo = r.headers.get('content-type') || '';
        if (tipo.includes('json')) {
            try { cuerpo = await r.json(); } catch { cuerpo = null; }
        }
        return { ok: r.ok, estado: r.status, cuerpo, respuesta: r };
    }

    function json(metodo, datos) {
        return { method: metodo, headers: { 'Content-Type': 'application/json' }, body: datos === undefined ? undefined : JSON.stringify(datos) };
    }

    function fallo(r) {
        const c = r.cuerpo && (r.cuerpo.error || r.cuerpo.mensaje || r.cuerpo.motivo || r.cuerpo.codigo);
        return t('Plat_Js_Error', r.estado, c ? codigo(c) : '');
    }

    function vaciar(el) {
        while (el.firstChild) { el.removeChild(el.firstChild); }
    }

    function item(lista, texto, botones) {
        const li = document.createElement('li');
        li.className = 'acc-fila';
        const span = document.createElement('span');
        span.textContent = texto;
        li.appendChild(span);
        (botones || []).forEach(b => {
            const boton = document.createElement('button');
            boton.type = 'button';
            boton.className = 'btn btn-sm btn-outline-secondary';
            boton.textContent = b.texto;
            boton.addEventListener('click', b.accion);
            li.appendChild(boton);
        });
        lista.appendChild(li);
    }

    function descargar(blob, nombre) {
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = nombre;
        document.body.appendChild(a);
        a.click();
        a.remove();
        URL.revokeObjectURL(url);
    }

    function nombreDeCabecera(r, porDefecto) {
        const cd = r.headers.get('content-disposition') || '';
        const m = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(cd);
        return m ? decodeURIComponent(m[1]) : porDefecto;
    }

    // ---- Copias ----
    async function cargarCopias() {
        const lista = document.getElementById('plat-copias-lista');
        vaciar(lista);
        const r = await api('/copias');
        if (!r.ok) { return; }
        if (r.cuerpo.length === 0) { item(lista, t('Plat_Js_SinCopias')); }
        r.cuerpo.forEach(c => item(lista, t('Plat_Js_CopiaFila', c.nombre, c.ficheros, c.tieneManifiesto ? t('Plat_Js_ConSumas') : t('Plat_Js_SinSumas')), [
            { texto: t('Plat_Copias_Verificar'), accion: () => verificarCopia(c.ruta) },
            { texto: t('Plat_Copias_RestaurarConfig'), accion: () => restaurarCopia(c.ruta, ['configuracion.json']) },
            { texto: t('Plat_Copias_RestaurarTodo'), accion: () => restaurarCopia(c.ruta, null) }
        ]));
    }

    async function crearCopia() {
        const r = await api('/copias', json('POST'));
        mensaje(r.ok ? t('Plat_Js_CopiaCreada') : fallo(r), !r.ok);
        await Promise.all([cargarCopias(), cargarAuditoria()]);
    }

    async function verificarCopia(ruta) {
        const r = await api('/copias/verificar', json('POST', { ruta }));
        if (!r.ok) { mensaje(fallo(r), true); return; }
        mensaje(r.cuerpo.integra ? t('Plat_Js_CopiaIntegra', r.cuerpo.ficheros) : t('Plat_Js_CopiaDanada', r.cuerpo.problemas.join(', ')), !r.cuerpo.integra);
    }

    async function restaurarCopia(ruta, ficheros) {
        if (!window.confirm(t('Plat_Js_ConfirmarRestaurar'))) { return; }
        const incluirBaseDatos = document.getElementById('plat-restaurar-bd').checked;
        const r = await api('/copias/restaurar', json('POST', { ruta, ficheros, incluirBaseDatos }));
        mensaje(r.ok ? t('Plat_Js_Restaurada', (r.cuerpo.restaurados || []).length) : codigo((r.cuerpo && r.cuerpo.mensaje) || fallo(r)), !r.ok);
        await Promise.all([cargarCopias(), cargarAuditoria(), cargarAjustes()]);
    }

    // ---- Paquetes ----
    async function cargarAreas() {
        const contenedor = document.getElementById('plat-areas');
        vaciar(contenedor);
        const r = await api('/areas');
        if (!r.ok) { return; }
        r.cuerpo.forEach(a => {
            const div = document.createElement('div');
            div.className = 'form-check';
            const input = document.createElement('input');
            input.type = 'checkbox';
            input.className = 'form-check-input plat-area';
            input.id = 'plat-area-' + a.id;
            input.value = a.id;
            input.checked = a.porDefecto && a.existe;
            input.disabled = !a.existe;
            const etiqueta = document.createElement('label');
            etiqueta.className = 'form-check-label';
            etiqueta.htmlFor = input.id;
            etiqueta.textContent = (textos['Plat_Area_' + a.id] || a.id) + ' (' + a.ficheros + ')';
            div.appendChild(input);
            div.appendChild(etiqueta);
            contenedor.appendChild(div);
        });
    }

    async function exportar() {
        const areas = Array.from(document.querySelectorAll('.plat-area:checked')).map(x => x.value);
        const incluirSecretos = document.getElementById('plat-secretos').checked;
        const frasePaso = document.getElementById('plat-frase').value;
        if (incluirSecretos && frasePaso.length < 8) { mensaje(t('Plat_Js_FraseCorta'), true); return; }
        const r = await fetch(API + '/exportar', json('POST', { areas, incluirSecretos, frasePaso: incluirSecretos ? frasePaso : null }));
        if (!r.ok) { mensaje(t('Plat_Js_Error', r.status, ''), true); return; }
        descargar(await r.blob(), nombreDeCabecera(r, 'radioaficionado.rapaquete'));
        mensaje(t('Plat_Js_Exportado'), false);
    }

    async function leerFichero() {
        const entrada = document.getElementById('plat-importar-fichero');
        if (!entrada.files || entrada.files.length === 0) { mensaje(t('Plat_Js_SinFichero'), true); return null; }
        return entrada.files[0];
    }

    async function previsualizar() {
        const fichero = await leerFichero();
        if (!fichero) { return; }
        const r = await api('/importar/previsualizar', { method: 'POST', headers: { 'Content-Type': 'application/octet-stream' }, body: fichero });
        const lista = document.getElementById('plat-vista-previa');
        vaciar(lista);
        paqueteImportar = null;
        document.getElementById('plat-importar').disabled = true;
        if (!r.ok) {
            mensaje(r.cuerpo && r.cuerpo.motivo ? codigo(r.cuerpo.motivo) : fallo(r), true);
            return;
        }
        paqueteImportar = fichero;
        const v = r.cuerpo;
        item(lista, t('Plat_Js_PaqueteDe', v.versionApp, v.tieneSecretos ? t('Plat_Js_ConSecretos') : t('Plat_Js_SinSecretos')));
        v.avisos.forEach(a => item(lista, t('Plat_Js_Aviso', codigo(a.split(':')[0]) + (a.includes(':') ? ' ' + a.split(':')[1] : ''))));
        v.cambios.forEach(c => item(lista, c.area + ' / ' + c.ruta + ' - ' + t('Plat_Estado_' + (typeof c.estado === 'number' ? ESTADOS_CAMBIO[c.estado] : c.estado))));
        document.getElementById('plat-importar').disabled = false;
        mensaje(t('Plat_Js_PrevisualizacionLista', v.cambios.length), false);
    }

    async function importar() {
        if (!paqueteImportar) { return; }
        if (!window.confirm(t('Plat_Js_ConfirmarImportar'))) { return; }
        const frase = document.getElementById('plat-frase-importar').value;
        const cabeceras = { 'Content-Type': 'application/octet-stream' };
        if (frase) { cabeceras['X-Frase-Paso'] = frase; }
        const r = await api('/importar', { method: 'POST', headers: cabeceras, body: paqueteImportar });
        if (r.ok) {
            mensaje(t('Plat_Js_Importado', (r.cuerpo.aplicados || []).length), false);
        } else {
            mensaje(codigo((r.cuerpo && r.cuerpo.mensaje) || (r.cuerpo && r.cuerpo.error) || 'error'), true);
        }
        await Promise.all([cargarAuditoria(), cargarAjustes(), cargarAreas(), cargarCopias()]);
    }

    // ---- Credenciales ----
    async function cargarCredenciales() {
        const lista = document.getElementById('plat-cred-lista');
        vaciar(lista);
        const r = await api('/credenciales');
        if (!r.ok) { return; }
        r.cuerpo.filter(c => !c.propietario || c.propietario !== 'sesion-local').forEach(c => item(lista,
            t('Plat_Js_CredFila', c.nombre, c.prefijo, c.permisos.join(', '), c.revocada ? t('Plat_Js_Revocada') : t('Plat_Js_Activa')),
            c.revocada ? [] : [{ texto: t('Plat_Cred_Revocar'), accion: () => revocarCredencial(c.id) }]));
    }

    async function crearCredencial() {
        const nombre = document.getElementById('plat-cred-nombre').value.trim();
        const permisos = Array.from(raiz.querySelectorAll('input[id^="plat-perm-"]:checked')).map(x => x.value);
        if (!nombre) { mensaje(t('Plat_Js_NombreObligatorio'), true); return; }
        const r = await api('/credenciales', json('POST', { nombre, permisos }));
        if (!r.ok) { mensaje(fallo(r), true); return; }
        document.getElementById('plat-cred-valor').textContent = t('Plat_Js_CredValor', r.cuerpo.valor);
        document.getElementById('plat-cred-nombre').value = '';
        await Promise.all([cargarCredenciales(), cargarAuditoria()]);
    }

    async function revocarCredencial(id) {
        const r = await api('/credenciales/' + encodeURIComponent(id), { method: 'DELETE' });
        mensaje(r.ok ? t('Plat_Js_CredRevocada') : fallo(r), !r.ok);
        await Promise.all([cargarCredenciales(), cargarAuditoria()]);
    }

    // ---- Ajustes ----
    async function cargarAjustes() {
        const r = await api('/ajustes');
        if (!r.ok) { return; }
        const a = r.cuerpo;
        document.getElementById('plat-seg-modo').value = a.seguridad.credencialExterna;
        document.getElementById('plat-copias-auto').checked = a.copias.automatica;
        document.getElementById('plat-copias-frecuencia').value = a.copias.frecuenciaHoras;
        document.getElementById('plat-copias-diarias').value = a.copias.diarias;
        document.getElementById('plat-copias-semanales').value = a.copias.semanales;
        document.getElementById('plat-copias-mensuales').value = a.copias.mensuales;
        document.getElementById('plat-act-modo').value = a.actualizaciones.modo;
        document.getElementById('plat-act-canal').value = a.actualizaciones.canal;
        document.getElementById('plat-act-url').value = a.actualizaciones.url || '';
        document.getElementById('plat-act-clave').value = a.actualizaciones.clavePublica || '';
        const d = await api('/carpeta-datos');
        if (d.ok) {
            document.getElementById('plat-carpeta-datos').textContent = t('Plat_Js_CarpetaDatos', d.cuerpo.carpeta, (d.cuerpo.disponible ? '' : t('Plat_Js_NoDisponible')) + (d.cuerpo.origen === 'portable' ? ' ' + t('Plat_Js_Portable') : ''));
        }
    }

    function numero(id) {
        return Number.parseInt(document.getElementById(id).value, 10) || 0;
    }

    async function guardarAjustes() {
        const cuerpo = {
            copias: {
                automatica: document.getElementById('plat-copias-auto').checked,
                frecuenciaHoras: numero('plat-copias-frecuencia'),
                diarias: numero('plat-copias-diarias'),
                semanales: numero('plat-copias-semanales'),
                mensuales: numero('plat-copias-mensuales')
            },
            actualizaciones: {
                modo: document.getElementById('plat-act-modo').value,
                canal: document.getElementById('plat-act-canal').value,
                url: document.getElementById('plat-act-url').value.trim() || null,
                clavePublica: document.getElementById('plat-act-clave').value.trim() || null
            },
            seguridad: { credencialExterna: document.getElementById('plat-seg-modo').value }
        };
        const r = await api('/ajustes', json('PUT', cuerpo));
        mensaje(r.ok ? t('Plat_Js_AjustesGuardados') : fallo(r), !r.ok);
        await Promise.all([cargarAjustes(), cargarAuditoria()]);
    }

    async function comprobarActualizaciones() {
        const r = await api('/actualizaciones/comprobar');
        const el = document.getElementById('plat-act-estado');
        if (!r.ok) { el.textContent = codigo((r.cuerpo && r.cuerpo.error) || 'error'); return; }
        const m = r.cuerpo.manifiesto;
        el.textContent = m
            ? t('Plat_Js_ActDisponible', m.version, (m.novedades && (m.novedades[document.documentElement.lang] || m.novedades.es)) || '')
            : t('Plat_Act_Estado_' + (typeof r.cuerpo.estado === 'number' ? ESTADOS_ACTUALIZACION[r.cuerpo.estado] : r.cuerpo.estado));
    }

    // ---- Diagnostico y salud ----
    async function previsualizarDiagnostico() {
        const lista = document.getElementById('plat-diag-lista');
        vaciar(lista);
        const r = await api('/diagnostico/previsualizar');
        if (!r.ok) { mensaje(fallo(r), true); return; }
        r.cuerpo.elementos.forEach(e => item(lista, t('Plat_Js_DiagFila', e.nombre, e.tamano, e.ocultados)));
        r.cuerpo.avisos.forEach(a => item(lista, t('Plat_Js_Aviso', codigo(a))));
    }

    async function crearDiagnostico() {
        const r = await fetch(API + '/diagnostico', json('POST'));
        if (!r.ok) { mensaje(t('Plat_Js_Error', r.status, ''), true); return; }
        descargar(await r.blob(), nombreDeCabecera(r, 'diagnostico.zip'));
        mensaje(t('Plat_Js_DiagCreado'), false);
    }

    async function cargarSalud() {
        const lista = document.getElementById('plat-salud-lista');
        vaciar(lista);
        const r = await api('/salud');
        if (!r.ok) { return; }
        r.cuerpo.forEach(s => item(lista, t('Plat_Estado_Salud_' + s.estado) + ' - ' + s.id + ': ' + (textos['Plat_Cod_' + s.detalle] || s.detalle)));
    }

    // ---- Extensiones ----
    async function cargarExtensiones() {
        const lista = document.getElementById('plat-ext-lista');
        vaciar(lista);
        const r = await api('/extensiones');
        if (!r.ok) { return; }
        r.cuerpo.forEach(e => item(lista, t('Plat_Js_ExtFila', e.manifiesto.nombre, e.manifiesto.version, e.manifiesto.tipo, e.permisosConcedidos.join(', ') || t('Plat_Js_SinPermisos')), [
            { texto: t('Plat_Ext_Desinstalar'), accion: () => desinstalarExtension(e.manifiesto.id) }
        ]));
    }

    async function examinarExtension() {
        const carpeta = document.getElementById('plat-ext-carpeta').value.trim();
        const lista = document.getElementById('plat-ext-permisos');
        vaciar(lista);
        if (!carpeta) { return; }
        const r = await api('/extensiones/examinar', json('POST', { carpeta }));
        if (!r.ok) {
            const errores = (r.cuerpo && r.cuerpo.errores) || [];
            errores.forEach(e => item(lista, codigo(e.codigo.split(':')[0]) + (e.codigo.includes(':') ? ' ' + e.codigo.split(':')[1] : '')));
            mensaje(fallo(r), true);
            return;
        }
        const m = r.cuerpo.manifiesto;
        item(lista, t('Plat_Js_ExtPide', m.nombre, m.version, m.descripcion || ''));
        m.permisos.forEach(p => {
            const li = document.createElement('li');
            li.className = 'form-check';
            const input = document.createElement('input');
            input.type = 'checkbox';
            input.className = 'form-check-input plat-ext-permiso';
            input.id = 'plat-ext-p-' + p;
            input.value = p;
            const etiqueta = document.createElement('label');
            etiqueta.className = 'form-check-label';
            etiqueta.htmlFor = input.id;
            etiqueta.textContent = t('Plat_Perm_' + p);
            li.appendChild(input);
            li.appendChild(etiqueta);
            lista.appendChild(li);
        });
        item(lista, '', [{ texto: t('Plat_Ext_Instalar'), accion: () => instalarExtension(carpeta) }]);
    }

    async function instalarExtension(carpeta) {
        const permisos = Array.from(document.querySelectorAll('.plat-ext-permiso:checked')).map(x => x.value);
        const r = await api('/extensiones/instalar', json('POST', { carpeta, permisos }));
        if (!r.ok) { mensaje(fallo(r), true); return; }
        mensaje(r.cuerpo.credencialNueva ? t('Plat_Js_ExtInstaladaCred', r.cuerpo.credencialNueva) : t('Plat_Js_ExtInstalada'), false);
        vaciar(document.getElementById('plat-ext-permisos'));
        await Promise.all([cargarExtensiones(), cargarAuditoria()]);
    }

    async function desinstalarExtension(id) {
        if (!window.confirm(t('Plat_Js_ConfirmarDesinstalar'))) { return; }
        const r = await api('/extensiones/' + encodeURIComponent(id), { method: 'DELETE' });
        mensaje(r.ok ? t('Plat_Js_ExtDesinstalada') : fallo(r), !r.ok);
        await Promise.all([cargarExtensiones(), cargarAuditoria()]);
    }

    // ---- Telemetria ----
    async function cargarTelemetria() {
        const r = await api('/telemetria');
        if (!r.ok) { return; }
        document.getElementById('plat-tel-activar').checked = r.cuerpo.activada;
        document.getElementById('plat-tel-destino').value = r.cuerpo.destino || '';
        const lista = document.getElementById('plat-tel-lista');
        vaciar(lista);
        r.cuerpo.pendientes.forEach(i => item(lista, t('Plat_Js_InformeFila', i.fecha, i.tipoExcepcion), [
            { texto: t('Plat_Tel_Ver'), accion: () => verInforme(i.id) },
            { texto: t('Plat_Tel_Enviar'), accion: () => enviarInforme(i.id) }
        ]));
    }

    async function guardarTelemetria() {
        const activada = document.getElementById('plat-tel-activar').checked;
        const destino = document.getElementById('plat-tel-destino').value.trim() || null;
        const r = await api('/telemetria', json('PUT', { activada, destino }));
        mensaje(r.ok ? (activada ? t('Plat_Js_TelActivada') : t('Plat_Js_TelDesactivada')) : fallo(r), !r.ok);
        await Promise.all([cargarTelemetria(), cargarAuditoria()]);
    }

    async function verInforme(id) {
        const r = await fetch(API + '/telemetria/informes/' + encodeURIComponent(id));
        document.getElementById('plat-tel-contenido').textContent = r.ok ? await r.text() : '';
    }

    async function enviarInforme(id) {
        const r = await api('/telemetria/enviar', json('POST', { ids: [id] }));
        mensaje(r.ok ? t('Plat_Js_InformesEnviados', r.cuerpo.enviados) : fallo(r), !r.ok);
        await cargarTelemetria();
    }

    async function borrarTelemetria() {
        if (!window.confirm(t('Plat_Js_ConfirmarBorrarTel'))) { return; }
        const r = await api('/telemetria', { method: 'DELETE' });
        mensaje(r.ok ? t('Plat_Js_TelBorrada') : fallo(r), !r.ok);
        document.getElementById('plat-tel-contenido').textContent = '';
        await cargarTelemetria();
    }

    // ---- Webhooks ----
    async function cargarWebhooks() {
        const lista = document.getElementById('plat-wh-lista');
        vaciar(lista);
        const r = await api('/webhooks');
        if (!r.ok) { return; }
        r.cuerpo.forEach(w => item(lista, t('Plat_Js_WebhookFila', w.url, w.eventos.join(', '), w.pausadoHasta ? t('Plat_Js_Pausado') : t('Plat_Js_Activo')), [
            { texto: t('Plat_Wh_Quitar'), accion: () => quitarWebhook(w.id) }
        ]));
    }

    async function anadirWebhook() {
        const url = document.getElementById('plat-wh-url').value.trim();
        const r = await api('/webhooks', json('POST', { url, eventos: [] }));
        if (!r.ok) {
            mensaje(codigo(r.cuerpo && r.cuerpo.motivo === 'Formato' ? 'UrlFormato' : ((r.cuerpo && r.cuerpo.motivo) || 'destino_invalido')), true);
            return;
        }
        document.getElementById('plat-wh-secreto').textContent = t('Plat_Js_WebhookSecreto', r.cuerpo.secreto);
        document.getElementById('plat-wh-url').value = '';
        await Promise.all([cargarWebhooks(), cargarAuditoria()]);
    }

    async function quitarWebhook(id) {
        const r = await api('/webhooks/' + encodeURIComponent(id), { method: 'DELETE' });
        mensaje(r.ok ? t('Plat_Js_WebhookQuitado') : fallo(r), !r.ok);
        await Promise.all([cargarWebhooks(), cargarAuditoria()]);
    }

    // ---- Registro de cambios ----
    async function cargarAuditoria() {
        const lista = document.getElementById('plat-aud-lista');
        vaciar(lista);
        const r = await api('/auditoria?maximo=50');
        if (!r.ok) { return; }
        if (r.cuerpo.length === 0) { item(lista, t('Plat_Js_SinCambios')); }
        r.cuerpo.forEach(e => item(lista, new Date(e.fecha).toLocaleString() + ' - ' + e.tipo + ' (' + e.origen + '): ' + e.detalle));
    }

    function enlazar(id, accion) {
        document.getElementById(id).addEventListener('click', () => { accion().catch(() => mensaje(t('Plat_Js_ErrorRed'), true)); });
    }

    function iniciar() {
        enlazar('plat-copia-crear', crearCopia);
        enlazar('plat-exportar', exportar);
        enlazar('plat-previsualizar', previsualizar);
        enlazar('plat-importar', importar);
        enlazar('plat-cred-crear', crearCredencial);
        enlazar('plat-ajustes-guardar', guardarAjustes);
        enlazar('plat-act-comprobar', comprobarActualizaciones);
        enlazar('plat-diag-previsualizar', previsualizarDiagnostico);
        enlazar('plat-diag-crear', crearDiagnostico);
        enlazar('plat-ext-examinar', examinarExtension);
        enlazar('plat-tel-guardar', guardarTelemetria);
        enlazar('plat-tel-borrar', borrarTelemetria);
        enlazar('plat-wh-anadir', anadirWebhook);
        Promise.all([cargarCopias(), cargarAreas(), cargarCredenciales(), cargarAjustes(), cargarSalud(), cargarExtensiones(), cargarTelemetria(), cargarWebhooks(), cargarAuditoria()])
            .catch(() => mensaje(t('Plat_Js_ErrorRed'), true));
    }

    if (raiz) {
        iniciar();
    }

    return { iniciar };
})();
