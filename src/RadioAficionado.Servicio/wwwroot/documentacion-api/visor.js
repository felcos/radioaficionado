'use strict';

/**
 * Visor local de la descripcion OpenAPI de la interfaz del Servicio. Sin recursos externos: pide /api/docs/openapi.json al propio Servicio y
 * pinta cada punto de acceso con su descripcion, el permiso que exige y un ejemplo. Los textos de la propia pagina estan en espanol e ingles
 * (se elige por el idioma del navegador); las descripciones de los puntos de acceso salen de los comentarios del codigo, en espanol.
 */
const VisorApi = (function () {
    const TEXTOS = {
        es: {
            titulo: 'Interfaz local de RadioAficionado',
            intro: 'Todos los puntos de acceso del Servicio local. Los programas externos envian una credencial local: Authorization: Bearer ra_... (se crea en la pantalla Plataforma).',
            cargando: 'Cargando...', listo: '{0} puntos de acceso', error: 'No se pudo cargar la descripcion.', filtrar: 'Filtrar', permiso: 'Permiso', ejemplo: 'Ejemplo', parametros: 'Parametros', salto: 'Saltar al contenido', cuerpo: 'Cuerpo JSON'
        },
        en: {
            titulo: 'RadioAficionado local interface',
            intro: 'All endpoints of the local Service. External programs send a local credential: Authorization: Bearer ra_... (created in the Platform screen).',
            cargando: 'Loading...', listo: '{0} endpoints', error: 'Could not load the description.', filtrar: 'Filter', permiso: 'Permission', ejemplo: 'Example', parametros: 'Parameters', salto: 'Skip to content', cuerpo: 'JSON body'
        }
    };
    const idioma = (navigator.language || 'es').toLowerCase().startsWith('en') ? 'en' : 'es';
    const t = TEXTOS[idioma];
    let puntos = [];

    function elemento(nombre, texto, clase) {
        const el = document.createElement(nombre);
        if (texto !== undefined) { el.textContent = texto; }
        if (clase) { el.className = clase; }
        return el;
    }

    function pintar(filtro) {
        const lista = document.getElementById('doc-lista');
        while (lista.firstChild) { lista.removeChild(lista.firstChild); }
        const f = (filtro || '').toLowerCase();
        const visibles = puntos.filter(p => !f || (p.ruta + ' ' + p.metodo + ' ' + p.resumen + ' ' + p.permiso).toLowerCase().includes(f));
        visibles.forEach(p => {
            const articulo = elemento('details', undefined, 'doc-punto');
            const resumen = elemento('summary');
            resumen.appendChild(elemento('span', p.metodo, 'doc-metodo doc-metodo-' + p.metodo.toLowerCase()));
            resumen.appendChild(elemento('code', ' ' + p.ruta));
            resumen.appendChild(elemento('span', ' - ' + p.resumen, 'doc-resumen'));
            articulo.appendChild(resumen);
            articulo.appendChild(elemento('p', t.permiso + ': ' + p.permiso));
            if (p.parametros.length > 0) {
                articulo.appendChild(elemento('p', t.parametros + ': ' + p.parametros.join(', ')));
            }
            if (p.cuerpo) { articulo.appendChild(elemento('p', t.cuerpo)); }
            articulo.appendChild(elemento('p', t.ejemplo + ':'));
            articulo.appendChild(elemento('pre', p.ejemplo, 'doc-ejemplo'));
            lista.appendChild(articulo);
        });
        document.getElementById('doc-estado').textContent = t.listo.replace('{0}', String(visibles.length));
    }

    async function iniciar() {
        document.documentElement.lang = idioma;
        document.getElementById('doc-titulo').textContent = t.titulo;
        document.getElementById('doc-intro').textContent = t.intro;
        document.getElementById('doc-estado').textContent = t.cargando;
        document.getElementById('doc-filtro-etiqueta').textContent = t.filtrar;
        document.querySelector('.doc-salto').textContent = t.salto;
        try {
            const r = await fetch('/api/docs/openapi.json');
            if (!r.ok) { throw new Error(String(r.status)); }
            const doc = await r.json();
            puntos = [];
            Object.keys(doc.paths).sort().forEach(ruta => {
                Object.keys(doc.paths[ruta]).forEach(metodo => {
                    const o = doc.paths[ruta][metodo];
                    puntos.push({
                        ruta, metodo: metodo.toUpperCase(), resumen: o.summary, permiso: o['x-permiso'], ejemplo: o['x-ejemplo'],
                        parametros: (o.parameters || []).map(x => x.name + ' (' + x.in + ')'), cuerpo: Boolean(o.requestBody)
                    });
                });
            });
            pintar('');
            document.getElementById('doc-filtro').addEventListener('input', e => pintar(e.target.value));
        } catch {
            document.getElementById('doc-estado').textContent = t.error;
        }
    }

    iniciar();
    return { iniciar };
})();
