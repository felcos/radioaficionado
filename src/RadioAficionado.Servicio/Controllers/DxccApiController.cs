using RadioAficionado.Compartido.Idiomas;
using Microsoft.AspNetCore.Mvc;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Dxcc;
using RadioAficionado.Dominio.Interfaces;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>
/// API REST para consultar el estado DXCC del operador, cruzando el catalogo
/// de entidades DXCC con los QSOs registrados en el logbook.
/// </summary>
[Route("api/dxcc")]
[ApiController]
public sealed class DxccApiController : ControllerBase
{
    private readonly IRepositorioQso _repositorioQso;
    private readonly IRepositorioConfirmaciones? _repositorioConfirmaciones;

    /// <summary>
    /// Crea el controlador API de DXCC.
    /// </summary>
    /// <param name="repositorioQso">Repositorio de contactos.</param>
    /// <param name="repositorioConfirmaciones">
    /// Repositorio de confirmaciones. Con él, "confirmado" significa tener una confirmación real (LoTW, eQSL o QSL de papel);
    /// sin él se conserva el comportamiento heredado (flag de sincronización), que no es una confirmación.
    /// </param>
    public DxccApiController(IRepositorioQso repositorioQso, IRepositorioConfirmaciones? repositorioConfirmaciones = null)
    {
        _repositorioQso = repositorioQso ?? throw new ArgumentNullException(nameof(repositorioQso));
        _repositorioConfirmaciones = repositorioConfirmaciones;
    }

    /// <summary>
    /// Obtiene la lista de entidades DXCC activas con su estado trabajado/confirmado por banda.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> ObtenerEntidadesDxcc(
        [FromQuery] string? banda = null,
        [FromQuery] string? estado = null,
        CancellationToken ct = default)
    {
        IReadOnlyList<EntidadDxcc> entidadesActivas = CatalogoDxcc.ObtenerActivas();
        IReadOnlyList<RadioAficionado.Dominio.Entidades.Qso> todosLosQsos = await _repositorioQso
            .ObtenerTodosAsync(ct)
            .ConfigureAwait(false);

        // Contactos con confirmación real (solo estado Confirmado; un contacto solo Enviado NO cuenta).
        HashSet<Guid>? idsConfirmados = null;
        if (_repositorioConfirmaciones is not null)
        {
            IReadOnlyList<RegistroConfirmacion> registros = await _repositorioConfirmaciones
                .ObtenerTodosAsync(ct)
                .ConfigureAwait(false);
            idsConfirmados = ConfirmacionesParaPremios.Desde(registros).Select(c => c.QsoId).ToHashSet();
        }

        // Agrupar QSOs por prefijo DXCC y banda
        Dictionary<string, HashSet<string>> trabajadosPorEntidad = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, HashSet<string>> confirmadosPorEntidad = new(StringComparer.OrdinalIgnoreCase);

        string[] bandasHf = ["160m", "80m", "40m", "20m", "15m", "10m"];

        foreach (RadioAficionado.Dominio.Entidades.Qso qso in todosLosQsos)
        {
            EntidadDxcc? entidad = CatalogoDxcc.ObtenerPorIndicativo(qso.IndicativoContacto);
            if (entidad is null || entidad.Eliminada)
            {
                continue;
            }

            string bandaQso = qso.Frecuencia.ObtenerBanda()?.ToString() ?? "";
            string bandaCorta = ConvertirBandaACorta(bandaQso);
            if (string.IsNullOrWhiteSpace(bandaCorta))
            {
                continue;
            }

            string clave = entidad.Prefijo;

            if (!trabajadosPorEntidad.ContainsKey(clave))
            {
                trabajadosPorEntidad[clave] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }
            trabajadosPorEntidad[clave].Add(bandaCorta);

            // Sin servicio de confirmaciones no hay confirmaciones: "Sincronizado" es el flag de sincronizacion con la web, nunca una confirmacion.
            bool confirmado = idsConfirmados is not null && idsConfirmados.Contains(qso.Id);
            if (confirmado)
            {
                if (!confirmadosPorEntidad.ContainsKey(clave))
                {
                    confirmadosPorEntidad[clave] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                }
                confirmadosPorEntidad[clave].Add(bandaCorta);
            }
        }

        List<object> entidadesDto = new();
        int totalTrabajados = 0;
        int totalConfirmados = 0;

        foreach (EntidadDxcc entidad in entidadesActivas)
        {
            Dictionary<string, string> estadoPorBanda = new();
            bool entidadTrabajada = false;
            bool entidadConfirmada = false;

            foreach (string b in bandasHf)
            {
                bool trabajado = trabajadosPorEntidad.TryGetValue(entidad.Prefijo, out HashSet<string>? tSet)
                    && tSet.Contains(b);
                bool confirmado = confirmadosPorEntidad.TryGetValue(entidad.Prefijo, out HashSet<string>? cSet)
                    && cSet.Contains(b);

                if (confirmado)
                {
                    estadoPorBanda[b] = "confirmado";
                    entidadConfirmada = true;
                    entidadTrabajada = true;
                }
                else if (trabajado)
                {
                    estadoPorBanda[b] = "trabajado";
                    entidadTrabajada = true;
                }
                else
                {
                    estadoPorBanda[b] = "necesitado";
                }
            }

            // Aplicar filtro de banda
            if (!string.IsNullOrWhiteSpace(banda) && estadoPorBanda.ContainsKey(banda))
            {
                string estadoBanda = estadoPorBanda[banda];
                if (!string.IsNullOrWhiteSpace(estado) && estadoBanda != estado)
                {
                    continue;
                }
            }
            else if (!string.IsNullOrWhiteSpace(estado))
            {
                string estadoEntidad = entidadConfirmada ? "confirmado"
                    : entidadTrabajada ? "trabajado"
                    : "necesitado";
                if (estadoEntidad != estado)
                {
                    continue;
                }
            }

            if (entidadTrabajada) { totalTrabajados++; }
            if (entidadConfirmada) { totalConfirmados++; }

            entidadesDto.Add(new
            {
                numero = entidad.Numero,
                nombre = NombresRadio.Entidad(entidad.Nombre, System.Globalization.CultureInfo.CurrentUICulture.Name),
                prefijo = entidad.Prefijo,
                continente = entidad.Continente,
                bandas = estadoPorBanda
            });
        }

        object respuesta = new
        {
            trabajados = totalTrabajados,
            confirmados = totalConfirmados,
            total = entidadesActivas.Count,
            entidades = entidadesDto
        };

        return Ok(respuesta);
    }

    /// <summary>
    /// Convierte el nombre del enum BandaRadio a formato corto (ej. "Banda20m" a "20m").
    /// </summary>
    private static string ConvertirBandaACorta(string bandaEnum)
    {
        if (string.IsNullOrWhiteSpace(bandaEnum))
        {
            return "";
        }

        // El enum tiene formato "Banda160m", "Banda80m", etc.
        if (bandaEnum.StartsWith("Banda", StringComparison.OrdinalIgnoreCase))
        {
            return bandaEnum[5..].ToLowerInvariant();
        }

        return bandaEnum.ToLowerInvariant();
    }
}
