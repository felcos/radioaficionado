using System.Globalization;
using System.Text;
using RadioAficionado.Dominio.HerramientasExtra;

namespace RadioAficionado.Infraestructura.HerramientasExtra;

/// <summary>Utilidades comunes de los lectores de memorias.</summary>
internal static class AyudaFormatos
{
    /// <summary>Crea el mapa nombre de columna (sin distinguir mayusculas) a posicion.</summary>
    internal static Dictionary<string, int> MapaCabecera(IReadOnlyList<string> cabecera)
    {
        Dictionary<string, int> mapa = new(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < cabecera.Count; i++)
        {
            string nombre = cabecera[i].Trim();
            if (nombre.Length > 0 && !mapa.ContainsKey(nombre))
            {
                mapa[nombre] = i;
            }
        }

        return mapa;
    }

    /// <summary>Lee un campo por nombre de columna, vacio si no existe.</summary>
    internal static string Campo(IReadOnlyList<string> fila, Dictionary<string, int> mapa, string columna)
    {
        return mapa.TryGetValue(columna, out int pos) && pos < fila.Count ? fila[pos].Trim() : string.Empty;
    }

    /// <summary>Lee un numero con punto decimal.</summary>
    internal static bool TryNumero(string texto, out double valor)
    {
        return double.TryParse(texto.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out valor);
    }

    /// <summary>Redondea megahercios a hercios.</summary>
    internal static long MhzAHz(double mhz) => (long)Math.Round(mhz * 1_000_000.0, MidpointRounding.AwayFromZero);

    /// <summary>Decimas de hercio desde un tono en hercios.</summary>
    internal static int TonoADecimas(double hz) => (int)Math.Round(hz * 10.0, MidpointRounding.AwayFromZero);

    /// <summary>Texto de megahercios con 6 decimales.</summary>
    internal static string Mhz(long hz) => (hz / 1_000_000.0).ToString("F6", CultureInfo.InvariantCulture);

    /// <summary>Texto de un tono en hercios con un decimal.</summary>
    internal static string Tono(int decimas) => (decimas / 10.0).ToString("F1", CultureInfo.InvariantCulture);

    /// <summary>Cuenta las memorias validas fuera de bandas de radioaficion.</summary>
    internal static int FueraDeBandas(IReadOnlyList<MemoriaRadio> memorias)
    {
        return memorias.Count(m => !ClasificadorBandasAficion.EsRadioaficion(m.FrecuenciaHz));
    }
}

/// <summary>
/// Lector tolerante del CSV generico de CHIRP. Reconoce las columnas por nombre (en cualquier orden), ignora e informa de las que no
/// conoce y valida cada fila por separado. El formato de CHIRP se recuerda de su documentacion y no esta contrastado con un fichero
/// real (ver PENDIENTES.md): por eso el lector depende solo de los nombres de columna y no de su posicion.
/// </summary>
public sealed class LectorMemoriasChirp : ILectorMemorias
{
    private static readonly HashSet<string> ColumnasUsadas = new(StringComparer.OrdinalIgnoreCase)
    {
        "Location", "Name", "Frequency", "Duplex", "Offset", "Tone", "rToneFreq", "cToneFreq", "DtcsCode", "Mode", "Power", "Comment",
    };

    /// <inheritdoc />
    public FormatoMemorias Formato => FormatoMemorias.Chirp;

    /// <inheritdoc />
    public bool Reconoce(string contenido)
    {
        IReadOnlyList<RegistroCsv> r = CsvMemorias.Leer(contenido);
        if (r.Count == 0)
        {
            return false;
        }

        Dictionary<string, int> mapa = AyudaFormatos.MapaCabecera(r[0].Campos);
        return mapa.ContainsKey("Frequency") && (mapa.ContainsKey("Location") || mapa.ContainsKey("Name"));
    }

    /// <inheritdoc />
    public ResultadoLectura Leer(string contenido)
    {
        IReadOnlyList<RegistroCsv> registros = CsvMemorias.Leer(contenido);
        if (registros.Count == 0 || registros.All(r => r.Campos.All(string.IsNullOrWhiteSpace)))
        {
            return ResultadoLectura.Ilegible("Mem_Err_FicheroVacio");
        }

        Dictionary<string, int> mapa = AyudaFormatos.MapaCabecera(registros[0].Campos);
        if (!mapa.ContainsKey("Frequency"))
        {
            return ResultadoLectura.Ilegible("Mem_Err_CabeceraDesconocida");
        }

        List<string> ignoradas = registros[0].Campos.Select(c => c.Trim()).Where(c => c.Length > 0 && !ColumnasUsadas.Contains(c)).ToList();
        List<MemoriaRadio> memorias = new();
        List<FilaRechazada> rechazadas = new();
        for (int i = 1; i < registros.Count; i++)
        {
            RegistroCsv reg = registros[i];
            if (reg.Campos.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            string frecuencia = AyudaFormatos.Campo(reg.Campos, mapa, "Frequency");
            string nombre = AyudaFormatos.Campo(reg.Campos, mapa, "Name");
            if (frecuencia.Length == 0 && nombre.Length == 0)
            {
                // Hueco de canal vacio (CHIRP los exporta): no es un error.
                continue;
            }

            MemoriaRadio? memoria = ConvertirFila(reg, mapa, memorias.Count, rechazadas);
            if (memoria is not null)
            {
                memorias.Add(memoria);
            }
        }

        return new ResultadoLectura(FormatoMemorias.Chirp, memorias, rechazadas, ignoradas, AyudaFormatos.FueraDeBandas(memorias));
    }

    private static MemoriaRadio? ConvertirFila(RegistroCsv reg, Dictionary<string, int> mapa, int orden, List<FilaRechazada> rechazadas)
    {
        IReadOnlyList<string> f = reg.Campos;
        if (!AyudaFormatos.TryNumero(AyudaFormatos.Campo(f, mapa, "Frequency"), out double mhz) || mhz <= 0)
        {
            rechazadas.Add(new FilaRechazada(reg.Linea, "Mem_Err_Frecuencia", "Frequency"));
            return null;
        }

        MemoriaRadio m = new()
        {
            Nombre = AyudaFormatos.Campo(f, mapa, "Name"),
            FrecuenciaHz = AyudaFormatos.MhzAHz(mhz),
            Modo = AyudaFormatos.Campo(f, mapa, "Mode"),
            Notas = AyudaFormatos.Campo(f, mapa, "Comment"),
            Orden = orden,
        };

        string duplex = AyudaFormatos.Campo(f, mapa, "Duplex");
        string offsetTexto = AyudaFormatos.Campo(f, mapa, "Offset");
        double offsetMhz = 0;
        bool hayOffset = offsetTexto.Length > 0;
        if (hayOffset && !AyudaFormatos.TryNumero(offsetTexto, out offsetMhz))
        {
            rechazadas.Add(new FilaRechazada(reg.Linea, "Mem_Err_Separacion", "Offset"));
            return null;
        }

        switch (duplex.ToLowerInvariant())
        {
            case "+":
                m.Duplex = ModoDuplex.Mas;
                m.SeparacionHz = hayOffset ? AyudaFormatos.MhzAHz(Math.Abs(offsetMhz)) : null;
                break;
            case "-":
                m.Duplex = ModoDuplex.Menos;
                m.SeparacionHz = hayOffset ? AyudaFormatos.MhzAHz(Math.Abs(offsetMhz)) : null;
                break;
            case "split":
                m.Duplex = ModoDuplex.Split;
                m.SeparacionHz = hayOffset ? AyudaFormatos.MhzAHz(offsetMhz) : null;
                break;
            case "":
            case "off":
                m.Duplex = ModoDuplex.Ninguno;
                break;
            default:
                rechazadas.Add(new FilaRechazada(reg.Linea, "Mem_Err_Duplex", "Duplex"));
                return null;
        }

        string tono = AyudaFormatos.Campo(f, mapa, "Tone");
        string rTono = AyudaFormatos.Campo(f, mapa, "rToneFreq");
        string cTono = AyudaFormatos.Campo(f, mapa, "cToneFreq");
        switch (tono.ToLowerInvariant())
        {
            case "":
                break;
            case "tone":
                m.TipoTono = TipoTono.Tono;
                m.TonoTxHz10 = LeerTono(rTono, rechazadas, reg.Linea, "rToneFreq", out bool malTx);
                if (malTx)
                {
                    return null;
                }

                break;
            case "tsql":
                m.TipoTono = TipoTono.TSQL;
                int? tsql = LeerTono(cTono.Length > 0 ? cTono : rTono, rechazadas, reg.Linea, "cToneFreq", out bool malTsql);
                if (malTsql)
                {
                    return null;
                }

                m.TonoRxHz10 = tsql;
                m.TonoTxHz10 = tsql;
                break;
            case "dtcs":
                m.TipoTono = TipoTono.DTCS;
                string dtcs = AyudaFormatos.Campo(f, mapa, "DtcsCode");
                if (!int.TryParse(dtcs, NumberStyles.None, CultureInfo.InvariantCulture, out int codigo))
                {
                    rechazadas.Add(new FilaRechazada(reg.Linea, "Mem_Err_Dtcs", "DtcsCode"));
                    return null;
                }

                m.CodigoDtcs = codigo;
                break;
            case "cross":
                m.TipoTono = TipoTono.Cruzado;
                m.TonoTxHz10 = LeerTono(rTono, rechazadas, reg.Linea, "rToneFreq", out bool malCt);
                if (malCt)
                {
                    return null;
                }

                m.TonoRxHz10 = LeerTono(cTono, rechazadas, reg.Linea, "cToneFreq", out bool malCr);
                if (malCr)
                {
                    return null;
                }

                break;
            default:
                rechazadas.Add(new FilaRechazada(reg.Linea, "Mem_Err_TipoTono", "Tone"));
                return null;
        }

        string potencia = AyudaFormatos.Campo(f, mapa, "Power").TrimEnd('W', 'w', ' ');
        if (potencia.Length > 0)
        {
            if (AyudaFormatos.TryNumero(potencia, out double vatios))
            {
                m.PotenciaVatios = vatios;
            }
            else
            {
                // La potencia de CHIRP puede ser un nombre ("High", "Low"): no es un error, no tiene equivalente.
                m.PotenciaVatios = null;
            }
        }

        ValidadorMemoria.Normalizar(m);
        ErrorMemoria? error = ValidadorMemoria.Validar(m);
        if (error is not null)
        {
            rechazadas.Add(new FilaRechazada(reg.Linea, error.Codigo, error.Campo));
            return null;
        }

        return m;
    }

    private static int? LeerTono(string texto, List<FilaRechazada> rechazadas, int linea, string campo, out bool mal)
    {
        mal = false;
        if (texto.Length == 0)
        {
            return null;
        }

        if (!AyudaFormatos.TryNumero(texto, out double hz))
        {
            rechazadas.Add(new FilaRechazada(linea, "Mem_Err_Tono", campo));
            mal = true;
            return null;
        }

        return AyudaFormatos.TonoADecimas(hz);
    }
}

/// <summary>Escritor del CSV generico de CHIRP. Avisa de los campos que ese formato no puede guardar.</summary>
public sealed class EscritorMemoriasChirp : IEscritorMemorias
{
    private static readonly string[] Cabecera =
    {
        "Location", "Name", "Frequency", "Duplex", "Offset", "Tone", "rToneFreq", "cToneFreq", "DtcsCode", "DtcsPolarity", "RxDtcsCode",
        "CrossMode", "Mode", "TStep", "Skip", "Power", "Comment", "URCALL", "RPT1CALL", "RPT2CALL", "DVCODE",
    };

    private static readonly HashSet<string> ModosChirp = new(StringComparer.OrdinalIgnoreCase)
    {
        "FM", "NFM", "WFM", "AM", "NAM", "DV", "USB", "LSB", "CW", "CWR", "NCW", "NCWR", "RTTY", "RTTYR", "DIG", "PKT", "P25", "DMR", "AUTO",
    };

    /// <inheritdoc />
    public FormatoMemorias Formato => FormatoMemorias.Chirp;

    /// <inheritdoc />
    public IReadOnlyList<AvisoExportacion> AvisosDePerdida(IReadOnlyList<MemoriaRadio> memorias)
    {
        List<AvisoExportacion> avisos = new();
        if (memorias.Count == 0)
        {
            return avisos;
        }

        int grupos = memorias.Count(m => !string.Equals(m.Grupo, MemoriaRadio.GrupoPorDefecto, StringComparison.Ordinal));
        if (grupos > 0)
        {
            avisos.Add(new AvisoExportacion("Grupo", grupos));
        }

        avisos.Add(new AvisoExportacion("Id", memorias.Count));
        avisos.Add(new AvisoExportacion("FechaCreacion", memorias.Count));
        int modos = memorias.Count(m => !ModosChirp.Contains(m.Modo));
        if (modos > 0)
        {
            avisos.Add(new AvisoExportacion("Modo", modos));
        }

        int dtcsSinCodigo = memorias.Count(m => m.TipoTono == TipoTono.DTCS && m.CodigoDtcs is null);
        if (dtcsSinCodigo > 0)
        {
            avisos.Add(new AvisoExportacion("CodigoDtcs", dtcsSinCodigo));
        }

        return avisos;
    }

    /// <inheritdoc />
    public string Escribir(IReadOnlyList<MemoriaRadio> memorias)
    {
        StringBuilder sb = new();
        sb.Append(CsvMemorias.Linea(Cabecera)).Append("\r\n");
        for (int i = 0; i < memorias.Count; i++)
        {
            MemoriaRadio m = memorias[i];
            string duplex = m.Duplex switch
            {
                ModoDuplex.Mas => "+",
                ModoDuplex.Menos => "-",
                ModoDuplex.Split => "split",
                _ => string.Empty,
            };
            string offset = m.Duplex == ModoDuplex.Ninguno ? "0.000000" : AyudaFormatos.Mhz(m.SeparacionHz ?? 0);
            string tono = m.TipoTono switch
            {
                TipoTono.Tono => "Tone",
                TipoTono.TSQL => "TSQL",
                TipoTono.DTCS => "DTCS",
                TipoTono.Cruzado => "Cross",
                _ => string.Empty,
            };
            int tx = m.TonoTxHz10 ?? m.TonoRxHz10 ?? 885;
            int rx = m.TonoRxHz10 ?? tx;
            string potencia = m.PotenciaVatios.HasValue ? m.PotenciaVatios.Value.ToString("0.0", CultureInfo.InvariantCulture) + "W" : string.Empty;
            string[] fila =
            {
                i.ToString(CultureInfo.InvariantCulture), m.Nombre, AyudaFormatos.Mhz(m.FrecuenciaHz), duplex, offset, tono,
                AyudaFormatos.Tono(tx), AyudaFormatos.Tono(rx), (m.CodigoDtcs ?? 23).ToString("000", CultureInfo.InvariantCulture), "NN",
                (m.CodigoDtcs ?? 23).ToString("000", CultureInfo.InvariantCulture), "Tone->Tone", m.Modo, "5.00", string.Empty, potencia,
                m.Notas ?? string.Empty, string.Empty, string.Empty, string.Empty, string.Empty,
            };
            sb.Append(CsvMemorias.Linea(fila)).Append("\r\n");
        }

        return sb.ToString();
    }
}

/// <summary>Lector del formato propio completo (todas las columnas de la memoria, incluido el identificador y la fecha).</summary>
public sealed class LectorMemoriasPropio : ILectorMemorias
{
    private static readonly HashSet<string> Conocidas = new(StringComparer.OrdinalIgnoreCase)
    {
        "Id", "Grupo", "Nombre", "FrecuenciaHz", "Duplex", "SeparacionHz", "Modo", "TipoTono", "TonoRxHz10", "TonoTxHz10", "CodigoDtcs",
        "PotenciaVatios", "Orden", "Notas", "FechaCreacion",
    };

    /// <inheritdoc />
    public FormatoMemorias Formato => FormatoMemorias.Propio;

    /// <inheritdoc />
    public bool Reconoce(string contenido)
    {
        IReadOnlyList<RegistroCsv> r = CsvMemorias.Leer(contenido);
        if (r.Count == 0)
        {
            return false;
        }

        Dictionary<string, int> mapa = AyudaFormatos.MapaCabecera(r[0].Campos);
        return mapa.ContainsKey("FrecuenciaHz") && mapa.ContainsKey("Grupo");
    }

    /// <inheritdoc />
    public ResultadoLectura Leer(string contenido)
    {
        IReadOnlyList<RegistroCsv> registros = CsvMemorias.Leer(contenido);
        if (registros.Count == 0 || registros.All(r => r.Campos.All(string.IsNullOrWhiteSpace)))
        {
            return ResultadoLectura.Ilegible("Mem_Err_FicheroVacio");
        }

        Dictionary<string, int> mapa = AyudaFormatos.MapaCabecera(registros[0].Campos);
        if (!mapa.ContainsKey("FrecuenciaHz"))
        {
            return ResultadoLectura.Ilegible("Mem_Err_CabeceraDesconocida");
        }

        List<string> ignoradas = registros[0].Campos.Select(c => c.Trim()).Where(c => c.Length > 0 && !Conocidas.Contains(c)).ToList();
        List<MemoriaRadio> memorias = new();
        List<FilaRechazada> rechazadas = new();
        for (int i = 1; i < registros.Count; i++)
        {
            RegistroCsv reg = registros[i];
            if (reg.Campos.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            MemoriaRadio? m = ConvertirFila(reg, mapa, rechazadas);
            if (m is not null)
            {
                memorias.Add(m);
            }
        }

        return new ResultadoLectura(FormatoMemorias.Propio, memorias, rechazadas, ignoradas, AyudaFormatos.FueraDeBandas(memorias));
    }

    private static MemoriaRadio? ConvertirFila(RegistroCsv reg, Dictionary<string, int> mapa, List<FilaRechazada> rechazadas)
    {
        IReadOnlyList<string> f = reg.Campos;
        MemoriaRadio m = new();
        string id = AyudaFormatos.Campo(f, mapa, "Id");
        if (id.Length > 0 && Guid.TryParse(id, out Guid guid))
        {
            m.Id = guid;
        }

        m.Grupo = AyudaFormatos.Campo(f, mapa, "Grupo");
        m.Nombre = AyudaFormatos.Campo(f, mapa, "Nombre");
        m.Modo = AyudaFormatos.Campo(f, mapa, "Modo");
        m.Notas = mapa.TryGetValue("Notas", out int pn) && pn < f.Count ? f[pn] : null;

        if (!long.TryParse(AyudaFormatos.Campo(f, mapa, "FrecuenciaHz"), NumberStyles.None, CultureInfo.InvariantCulture, out long hz))
        {
            rechazadas.Add(new FilaRechazada(reg.Linea, "Mem_Err_Frecuencia", "FrecuenciaHz"));
            return null;
        }

        m.FrecuenciaHz = hz;
        string duplex = AyudaFormatos.Campo(f, mapa, "Duplex");
        if (duplex.Length > 0)
        {
            if (!Enum.TryParse(duplex, true, out ModoDuplex d) || !Enum.IsDefined(d))
            {
                rechazadas.Add(new FilaRechazada(reg.Linea, "Mem_Err_Duplex", "Duplex"));
                return null;
            }

            m.Duplex = d;
        }

        string tipo = AyudaFormatos.Campo(f, mapa, "TipoTono");
        if (tipo.Length > 0)
        {
            if (!Enum.TryParse(tipo, true, out TipoTono t) || !Enum.IsDefined(t))
            {
                rechazadas.Add(new FilaRechazada(reg.Linea, "Mem_Err_TipoTono", "TipoTono"));
                return null;
            }

            m.TipoTono = t;
        }

        if (!TryEnteroOpcional(f, mapa, "SeparacionHz", out long? sep) || !TryEnteroOpcional(f, mapa, "TonoRxHz10", out long? rx)
            || !TryEnteroOpcional(f, mapa, "TonoTxHz10", out long? tx) || !TryEnteroOpcional(f, mapa, "CodigoDtcs", out long? dtcs)
            || !TryEnteroOpcional(f, mapa, "Orden", out long? orden))
        {
            rechazadas.Add(new FilaRechazada(reg.Linea, "Mem_Err_NumeroInvalido", null));
            return null;
        }

        m.SeparacionHz = sep;
        m.TonoRxHz10 = rx.HasValue ? (int)rx.Value : null;
        m.TonoTxHz10 = tx.HasValue ? (int)tx.Value : null;
        m.CodigoDtcs = dtcs.HasValue ? (int)dtcs.Value : null;
        m.Orden = orden.HasValue ? (int)orden.Value : 0;

        string potencia = AyudaFormatos.Campo(f, mapa, "PotenciaVatios");
        if (potencia.Length > 0)
        {
            if (!double.TryParse(potencia, NumberStyles.Float, CultureInfo.InvariantCulture, out double p))
            {
                rechazadas.Add(new FilaRechazada(reg.Linea, "Mem_Err_Potencia", "PotenciaVatios"));
                return null;
            }

            m.PotenciaVatios = p;
        }

        string fecha = AyudaFormatos.Campo(f, mapa, "FechaCreacion");
        if (fecha.Length > 0 && DateTimeOffset.TryParse(fecha, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset fc))
        {
            m.FechaCreacion = fc;
        }

        ValidadorMemoria.Normalizar(m);
        ErrorMemoria? error = ValidadorMemoria.Validar(m);
        if (error is not null)
        {
            rechazadas.Add(new FilaRechazada(reg.Linea, error.Codigo, error.Campo));
            return null;
        }

        return m;
    }

    private static bool TryEnteroOpcional(IReadOnlyList<string> f, Dictionary<string, int> mapa, string columna, out long? valor)
    {
        valor = null;
        string texto = AyudaFormatos.Campo(f, mapa, columna);
        if (texto.Length == 0)
        {
            return true;
        }

        if (!long.TryParse(texto, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long n))
        {
            return false;
        }

        valor = n;
        return true;
    }
}

/// <summary>Escritor del formato propio completo: ida y vuelta sin perdida.</summary>
public sealed class EscritorMemoriasPropio : IEscritorMemorias
{
    private static readonly string[] Cabecera =
    {
        "Id", "Grupo", "Nombre", "FrecuenciaHz", "Duplex", "SeparacionHz", "Modo", "TipoTono", "TonoRxHz10", "TonoTxHz10", "CodigoDtcs",
        "PotenciaVatios", "Orden", "Notas", "FechaCreacion",
    };

    /// <inheritdoc />
    public FormatoMemorias Formato => FormatoMemorias.Propio;

    /// <inheritdoc />
    public IReadOnlyList<AvisoExportacion> AvisosDePerdida(IReadOnlyList<MemoriaRadio> memorias) => Array.Empty<AvisoExportacion>();

    /// <inheritdoc />
    public string Escribir(IReadOnlyList<MemoriaRadio> memorias)
    {
        StringBuilder sb = new();
        sb.Append(CsvMemorias.Linea(Cabecera)).Append("\r\n");
        foreach (MemoriaRadio m in memorias)
        {
            string[] fila =
            {
                m.Id.ToString("D"), m.Grupo, m.Nombre, m.FrecuenciaHz.ToString(CultureInfo.InvariantCulture), m.Duplex.ToString(),
                m.SeparacionHz?.ToString(CultureInfo.InvariantCulture) ?? string.Empty, m.Modo, m.TipoTono.ToString(),
                m.TonoRxHz10?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                m.TonoTxHz10?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                m.CodigoDtcs?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                m.PotenciaVatios?.ToString("R", CultureInfo.InvariantCulture) ?? string.Empty,
                m.Orden.ToString(CultureInfo.InvariantCulture), m.Notas ?? string.Empty, m.FechaCreacion.ToString("O", CultureInfo.InvariantCulture),
            };
            sb.Append(CsvMemorias.Linea(fila)).Append("\r\n");
        }

        return sb.ToString();
    }
}
