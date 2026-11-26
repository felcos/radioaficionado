namespace RadioAficionado.Compartido.Temas;

/// <summary>
/// Nombres de los tokens semanticos (valores con nombre por funcion) que define cada tema.
/// En CSS cada token es la variable <c>--tema-{nombre}</c>. Las vistas solo usan estos nombres.
/// </summary>
public static class NombresToken
{
    /// <summary>Fondo de la pagina.</summary>
    public const string Fondo = "fondo";
    /// <summary>Fondo de tarjetas y paneles elevados.</summary>
    public const string FondoElevado = "fondo-elevado";
    /// <summary>Fondo de campos, pozos y zonas hundidas.</summary>
    public const string FondoHundido = "fondo-hundido";
    /// <summary>Fondo de un elemento bajo el cursor o seleccionado.</summary>
    public const string FondoHover = "fondo-hover";
    /// <summary>Texto principal.</summary>
    public const string Texto = "texto";
    /// <summary>Texto secundario (etiquetas, ayudas).</summary>
    public const string TextoTenue = "texto-tenue";
    /// <summary>Linea decorativa de separacion (no informativa).</summary>
    public const string BordeSuave = "borde-suave";
    /// <summary>Borde de controles y limites informativos (3:1 contra el fondo).</summary>
    public const string Borde = "borde";
    /// <summary>Color de acento (enlaces, controles activos).</summary>
    public const string Acento = "acento";
    /// <summary>Acento al pasar el cursor.</summary>
    public const string AcentoHover = "acento-hover";
    /// <summary>Texto sobre relleno de acento.</summary>
    public const string SobreAcento = "sobre-acento";
    /// <summary>Anillo de foco de teclado.</summary>
    public const string Foco = "foco";

    /// <summary>Estado correcto (texto e iconos sobre el fondo).</summary>
    public const string Correcto = "correcto";
    /// <summary>Superficie suave de estado correcto.</summary>
    public const string CorrectoFondo = "correcto-fondo";
    /// <summary>Texto sobre la superficie de estado correcto.</summary>
    public const string CorrectoTexto = "correcto-texto";
    /// <summary>Texto sobre relleno solido de estado correcto.</summary>
    public const string SobreCorrecto = "sobre-correcto";

    /// <summary>Estado de error.</summary>
    public const string Error = "error";
    /// <summary>Superficie suave de estado de error.</summary>
    public const string ErrorFondo = "error-fondo";
    /// <summary>Texto sobre la superficie de estado de error.</summary>
    public const string ErrorTexto = "error-texto";
    /// <summary>Texto sobre relleno solido de estado de error.</summary>
    public const string SobreError = "sobre-error";

    /// <summary>Estado de aviso.</summary>
    public const string Aviso = "aviso";
    /// <summary>Superficie suave de estado de aviso.</summary>
    public const string AvisoFondo = "aviso-fondo";
    /// <summary>Texto sobre la superficie de estado de aviso.</summary>
    public const string AvisoTexto = "aviso-texto";
    /// <summary>Texto sobre relleno solido de estado de aviso.</summary>
    public const string SobreAviso = "sobre-aviso";

    /// <summary>Estado informativo.</summary>
    public const string Info = "info";
    /// <summary>Superficie suave de estado informativo.</summary>
    public const string InfoFondo = "info-fondo";
    /// <summary>Texto sobre la superficie de estado informativo.</summary>
    public const string InfoTexto = "info-texto";
    /// <summary>Texto sobre relleno solido de estado informativo.</summary>
    public const string SobreInfo = "sobre-info";

    /// <summary>Todos los tokens obligatorios de un tema, en orden estable.</summary>
    public static readonly IReadOnlyList<string> Todos = new[]
    {
        Fondo, FondoElevado, FondoHundido, FondoHover, Texto, TextoTenue, BordeSuave, Borde,
        Acento, AcentoHover, SobreAcento, Foco,
        Correcto, CorrectoFondo, CorrectoTexto, SobreCorrecto,
        Error, ErrorFondo, ErrorTexto, SobreError,
        Aviso, AvisoFondo, AvisoTexto, SobreAviso,
        Info, InfoFondo, InfoTexto, SobreInfo
    };

    /// <summary>Estados semanticos: cada uno aporta cuatro tokens (base, fondo, texto, sobre).</summary>
    public static readonly IReadOnlyList<string> Estados = new[] { Correcto, Error, Aviso, Info };
}
