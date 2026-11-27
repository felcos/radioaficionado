using RadioAficionado.Dominio.Demo;

namespace RadioAficionado.Aplicacion.Demo;

/// <summary>Respuesta de una estacion virtual al mensaje del usuario.</summary>
/// <param name="Indicativo">Estacion que contesta.</param>
/// <param name="Localizador">Su cuadricula.</param>
/// <param name="Texto">Mensaje que emite en el periodo siguiente.</param>
/// <param name="SnrDb">Nivel con el que se recibe.</param>
/// <param name="ContactoCompletado">True si con este mensaje el contacto queda completo.</param>
/// <param name="SnrEnviadoPorUsuario">Reporte que el usuario envio a la estacion (para el libro de practica).</param>
/// <param name="SnrRecibidoPorUsuario">Reporte que la estacion envio al usuario.</param>
public sealed record RespuestaVirtual(string Indicativo, string Localizador, string Texto, int SnrDb, bool ContactoCompletado, int? SnrEnviadoPorUsuario, int? SnrRecibidoPorUsuario);

/// <summary>
/// Estaciones virtuales que contestan al usuario siguiendo la secuencia de FT8 y FT4 (CQ, localizador, reporte, R-reporte, RR73 y 73).
/// Si el usuario se equivoca, la estacion repite su ultimo mensaje (hasta 3 veces) o ignora, como haria una real.
/// </summary>
/// <remarks>Determinista: la estacion que contesta a un CQ y los reportes salen de la semilla del escenario y del indice del periodo.</remarks>
public sealed class ReaccionEstacionVirtual
{
    /// <summary>Repeticiones maximas ante un mensaje equivocado antes de ignorar.</summary>
    public const int RepeticionesMaximas = 3;

    private readonly MotorEscenarioDemo _motor;
    private readonly string _miIndicativo;
    private Contacto? _contacto;

    /// <summary>Crea la reaccion.</summary>
    /// <param name="motor">Motor del escenario (da el roster).</param>
    /// <param name="miIndicativo">Indicativo del usuario.</param>
    public ReaccionEstacionVirtual(MotorEscenarioDemo motor, string miIndicativo)
    {
        _motor = motor ?? throw new ArgumentNullException(nameof(motor));
        if (string.IsNullOrWhiteSpace(miIndicativo))
        {
            throw new ArgumentException("El indicativo propio es obligatorio.", nameof(miIndicativo));
        }

        _miIndicativo = miIndicativo.Trim().ToUpperInvariant();
    }

    /// <summary>Estacion con la que hay un contacto en curso (nulo si no hay).</summary>
    public string? EstacionEnContacto => _contacto?.Estacion.Indicativo;

    /// <summary>Reinicia el contacto en curso.</summary>
    public void Reiniciar() => _contacto = null;

    /// <summary>Procesa lo que el usuario transmitio en un periodo y devuelve lo que contesta una estacion virtual (o nada).</summary>
    /// <param name="mensajeTx">Texto transmitido por el usuario.</param>
    /// <param name="indicePeriodo">Indice del periodo en el que transmitio.</param>
    /// <returns>Respuesta para el periodo siguiente, o nulo si nadie contesta.</returns>
    public RespuestaVirtual? Reaccionar(string? mensajeTx, long indicePeriodo)
    {
        if (string.IsNullOrWhiteSpace(mensajeTx))
        {
            return null;
        }

        string[] t = mensajeTx.Trim().ToUpperInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        GeneradorAleatorioDemo azar = new(unchecked((_motor.Escenario.Semilla * 7919L) + indicePeriodo));

        // El usuario llama CQ: contesta una estacion del roster.
        if (t.Length >= 2 && t[0] == "CQ" && t[1] == _miIndicativo || t.Length >= 3 && t[0] == "CQ" && t[2] == _miIndicativo)
        {
            EstacionVirtual elegida = _motor.Roster[azar.Siguiente(0, _motor.Roster.Count)];
            _contacto = new Contacto(elegida, Etapa.EsperaReporteDelUsuario, 0, string.Empty, SnrRecibido(azar));
            string texto = $"{_miIndicativo} {elegida.Indicativo} {elegida.Localizador}";
            _contacto.UltimoMensaje = texto;
            return Responder(texto, elegida, azar, false);
        }

        // Mensaje dirigido a una estacion virtual: "DEST ORIGEN carga".
        if (t.Length < 3 || t[1] != _miIndicativo)
        {
            return null;
        }

        EstacionVirtual? destino = _motor.BuscarEstacion(t[0]);
        if (destino is null)
        {
            return null;
        }

        string carga = t[2];

        // Contacto nuevo: el usuario responde a una llamada (CQ) de la estacion con su localizador.
        if (_contacto is null || !string.Equals(_contacto.Estacion.Indicativo, destino.Indicativo, StringComparison.Ordinal))
        {
            if (EsLocalizador(carga))
            {
                int reporteDeLaEstacion = SnrRecibido(azar);
                _contacto = new Contacto(destino, Etapa.EsperaRReporteDelUsuario, 0, string.Empty, reporteDeLaEstacion);
                string texto = $"{_miIndicativo} {destino.Indicativo} {MotorEscenarioDemo.FormatearReporte(reporteDeLaEstacion)}";
                _contacto.UltimoMensaje = texto;
                return Responder(texto, destino, azar, false);
            }

            return null;
        }

        Contacto c = _contacto;
        switch (c.Etapa)
        {
            case Etapa.EsperaReporteDelUsuario when EsReporte(carga, out int enviado):
                // El usuario manda su reporte tras la llamada de la estacion: esta contesta R-reporte.
                c.Etapa = Etapa.EsperaCierreDelUsuario;
                c.SnrEnviado = enviado;
                c.Errores = 0;
                c.UltimoMensaje = $"{_miIndicativo} {c.Estacion.Indicativo} R{MotorEscenarioDemo.FormatearReporte(c.SnrRecibido)}";
                return Responder(c.UltimoMensaje, c.Estacion, azar, false);

            case Etapa.EsperaRReporteDelUsuario when EsRReporte(carga, out int enviadoR):
                // El usuario manda R-reporte: la estacion cierra con RR73.
                c.Etapa = Etapa.EsperaSetentaYTresDelUsuario;
                c.SnrEnviado = enviadoR;
                c.Errores = 0;
                c.UltimoMensaje = $"{_miIndicativo} {c.Estacion.Indicativo} RR73";
                return Responder(c.UltimoMensaje, c.Estacion, azar, false);

            case Etapa.EsperaCierreDelUsuario when carga is "RR73" or "RRR" or "73":
                // El usuario cierra: la estacion se despide y el contacto queda completo.
                c.Etapa = Etapa.Completado;
                return Responder($"{_miIndicativo} {c.Estacion.Indicativo} 73", c.Estacion, azar, true);

            case Etapa.EsperaSetentaYTresDelUsuario when carga is "73" or "RR73":
                c.Etapa = Etapa.Completado;
                return Responder(null, c.Estacion, azar, true);

            case Etapa.Completado:
                return null;

            default:
                // Secuencia equivocada: repite el ultimo mensaje o ignora tras varias equivocaciones.
                c.Errores++;
                if (c.Errores > RepeticionesMaximas)
                {
                    return null;
                }

                return Responder(c.UltimoMensaje, c.Estacion, azar, false);
        }
    }

    private RespuestaVirtual? Responder(string? texto, EstacionVirtual estacion, GeneradorAleatorioDemo azar, bool completado)
    {
        int snr = (int)Math.Clamp(Math.Round(-6 + (azar.SiguienteGaussiano() * 4)), -24, 15);
        Contacto? c = _contacto;
        if (texto is null)
        {
            // El contacto se completa sin mensaje de la estacion (ella ya cerro con RR73).
            return completado
                ? new RespuestaVirtual(estacion.Indicativo, estacion.Localizador, string.Empty, snr, true, c?.SnrEnviado, c?.SnrRecibido)
                : null;
        }

        return new RespuestaVirtual(estacion.Indicativo, estacion.Localizador, texto, snr, completado, c?.SnrEnviado, c?.SnrRecibido);
    }

    private static int SnrRecibido(GeneradorAleatorioDemo azar) => (int)Math.Clamp(Math.Round(-8 + (azar.SiguienteGaussiano() * 5)), -24, 10);

    private static bool EsLocalizador(string texto) =>
        texto.Length == 4 && char.IsLetter(texto[0]) && char.IsLetter(texto[1]) && char.IsDigit(texto[2]) && char.IsDigit(texto[3]) && texto != "RR73";

    private static bool EsReporte(string texto, out int valor)
    {
        valor = 0;
        return texto.Length >= 2 && (texto[0] == '+' || texto[0] == '-')
            && int.TryParse(texto, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out valor);
    }

    private static bool EsRReporte(string texto, out int valor)
    {
        valor = 0;
        return texto.Length >= 3 && texto[0] == 'R' && EsReporte(texto[1..], out valor);
    }

    private enum Etapa
    {
        EsperaReporteDelUsuario,
        EsperaRReporteDelUsuario,
        EsperaCierreDelUsuario,
        EsperaSetentaYTresDelUsuario,
        Completado
    }

    private sealed class Contacto
    {
        /// <summary>Crea el estado de un contacto con una estacion virtual.</summary>
        public Contacto(EstacionVirtual estacion, Etapa etapa, int errores, string ultimo, int snrRecibido)
        {
            Estacion = estacion;
            Etapa = etapa;
            Errores = errores;
            UltimoMensaje = ultimo;
            SnrRecibido = snrRecibido;
        }

        /// <summary>Estacion virtual con la que se mantiene el contacto.</summary>
        public EstacionVirtual Estacion { get; }

        /// <summary>Etapa actual del intercambio.</summary>
        public Etapa Etapa { get; set; }

        /// <summary>Errores acumulados en el intercambio.</summary>
        public int Errores { get; set; }

        /// <summary>Ultimo mensaje intercambiado.</summary>
        public string UltimoMensaje { get; set; }

        /// <summary>Relacion senal/ruido con la que se recibio a la estacion.</summary>
        public int SnrRecibido { get; }

        /// <summary>Relacion senal/ruido enviada a la estacion, o nulo si aun no se ha informado.</summary>
        public int? SnrEnviado { get; set; }
    }
}
