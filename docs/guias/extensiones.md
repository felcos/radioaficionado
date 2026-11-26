# Guia de extensiones

Las extensiones amplian RadioAficionado **sin tocar su codigo**. Nunca se carga codigo de una extension dentro de la aplicacion (ADR-034): hay dos tipos.

- **`datos`**: aportan temas, idiomas, plantillas o tablas (ficheros que la aplicacion lee).
- **`proceso`**: un programa externo que tu lanzas y que usa una **credencial local** con los permisos que concedas.

## Estructura

Una carpeta con un `extension.json` y los ficheros que declara:

```json
{
  "id": "mi-extension",
  "nombre": "Mi extension",
  "version": "1.0.0",
  "tipo": "datos",
  "descripcion": "Para que sirve (se muestra al conceder permisos).",
  "permisos": ["lectura"],
  "contribuciones": [ { "tipo": "tema", "fichero": "mi-tema.json" } ]
}
```

Para una extension de proceso: `"tipo": "proceso"` y `"comando": "programa.exe"` (ruta relativa a la carpeta) en lugar de `contribuciones`. La aplicacion **no lo ejecuta**.

Reglas del manifiesto: `id` en minusculas, digitos, punto y guion (3 a 64 caracteres); `version` tipo `1.0` o `1.0.0`; `tipo` `datos` o `proceso`; permisos entre `lectura`, `escritura-log`, `control` y `config`; tipos de contribucion `tema`, `idioma`, `plantilla` y `tabla`; las rutas son relativas y no pueden salir de la carpeta (`..`, raiz o unidad se rechazan). Los ficheros declarados deben existir.

## Instalar

1. Pantalla **Plataforma > Extensiones**: indica la carpeta, pulsa **Examinar** (ves el manifiesto y los permisos que pide) y marca solo los que quieras conceder.
2. Una extension de proceso recibe su credencial **una sola vez**: guardala en el programa. Solo tiene los permisos que concediste.
3. Cada cambio de permisos anula la credencial anterior y crea otra. **Desinstalar** quita ficheros, datos y credenciales.

Por la interfaz local: `POST /api/plataforma/extensiones/examinar`, `.../instalar`, `PUT .../{id}/permisos`, `DELETE .../{id}` (ver `/api/docs`).

## Seguridad

- Los permisos concedidos viven fuera de la carpeta de la extension; ni ella ni un paquete importado pueden concederselos.
- Pide solo lo necesario: `control` permite transmitir; `config` permite cambiar ajustes y credenciales.
- Todo cambio de permisos queda en el registro de cambios de la pantalla Plataforma.
- El formato de un paquete de idioma lo fija el PRP de i18n web; hasta entonces un idioma como extension es solo un fichero de datos que la aplicacion aun no carga en caliente (ver `DEUDA.md`).
