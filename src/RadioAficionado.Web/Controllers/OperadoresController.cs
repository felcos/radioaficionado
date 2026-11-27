using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Web.ViewModels;

namespace RadioAficionado.Web.Controllers;

/// <summary>
/// Controlador para el directorio público de operadores y sus perfiles públicos.
/// </summary>
public class OperadoresController(
    UserManager<UsuarioRadio> userManager,
    IRepositorioQso repositorioQso,
    ILogger<OperadoresController> logger) : Controller
{
    private readonly UserManager<UsuarioRadio> _userManager = userManager;
    private readonly IRepositorioQso _repositorioQso = repositorioQso;
    private readonly ILogger<OperadoresController> _logger = logger;

    private const int TamanoPaginaPorDefecto = 20;

    /// <summary>
    /// Muestra el listado paginado de operadores registrados, con búsqueda por indicativo o nombre.
    /// </summary>
    /// <param name="pagina">Número de página (base 1).</param>
    /// <param name="busqueda">Término de búsqueda por indicativo o nombre.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Vista con el listado de operadores.</returns>
    [HttpGet]
    public async Task<IActionResult> Index(int pagina = 1, string? busqueda = null, CancellationToken ct = default)
    {
        if (pagina < 1)
        {
            pagina = 1;
        }

        _logger.LogDebug("Cargando directorio de operadores - Página: {Pagina}, Búsqueda: {Busqueda}", pagina, busqueda);

        // La cuenta reservada "usuario eliminado" (autor de los mensajes del foro de cuentas borradas) no es un operador.
        IQueryable<UsuarioRadio> consulta = _userManager.Users.AsNoTracking().Where(u => u.Id != Servicios.Admin.ServicioEliminacionUsuarios.IdUsuarioEliminado);

        if (!string.IsNullOrWhiteSpace(busqueda))
        {
            string terminoBusqueda = busqueda.Trim().ToUpperInvariant();
            consulta = consulta.Where(u =>
                u.Indicativo.ToUpper().Contains(terminoBusqueda) ||
                u.Nombre.ToUpper().Contains(terminoBusqueda));
        }

        int totalElementos = await consulta.CountAsync(ct);

        List<UsuarioRadio> usuarios = await consulta
            .OrderBy(u => u.Indicativo)
            .Skip((pagina - 1) * TamanoPaginaPorDefecto)
            .Take(TamanoPaginaPorDefecto)
            .ToListAsync(ct);

        // Regla "anonimo = demo, logado = lo suyo" (auditoria 2026-11-27, H3): el directorio es publico, asi que NO publica el log real.
        // Solo la fila del propio usuario con sesion lleva su recuento (una consulta acotada a su indicativo, sin cargar toda la tabla).
        string? idActual = User?.FindFirstValue(ClaimTypes.NameIdentifier);
        UsuarioRadio? propio = string.IsNullOrWhiteSpace(idActual) ? null : usuarios.FirstOrDefault(u => u.Id == idActual);
        int totalPropio = 0;
        if (propio is not null && TryParsearIndicativo(propio.Indicativo, out Indicativo indicativoPropio))
        {
            IReadOnlyList<Qso> propios = await _repositorioQso.BuscarPorIndicativoAsync(indicativoPropio, ct);
            totalPropio = propios.Count(q => q.IndicativoPropio.Valor.Equals(propio.Indicativo, StringComparison.OrdinalIgnoreCase));
        }

        List<OperadorResumenViewModel> operadores = usuarios.Select(u =>
        {
            int totalQsos = propio is not null && u.Id == propio.Id ? totalPropio : 0;

            return new OperadorResumenViewModel
            {
                Indicativo = u.Indicativo,
                Nombre = u.Nombre,
                Localizador = u.Localizador,
                FechaRegistro = u.FechaRegistro,
                TotalQsos = totalQsos
            };
        }).ToList();

        OperadoresIndexViewModel viewModel = new()
        {
            Operadores = operadores,
            PaginaActual = pagina,
            TamanoPagina = TamanoPaginaPorDefecto,
            TotalElementos = totalElementos,
            Busqueda = busqueda
        };

        return View(viewModel);
    }

    /// <summary>
    /// Muestra el perfil público de un operador identificado por su indicativo.
    /// Incluye estadísticas de QSOs, bandas favoritas y últimos contactos.
    /// </summary>
    /// <param name="indicativo">Indicativo del operador a consultar.</param>
    /// <param name="ct">Token de cancelación.</param>
    /// <returns>Vista con el perfil público del operador, o NotFound si no existe.</returns>
    [HttpGet]
    public async Task<IActionResult> Perfil(string indicativo, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(indicativo))
        {
            return NotFound();
        }

        _logger.LogDebug("Cargando perfil público del operador: {Indicativo}", indicativo);

        UsuarioRadio? usuario = await _userManager.Users
            .AsNoTracking()
            .Where(u => u.Id != Servicios.Admin.ServicioEliminacionUsuarios.IdUsuarioEliminado)
            .FirstOrDefaultAsync(u => u.Indicativo == indicativo.ToUpperInvariant(), ct);

        if (usuario is null)
        {
            _logger.LogWarning("Operador no encontrado: {Indicativo}", indicativo);
            return NotFound();
        }

        // Los contactos reales solo los ve el propio operador con sesion; el resto ve el perfil sin log (H3, auditoria 2026-11-27).
        // Ademas, un indicativo que no cumple el objeto de valor ya no provoca un 500 (L4).
        IReadOnlyList<Qso> qsosPropios = Array.Empty<Qso>();
        string? idActual = User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!string.IsNullOrWhiteSpace(idActual)
            && idActual == usuario.Id
            && TryParsearIndicativo(usuario.Indicativo, out Indicativo indicativoObjeto))
        {
            IReadOnlyList<Qso> qsosDelOperador = await _repositorioQso.BuscarPorIndicativoAsync(indicativoObjeto, ct);
            qsosPropios = qsosDelOperador
                .Where(q => q.IndicativoPropio.Valor.Equals(usuario.Indicativo, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        int indicativosUnicos = qsosPropios
            .Select(q => q.IndicativoContacto.Valor)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        IReadOnlyList<BandaFavoritaViewModel> bandasFavoritas = qsosPropios
            .Select(q => q.Frecuencia.ObtenerBanda())
            .Where(b => b.HasValue)
            .GroupBy(b => b!.Value)
            .OrderByDescending(g => g.Count())
            .Take(5)
            .Select(g => new BandaFavoritaViewModel
            {
                Nombre = Servicios.Idiomas.EtiquetasRadioWeb.Banda(g.Key),
                CantidadQsos = g.Count()
            })
            .ToList();

        IReadOnlyList<QsoResumenViewModel> ultimosQsos = qsosPropios
            .OrderByDescending(q => q.FechaHoraInicio)
            .Take(10)
            .Select(q =>
            {
                BandaRadio? banda = q.Frecuencia.ObtenerBanda();
                return new QsoResumenViewModel
                {
                    Id = q.Id,
                    IndicativoPropio = q.IndicativoPropio.Valor,
                    IndicativoContacto = q.IndicativoContacto.Valor,
                    FechaHora = q.FechaHoraInicio,
                    Frecuencia = q.Frecuencia.ToString(),
                    Modo = q.Modo.ToString(),
                    Banda = Servicios.Idiomas.EtiquetasRadioWeb.Banda(banda)
                };
            })
            .ToList();

        PerfilPublicoViewModel viewModel = new()
        {
            Indicativo = usuario.Indicativo,
            Nombre = usuario.Nombre,
            Localizador = usuario.Localizador,
            Biografia = usuario.Biografia,
            RegionItu = usuario.RegionItu,
            FechaRegistro = usuario.FechaRegistro,
            TotalQsos = qsosPropios.Count,
            IndicativosUnicos = indicativosUnicos,
            BandasFavoritas = bandasFavoritas,
            UltimosQsos = ultimosQsos
        };

        return View(viewModel);
    }

    /// <summary>
    /// Endpoint JSON que retorna los datos de QSOs con localizador de un operador
    /// para mostrar en el mapa de contactos del perfil publico.
    /// </summary>
    /// <param name="indicativo">Indicativo del operador.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Lista JSON de contactos con coordenadas geograficas.</returns>
    [HttpGet]
    public async Task<IActionResult> MapaDatosOperador(string indicativo, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(indicativo))
        {
            return Json(Array.Empty<MapaContactoViewModel>());
        }

        _logger.LogDebug("Obteniendo datos de mapa para operador: {Indicativo}", indicativo);

        // Solo el propio operador con sesion obtiene sus contactos; anonimo u otro usuario recibe una lista vacia (H3).
        UsuarioRadio? actual = User?.Identity?.IsAuthenticated == true ? await _userManager.GetUserAsync(User) : null;
        if (actual is null
            || !string.Equals(actual.Indicativo, indicativo.Trim(), StringComparison.OrdinalIgnoreCase)
            || !TryParsearIndicativo(indicativo.Trim().ToUpperInvariant(), out Indicativo indicativoObjeto))
        {
            return Json(Array.Empty<MapaContactoViewModel>());
        }

        IReadOnlyList<Qso> qsosDelOperador = await _repositorioQso.BuscarPorIndicativoAsync(indicativoObjeto, ct);

        IReadOnlyList<MapaContactoViewModel> marcadores = qsosDelOperador
            .Where(q => q.IndicativoPropio.Valor.Equals(indicativo, StringComparison.OrdinalIgnoreCase)
                        && q.LocalizadorContacto.HasValue)
            .Select(q =>
            {
                Coordenadas coordenadas = q.LocalizadorContacto!.Value.ObtenerCoordenadas();
                BandaRadio? banda = q.Frecuencia.ObtenerBanda();

                return new MapaContactoViewModel
                {
                    Latitud = coordenadas.Latitud,
                    Longitud = coordenadas.Longitud,
                    Indicativo = q.IndicativoContacto.Valor,
                    Fecha = q.FechaHoraInicio.ToString("yyyy-MM-dd HH:mm UTC"),
                    Banda = Servicios.Idiomas.EtiquetasRadioWeb.Banda(banda),
                    Modo = q.Modo.ToString(),
                    Localizador = q.LocalizadorContacto!.Value.Valor
                };
            })
            .ToList();

        return Json(marcadores);
    }

    /// <summary>Intenta construir un indicativo sin lanzar si el texto no cumple el objeto de valor.</summary>
    private static bool TryParsearIndicativo(string? texto, out Indicativo indicativo)
    {
        indicativo = default;
        if (string.IsNullOrWhiteSpace(texto))
        {
            return false;
        }

        try
        {
            indicativo = new Indicativo(texto.Trim().ToUpperInvariant());
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
