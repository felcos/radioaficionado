using Microsoft.EntityFrameworkCore;

namespace RadioAficionado.Web.Data;

/// <summary>
/// Unica puerta de confirmacion de las escrituras del contexto de identidad (foro y claves de acceso): todo cambio pendiente
/// se confirma aqui, y las operaciones que tocan varias entidades pueden ejecutarse en una transaccion explicita.
/// </summary>
/// <remarks>
/// Cómo se usa: se inyecta <see cref="IUnidadDeTrabajoIdentidad"/> en lugar de llamar a <c>SaveChangesAsync</c> del contexto.
/// Las escrituras de usuarios las hace <c>UserManager</c> de Identity, que ya confirma por si mismo (fuera de alcance).
/// </remarks>
public interface IUnidadDeTrabajoIdentidad
{
    /// <summary>Confirma todos los cambios pendientes del contexto de identidad.</summary>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Numero de entidades escritas.</returns>
    Task<int> GuardarCambiosAsync(CancellationToken ct = default);

    /// <summary>
    /// Ejecuta una operacion en una transaccion: se confirma todo o nada. En proveedores sin transacciones (InMemory)
    /// se ejecuta sin ella.
    /// </summary>
    /// <typeparam name="T">Tipo del resultado.</typeparam>
    /// <param name="operacion">Operacion a ejecutar (debe usar <see cref="GuardarCambiosAsync"/>).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>El resultado de la operacion.</returns>
    Task<T> EjecutarEnTransaccionAsync<T>(Func<CancellationToken, Task<T>> operacion, CancellationToken ct = default);
}

/// <summary>
/// Implementacion de <see cref="IUnidadDeTrabajoIdentidad"/> sobre <see cref="ContextoIdentidadRadioAficionado"/>.
/// </summary>
public sealed class UnidadDeTrabajoIdentidad : IUnidadDeTrabajoIdentidad
{
    private readonly ContextoIdentidadRadioAficionado _contexto;

    /// <summary>Crea la unidad de trabajo sobre el contexto indicado.</summary>
    /// <param name="contexto">Contexto de identidad.</param>
    public UnidadDeTrabajoIdentidad(ContextoIdentidadRadioAficionado contexto)
    {
        _contexto = contexto ?? throw new ArgumentNullException(nameof(contexto));
    }

    /// <inheritdoc />
    public Task<int> GuardarCambiosAsync(CancellationToken ct = default)
    {
        return _contexto.SaveChangesAsync(ct);
    }

    /// <inheritdoc />
    public async Task<T> EjecutarEnTransaccionAsync<T>(Func<CancellationToken, Task<T>> operacion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(operacion);

        if (!_contexto.Database.IsRelational() || _contexto.Database.CurrentTransaction is not null)
        {
            return await operacion(ct).ConfigureAwait(false);
        }

        await using Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaccion =
            await _contexto.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
        T resultado = await operacion(ct).ConfigureAwait(false);
        await transaccion.CommitAsync(ct).ConfigureAwait(false);
        return resultado;
    }
}
