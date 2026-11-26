using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using RadioAficionado.Web.Data;

namespace RadioAficionado.Web.Servicios;

/// <summary>
/// Implementacion con SQL parametrizado sobre <c>usuarios.preferencias_ui</c>. No se mapea la columna en la
/// entidad de Identity a proposito: asi, mientras la migracion no este aplicada en produccion, ninguna
/// consulta existente sobre <c>usuarios</c> falla (Riesgo 3 del PRP de temas).
/// </summary>
public sealed class RepositorioPreferenciasUi : IRepositorioPreferenciasUi
{
    private const string ColumnaInexistente = "42703";

    private readonly ContextoIdentidadRadioAficionado _contexto;
    private readonly ILogger<RepositorioPreferenciasUi> _logger;

    /// <summary>
    /// Crea el repositorio.
    /// </summary>
    /// <param name="contexto">Contexto de identidad.</param>
    /// <param name="logger">Logger.</param>
    public RepositorioPreferenciasUi(ContextoIdentidadRadioAficionado contexto, ILogger<RepositorioPreferenciasUi> logger)
    {
        _contexto = contexto ?? throw new ArgumentNullException(nameof(contexto));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <inheritdoc />
    public async Task<string?> ObtenerJsonAsync(string usuarioId, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(usuarioId);

        try
        {
            List<string> filas = await _contexto.Database
                .SqlQuery<string>($"SELECT preferencias_ui::text AS \"Value\" FROM usuarios WHERE \"Id\" = {usuarioId} AND preferencias_ui IS NOT NULL")
                .ToListAsync(ct);
            return filas.Count > 0 ? filas[0] : null;
        }
        catch (DbException ex) when (EsColumnaInexistente(ex))
        {
            _logger.LogWarning("La columna usuarios.preferencias_ui aun no existe; se usan las preferencias por defecto.");
            return null;
        }
    }

    /// <inheritdoc />
    public async Task<bool> GuardarJsonAsync(string usuarioId, string json, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(usuarioId);
        ArgumentNullException.ThrowIfNull(json);

        try
        {
            await _contexto.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE usuarios SET preferencias_ui = {json}::jsonb WHERE \"Id\" = {usuarioId}", ct);
            return true;
        }
        catch (DbException ex) when (EsColumnaInexistente(ex))
        {
            _logger.LogWarning("No se pueden guardar preferencias: la columna usuarios.preferencias_ui aun no existe.");
            return false;
        }
    }

    private static bool EsColumnaInexistente(DbException ex)
    {
        return string.Equals(ex.SqlState, ColumnaInexistente, StringComparison.Ordinal);
    }
}
