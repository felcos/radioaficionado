namespace RadioAficionado.Web.Tests.Demo;

/// <summary>Reloj de prueba con un instante fijo.</summary>
internal sealed class RelojFijo(DateTimeOffset instante) : TimeProvider
{
    private readonly DateTimeOffset _instante = instante;

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => _instante;
}
