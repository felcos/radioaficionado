using RadioAficionado.Aplicacion.Interoperabilidad;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;

namespace RadioAficionado.Aplicacion.Tests.Interoperabilidad;

/// <summary>Reloj controlable para probar caducidades.</summary>
internal sealed class RelojFalso : TimeProvider
{
    private DateTimeOffset _ahora;

    public RelojFalso(DateTimeOffset inicio)
    {
        _ahora = inicio;
    }

    public override DateTimeOffset GetUtcNow() => _ahora;

    public void Avanzar(TimeSpan intervalo)
    {
        _ahora += intervalo;
    }
}

/// <summary>Construye contactos e indices de prueba.</summary>
internal static class AyudantesInterop
{
    public static Qso CrearQso(string indicativo, double mhz, ModoOperacion modo, string? grid = null, DateTimeOffset? fecha = null)
    {
        Qso qso = Qso.Crear(
            new Indicativo("EA4TST"),
            new Indicativo(indicativo),
            fecha ?? DateTimeOffset.UtcNow.AddDays(-1),
            Frecuencia.DesdeMHz(mhz),
            modo,
            "-10",
            localizadorContacto: grid is null ? null : new Localizador(grid));
        return qso;
    }

    /// <summary>Logbook de referencia de las pruebas de necesidades.</summary>
    public static (IndiceLogbook Indice, ProveedorResolutorEntidades Resolutor, Qso[] Qsos) CrearIndiceReferencia(bool confirmaciones = true)
    {
        ProveedorResolutorEntidades resolutor = new();
        IndiceLogbook indice = new(resolutor);
        Qso ea = CrearQso("EA4ABC", 14.074, ModoOperacion.FT8, "IN80");
        Qso dl = CrearQso("DL1AAA", 7.030, ModoOperacion.CW, "JO31");
        Qso w1 = CrearQso("W1AW", 14.250, ModoOperacion.SSB, "FN31");
        Qso ja = CrearQso("JA1XYZ", 21.074, ModoOperacion.FT8, "PM95");
        Qso[] qsos = { ea, dl, w1, ja };
        HashSet<Guid> confirmados = confirmaciones ? new HashSet<Guid> { dl.Id, w1.Id } : new HashSet<Guid>();
        indice.Reconstruir(qsos, confirmados, confirmaciones);
        return (indice, resolutor, qsos);
    }

    public static EvaluadorNecesidades CrearEvaluadorReferencia(bool confirmaciones = true)
    {
        (IndiceLogbook indice, ProveedorResolutorEntidades resolutor, _) = CrearIndiceReferencia(confirmaciones);
        return new EvaluadorNecesidades(indice, resolutor);
    }

    public static DecodificacionRoster Decodificacion(
        string indicativo,
        string mensaje,
        DateTimeOffset hora,
        string? grid = null,
        BandaRadio? banda = BandaRadio.Banda20m,
        ModoOperacion? modo = ModoOperacion.FT8,
        string origen = "local")
    {
        return new DecodificacionRoster(
            indicativo,
            null,
            hora,
            mensaje,
            grid,
            -10,
            0.1,
            1500,
            banda,
            modo,
            origen,
            AnalizadorMensajeCq.AnalizarCq(mensaje),
            null);
    }
}
