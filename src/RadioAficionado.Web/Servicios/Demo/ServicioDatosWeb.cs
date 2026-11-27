using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Web.Servicios.Demo;

/// <summary>De donde salen los datos que se muestran a un visitante de la Web.</summary>
public enum OrigenDatosWeb
{
    /// <summary>Datos de demostracion simulados (visitante sin sesion o demostracion pedida de forma explicita).</summary>
    Demo,

    /// <summary>Contactos propios del usuario con sesion.</summary>
    Propios,

    /// <summary>Usuario con sesion pero sin indicativo valido en su perfil: no hay datos propios y no se sustituyen por demo.</summary>
    SinIndicativo
}

/// <summary>Resultado de pedir los contactos que le corresponden a un visitante.</summary>
/// <param name="Origen">Origen de los datos.</param>
/// <param name="Qsos">Contactos (mas reciente primero). Vacio si falta el indicativo.</param>
/// <param name="Indicativo">Indicativo del usuario (o el ficticio de la demo).</param>
public sealed record ResultadoDatosWeb(OrigenDatosWeb Origen, IReadOnlyList<Qso> Qsos, string? Indicativo)
{
    /// <summary>True si los datos son simulados.</summary>
    public bool EsDemo => Origen == OrigenDatosWeb.Demo;
}

/// <summary>
/// Regla unica "sin sesion = demostracion; con sesion = tus datos" para Logbook, Estadisticas y Mapa. La demostracion y los datos
/// reales nunca se mezclan y la demostracion no pasa por la base de datos.
/// </summary>
public interface IServicioDatosWeb
{
    /// <summary>Obtiene los contactos que debe ver el visitante.</summary>
    /// <param name="usuario">Usuario de la peticion (anonimo o con sesion).</param>
    /// <param name="forzarDemo">True si un usuario con sesion pide la demostracion de forma explicita.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Origen, contactos e indicativo.</returns>
    Task<ResultadoDatosWeb> ObtenerQsosAsync(ClaimsPrincipal usuario, bool forzarDemo, CancellationToken ct);
}

/// <summary>Implementacion por defecto de <see cref="IServicioDatosWeb"/>.</summary>
public sealed class ServicioDatosWeb(
    IRepositorioQso repositorioQso,
    UserManager<UsuarioRadio> gestorUsuarios,
    IProveedorDatosDemoWeb proveedorDemo) : IServicioDatosWeb
{
    private readonly IRepositorioQso _repositorioQso = repositorioQso;
    private readonly UserManager<UsuarioRadio> _gestorUsuarios = gestorUsuarios;
    private readonly IProveedorDatosDemoWeb _proveedorDemo = proveedorDemo;

    /// <inheritdoc />
    public async Task<ResultadoDatosWeb> ObtenerQsosAsync(ClaimsPrincipal usuario, bool forzarDemo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usuario);

        bool autenticado = usuario.Identity?.IsAuthenticated == true;
        if (!autenticado || forzarDemo)
        {
            return new ResultadoDatosWeb(OrigenDatosWeb.Demo, _proveedorDemo.ObtenerQsos(), _proveedorDemo.IndicativoDemo);
        }

        UsuarioRadio? perfil = await _gestorUsuarios.GetUserAsync(usuario);
        Indicativo? propio = ParsearIndicativo(perfil?.Indicativo);
        if (propio is null)
        {
            return new ResultadoDatosWeb(OrigenDatosWeb.SinIndicativo, Array.Empty<Qso>(), null);
        }

        IReadOnlyList<Qso> coincidencias = await _repositorioQso.BuscarPorIndicativoAsync(propio.Value, ct);
        IReadOnlyList<Qso> propios = coincidencias
            .Where(q => q.IndicativoPropio.Valor == propio.Value.Valor)
            .OrderByDescending(q => q.FechaHoraInicio)
            .ToList();
        return new ResultadoDatosWeb(OrigenDatosWeb.Propios, propios, propio.Value.Valor);
    }

    private static Indicativo? ParsearIndicativo(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return null;
        }

        try
        {
            return new Indicativo(texto.Trim().ToUpperInvariant());
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}

/// <summary>Filtrado y paginado en memoria de contactos (misma semantica que el logbook publico).</summary>
public static class ConsultaQsosEnMemoria
{
    /// <summary>Aplica un filtro a una lista de contactos.</summary>
    /// <param name="qsos">Contactos de partida.</param>
    /// <param name="filtro">Filtro opcional (indicativo parcial del contacto, banda, modo y rango de fechas).</param>
    /// <returns>Contactos que cumplen el filtro, en el mismo orden.</returns>
    public static IReadOnlyList<Qso> Filtrar(IReadOnlyList<Qso> qsos, FiltroQso? filtro)
    {
        ArgumentNullException.ThrowIfNull(qsos);
        if (filtro is null)
        {
            return qsos;
        }

        IEnumerable<Qso> consulta = qsos;
        if (!string.IsNullOrWhiteSpace(filtro.Indicativo))
        {
            consulta = consulta.Where(q => q.IndicativoContacto.Valor.Contains(filtro.Indicativo, StringComparison.OrdinalIgnoreCase));
        }

        if (filtro.Banda.HasValue)
        {
            consulta = consulta.Where(q => q.Frecuencia.ObtenerBanda() == filtro.Banda);
        }

        if (filtro.Modo.HasValue)
        {
            consulta = consulta.Where(q => q.Modo == filtro.Modo);
        }

        if (filtro.FechaDesde.HasValue)
        {
            consulta = consulta.Where(q => q.FechaHoraInicio >= filtro.FechaDesde.Value);
        }

        if (filtro.FechaHasta.HasValue)
        {
            consulta = consulta.Where(q => q.FechaHoraInicio < filtro.FechaHasta.Value.AddDays(1));
        }

        return consulta.ToList();
    }

    /// <summary>Filtra y devuelve una pagina.</summary>
    /// <param name="qsos">Contactos de partida.</param>
    /// <param name="pagina">Numero de pagina (base 1).</param>
    /// <param name="tamano">Elementos por pagina.</param>
    /// <param name="filtro">Filtro opcional.</param>
    /// <returns>Pagina y total de elementos que cumplen el filtro.</returns>
    public static ResultadoPaginado<Qso> Paginar(IReadOnlyList<Qso> qsos, int pagina, int tamano, FiltroQso? filtro)
    {
        IReadOnlyList<Qso> filtrados = Filtrar(qsos, filtro);
        int omitir = Math.Max(0, (Math.Max(1, pagina) - 1) * Math.Max(1, tamano));
        IReadOnlyList<Qso> elementos = filtrados.Skip(omitir).Take(Math.Max(1, tamano)).ToList();
        return new ResultadoPaginado<Qso>(elementos, filtrados.Count);
    }
}
