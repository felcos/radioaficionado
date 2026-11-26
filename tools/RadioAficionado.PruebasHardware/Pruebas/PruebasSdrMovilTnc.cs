using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Sdr;
using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Medicion;
using RadioAficionado.PruebasHardware.Modelo;
using RadioAficionado.PruebasHardware.Seguridad;
using RadioAficionado.PruebasHardware.Simulacion;

namespace RadioAficionado.PruebasHardware.Pruebas;

/// <summary>Ejecutores de las pruebas del receptor SDR (HW-SDR).</summary>
public static class PruebasSdr
{
    /// <summary>Registra los ejecutores.</summary>
    /// <param name="r">Registro.</param>
    public static void Registrar(RegistroEjecutores r)
    {
        r.Registrar("HW-SDR-01", ListarYAbrir);
        r.Registrar("HW-SDR-02", Capturar);
        r.Registrar("HW-SDR-03", GananciaYAncho);
        r.Registrar("HW-SDR-04", EmisoraDeReferencia);
        r.Registrar("HW-SDR-06", Desconexion);
    }

    /// <summary>Construye la cadena de conexion de SoapySDR de un dispositivo (clave=valor separados por comas).</summary>
    /// <param name="d">Dispositivo.</param>
    /// <returns>Cadena de conexion.</returns>
    public static string CadenaDeConexion(DispositivoSdr d)
    {
        ArgumentNullException.ThrowIfNull(d);
        if (d.Argumentos.Count == 0)
        {
            return $"driver={d.Controlador}";
        }

        return string.Join(',', d.Argumentos.Select(a => $"{a.Key}={a.Value}"));
    }

    private static async Task<(IReceptorSdr? Receptor, ParcialPrueba? NoProbada)> AbrirAsync(ContextoPruebas ctx, CancellationToken ct)
    {
        Disponibilidad<IReceptorSdr> d = await ctx.Dispositivos.ObtenerSdrAsync(ctx.Opciones, ct).ConfigureAwait(false);
        if (!d.Disponible)
        {
            return (null, ParcialPrueba.NoProbada(d.Motivo ?? ctx.T("dev.sdr_sin_dispositivos")));
        }

        IReceptorSdr receptor = d.Dispositivo!;
        IReadOnlyList<DispositivoSdr> lista = receptor.ObtenerDispositivosDisponibles();
        if (lista.Count == 0)
        {
            receptor.Dispose();
            return (null, ParcialPrueba.NoProbada(ctx.T("dev.sdr_sin_dispositivos")));
        }

        await receptor.ConectarAsync(CadenaDeConexion(lista[0]), ct).ConfigureAwait(false);
        if (ctx.Opciones.ReferenciaHz is not null)
        {
            await receptor.ConfigurarFrecuenciaAsync(ctx.Opciones.ReferenciaHz.Value, ct).ConfigureAwait(false);
        }

        return (receptor, null);
    }

    private static async Task<ParcialPrueba> ListarYAbrir(ContextoPruebas ctx, DefinicionPrueba def, CancellationToken ct)
    {
        (IReceptorSdr? receptor, ParcialPrueba? no) = await AbrirAsync(ctx, ct).ConfigureAwait(false);
        if (receptor is null)
        {
            return no!;
        }

        using (receptor)
        {
            bool abierto = receptor.EstaConectado;
            string nombre = receptor.DispositivoActual ?? "-";
            await receptor.DesconectarAsync(ct).ConfigureAwait(false);
            return abierto
                ? ParcialPrueba.Superada(ajustes: new Dictionary<string, string> { ["dispositivo"] = nombre })
                : ParcialPrueba.Fallada(ctx.T("sdr.no_abre"));
        }
    }

    private static async Task<ParcialPrueba> Capturar(ContextoPruebas ctx, DefinicionPrueba def, CancellationToken ct)
    {
        (IReceptorSdr? receptor, ParcialPrueba? no) = await AbrirAsync(ctx, ct).ConfigureAwait(false);
        if (receptor is null)
        {
            return no!;
        }

        using (receptor)
        {
            GrabadorCaptura? grabador = string.IsNullOrWhiteSpace(ctx.Opciones.CarpetaGrabacion)
                ? null
                : new GrabadorCaptura(ctx.Opciones.CarpetaGrabacion, ctx.AhoraUtc());
            try
            {
                ResumenCaptura r = await CapturadorIq.CapturarAsync(receptor, ctx.Opciones.DuracionCapturaSegundos, ctx.Reloj, grabador, ct).ConfigureAwait(false);
                grabador?.Cerrar(receptor.TasaDeMuestreoHz, receptor.FrecuenciaCentralHz, ctx.AhoraUtc());
                await receptor.DesconectarAsync(ct).ConfigureAwait(false);

                List<Medida> medidas = new()
                {
                    new Medida("muestras_recibidas", r.Recibidas, "muestras"),
                    new Medida("muestras_esperadas", r.Esperadas, "muestras"),
                    new Medida("muestras_perdidas_estimadas", r.PerdidasEstimadas, "muestras"),
                    new Medida("duracion", Math.Round(r.DuracionSegundos, 2), "s"),
                    new Medida("tasa", receptor.TasaDeMuestreoHz / 1e6, "Msps")
                };
                Dictionary<string, string> ajustes = new() { ["tasa_msps"] = Estadistica.Formato(receptor.TasaDeMuestreoHz / 1e6, 3) };
                if (grabador is not null)
                {
                    ajustes["captura_grabada"] = Path.GetFileName(grabador.RutaIq);
                }

                if (r.Recibidas == 0)
                {
                    return ParcialPrueba.Fallada(ctx.T("sdr.sin_muestras"), medidas, ajustes);
                }

                return ParcialPrueba.Superada(medidas, ajustes, r.PerdidasEstimadas > 0 ? ctx.T("sdr.perdidas", r.PerdidasEstimadas) : ctx.T("sdr.sin_perdidas"));
            }
            finally
            {
                grabador?.Dispose();
            }
        }
    }

    private static async Task<ParcialPrueba> GananciaYAncho(ContextoPruebas ctx, DefinicionPrueba def, CancellationToken ct)
    {
        (IReceptorSdr? receptor, ParcialPrueba? no) = await AbrirAsync(ctx, ct).ConfigureAwait(false);
        if (receptor is null)
        {
            return no!;
        }

        using (receptor)
        {
            double gananciaInicial = receptor.GananciaDb;
            double anchoInicial = receptor.AnchoDeBandaHz;
            ResumenCaptura baja = await CapturadorIq.CapturarAsync(receptor, 1.0, ctx.Reloj, null, ct).ConfigureAwait(false);
            await receptor.ConfigurarGananciaAsync(gananciaInicial + 20, ct).ConfigureAwait(false);
            await receptor.ConfigurarAnchoDeBandaAsync(anchoInicial / 2, ct).ConfigureAwait(false);
            ResumenCaptura alta = await CapturadorIq.CapturarAsync(receptor, 1.0, ctx.Reloj, null, ct).ConfigureAwait(false);
            double gananciaFinal = receptor.GananciaDb;
            double anchoFinal = receptor.AnchoDeBandaHz;
            await receptor.DesconectarAsync(ct).ConfigureAwait(false);

            if (baja.Recibidas == 0 || alta.Recibidas == 0)
            {
                return ParcialPrueba.Fallada(ctx.T("sdr.sin_muestras"));
            }

            double deltaDb = baja.PotenciaRms > 0 && alta.PotenciaRms > 0 ? 20.0 * Math.Log10(alta.PotenciaRms / baja.PotenciaRms) : 0;
            List<Medida> medidas = new()
            {
                new Medida("cambio_de_potencia", Math.Round(deltaDb, 1), "dB"),
                new Medida("ganancia_final", gananciaFinal, "dB"),
                new Medida("ancho_de_banda_final", anchoFinal, "Hz")
            };
            bool reflejado = Math.Abs(gananciaFinal - gananciaInicial) > 0.5 || Math.Abs(anchoFinal - anchoInicial) > 1;
            return reflejado
                ? ParcialPrueba.Superada(medidas, nota: ctx.T("sdr.espectro_manual"))
                : ParcialPrueba.Fallada(ctx.T("sdr.ajustes_no_reflejados"), medidas);
        }
    }

    private static async Task<ParcialPrueba> EmisoraDeReferencia(ContextoPruebas ctx, DefinicionPrueba def, CancellationToken ct)
    {
        if (ctx.Opciones.ReferenciaHz is null or <= 0)
        {
            return ParcialPrueba.NoProbada(ctx.T("sdr.sin_referencia"));
        }

        (IReceptorSdr? receptor, ParcialPrueba? no) = await AbrirAsync(ctx, ct).ConfigureAwait(false);
        if (receptor is null)
        {
            return no!;
        }

        using (receptor)
        {
            double referencia = ctx.Opciones.ReferenciaHz.Value;
            ResumenCaptura r = await CapturadorIq.CapturarAsync(receptor, 2.0, ctx.Reloj, null, ct).ConfigureAwait(false);
            double centro = receptor.FrecuenciaCentralHz;
            await receptor.DesconectarAsync(ct).ConfigureAwait(false);

            if (r.Recibidas == 0)
            {
                return ParcialPrueba.Fallada(ctx.T("sdr.sin_muestras"));
            }

            if (r.Coherencia < 0.3)
            {
                return ParcialPrueba.NoProbada(ctx.T("sdr.senal_debil", Estadistica.Formato(r.Coherencia, 2)));
            }

            double ppm = AcumuladorCaptura.APpm(centro, r.DesviacionHz, referencia);
            List<Medida> medidas = new()
            {
                new Medida("desviacion", Math.Round(ppm, 2), "ppm"),
                new Medida("desviacion_hz", Math.Round(r.DesviacionHz, 1), "Hz"),
                new Medida("coherencia", Math.Round(r.Coherencia, 3), "relacion")
            };
            return ParcialPrueba.Superada(medidas, new Dictionary<string, string> { ["referencia_mhz"] = Estadistica.Formato(referencia / 1e6, 4) }, ctx.T("sdr.desviacion_nota", Estadistica.Formato(ppm, 2)));
        }
    }

    private static async Task<ParcialPrueba> Desconexion(ContextoPruebas ctx, DefinicionPrueba def, CancellationToken ct)
    {
        (IReceptorSdr? receptor, ParcialPrueba? no) = await AbrirAsync(ctx, ct).ConfigureAwait(false);
        if (receptor is null)
        {
            return no!;
        }

        using (receptor)
        {
            AcumuladorCaptura acumulador = new();
            void Manejador(object? origen, MuestrasSdrEventArgs b) => acumulador.Agregar(b);
            receptor.MuestrasRecibidas += Manejador;
            try
            {
                await ctx.Reloj.EsperarAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
                await ctx.Fallos.ProvocarAsync(TipoFallo.ReceptorDesconectado, ct).ConfigureAwait(false);
                int antes = acumulador.Bloques;
                await ctx.Reloj.EsperarAsync(TimeSpan.FromSeconds(3), ct).ConfigureAwait(false);
                int despues = acumulador.Bloques;
                bool detectado = !receptor.EstaConectado || despues - antes <= 1;
                await ctx.Fallos.RestaurarAsync(TipoFallo.ReceptorDesconectado, ct).ConfigureAwait(false);

                if (!detectado)
                {
                    return ParcialPrueba.Fallada(ctx.T("fallo.no_detectado"));
                }

                string? texto = ctx.Interactor.Preguntar(ctx.T("sdr.pregunta_app"), TipoPregunta.Comprobacion);
                RespuestaManual r = InterpreteRespuestas.Interpretar(texto);
                if (r == RespuestaManual.Interrumpido)
                {
                    throw new InterrupcionUsuarioException();
                }

                return r switch
                {
                    RespuestaManual.Si => ParcialPrueba.Superada(),
                    RespuestaManual.No => ParcialPrueba.Fallada(ctx.T("fallo.app_no_correcto")),
                    _ => ParcialPrueba.NoProbada(ctx.T("manual.omitida"))
                };
            }
            finally
            {
                receptor.MuestrasRecibidas -= Manejador;
            }
        }
    }
}

/// <summary>Ejecutores de las pruebas del movil y extremo a extremo con corte de red y PTT (HW-MOV-04, HW-MOV-05, HW-E2E-01 y HW-E2E-05).</summary>
public static class PruebasMovilYE2E
{
    /// <summary>Margen tras el limite de 2 s de liberacion.</summary>
    private static readonly TimeSpan _margen = TimeSpan.FromSeconds(2);

    /// <summary>Tiempo maximo de liberacion por falta de latido.</summary>
    private static readonly TimeSpan _liberacion = TimeSpan.FromSeconds(2);

    /// <summary>Tolerancia de la medicion (sondeo de la radio, pulsacion de Intro): el tiempo se da por bueno hasta 2,5 s.</summary>
    private static readonly TimeSpan _toleranciaMedicion = TimeSpan.FromSeconds(0.5);

    /// <summary>Registra los ejecutores.</summary>
    /// <param name="r">Registro.</param>
    public static void Registrar(RegistroEjecutores r)
    {
        r.Registrar("HW-MOV-04", (c, d, t) => CortesConPtt(c, d, new[] { TipoFallo.BloqueoPantalla, TipoFallo.SegundoPlano }, t));
        r.Registrar("HW-MOV-05", (c, d, t) => CortesConPtt(c, d, new[] { TipoFallo.RedMovil }, t));
        r.Registrar("HW-E2E-01", CambioDeFrecuencia);
        r.Registrar("HW-E2E-05", (c, d, t) => CortesConPtt(c, d, new[] { TipoFallo.RedMovil }, t));
    }

    private static async Task<ParcialPrueba> CambioDeFrecuencia(ContextoPruebas ctx, DefinicionPrueba def, CancellationToken ct)
    {
        string? motivoWeb = await ctx.Web.ComprobarAsync(ct).ConfigureAwait(false);
        if (motivoWeb is not null)
        {
            return ParcialPrueba.NoProbada(ctx.T("e2e.web_no", motivoWeb.StartsWith("http_", StringComparison.Ordinal) ? motivoWeb : ctx.T("e2e.motivo." + motivoWeb)));
        }

        (IControlRig? rig, ParcialPrueba? no) = await Apoyo.RigAsync(ctx, ct).ConfigureAwait(false);
        if (rig is null)
        {
            return no!;
        }

        ctx.Interactor.Mostrar(ctx.T("e2e.instruccion_frecuencia"));
        EstadoRig antes = await rig.ObtenerEstadoAsync(ct).ConfigureAwait(false);
        string? escrito = ctx.Interactor.Preguntar(ctx.T("e2e.pregunta_frecuencia"), TipoPregunta.Libre, Estadistica.Formato(antes.Frecuencia.KHz, 3));
        if (escrito is null)
        {
            throw new InterrupcionUsuarioException();
        }

        if (!double.TryParse(escrito.Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double kHzMovil))
        {
            return ParcialPrueba.NoProbada(ctx.T("e2e.sin_valor"));
        }

        EstadoRig ahora = await rig.ObtenerEstadoAsync(ct).ConfigureAwait(false);
        double diferenciaHz = Math.Abs((ahora.Frecuencia.KHz - kHzMovil) * 1000.0);
        List<Medida> medidas = new()
        {
            new Medida("frecuencia_radio", Math.Round(ahora.Frecuencia.KHz, 3), "kHz"),
            new Medida("frecuencia_movil", kHzMovil, "kHz"),
            new Medida("diferencia", Math.Round(diferenciaHz, 1), "Hz")
        };

        return diferenciaHz <= 500
            ? ParcialPrueba.Superada(medidas, Apoyo.Ajustes(ctx, rig))
            : ParcialPrueba.Fallada(ctx.T("e2e.no_coinciden", Estadistica.Formato(ahora.Frecuencia.KHz, 3), Estadistica.Formato(kHzMovil, 3)), medidas, Apoyo.Ajustes(ctx, rig));
    }

    private static async Task<ParcialPrueba> CortesConPtt(ContextoPruebas ctx, DefinicionPrueba def, IReadOnlyList<TipoFallo> cortes, CancellationToken ct)
    {
        (IControlRig? rig, ParcialPrueba? no) = await Apoyo.RigAsync(ctx, ct).ConfigureAwait(false);
        if (rig is null)
        {
            return no!;
        }

        List<Medida> medidas = new();
        foreach (TipoFallo corte in cortes)
        {
            ParcialPrueba p = await UnCorteAsync(ctx, def, rig, corte, ct).ConfigureAwait(false);
            medidas.AddRange(p.Medidas.Select(m => new Medida(corte.ToString().ToLowerInvariant() + "_" + m.Nombre, m.Valor, m.Unidad)));
            if (p.Estado != EstadoPrueba.Superada)
            {
                return new ParcialPrueba(p.Estado, medidas, p.Ajustes, p.Nota);
            }
        }

        return ParcialPrueba.Superada(medidas, Apoyo.Ajustes(ctx, rig));
    }

    private static async Task<ParcialPrueba> UnCorteAsync(ContextoPruebas ctx, DefinicionPrueba def, IControlRig rig, TipoFallo corte, CancellationToken ct)
    {
        ICoordinadorPtt? movilSimulado = null;
        CancellationTokenSource? latidos = null;
        Task? tareaLatidos = null;
        try
        {
            if (ctx.Simulado)
            {
                Disponibilidad<ICoordinadorPtt> d = await ctx.Dispositivos.ObtenerCoordinadorAsync(MetodoSalida.Cat, null, ct).ConfigureAwait(false);
                if (!d.Disponible)
                {
                    return ParcialPrueba.NoProbada(d.Motivo ?? ctx.T("dev.ptt_no"));
                }

                movilSimulado = d.Dispositivo!;
                await movilSimulado.ActivarAsync("movil:simulado", true, ct).ConfigureAwait(false);
                latidos = new CancellationTokenSource();
                CancellationToken tokenLatidos = latidos.Token;
                tareaLatidos = Task.Run(async () =>
                {
                    while (!tokenLatidos.IsCancellationRequested && (ctx.Dispositivos is not Simulacion.EntornoSimulado sim || sim.LatidoActivo))
                    {
                        movilSimulado.RegistrarLatido("movil:simulado");
                        try
                        {
                            await ctx.Reloj.EsperarAsync(TimeSpan.FromMilliseconds(250), tokenLatidos).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException)
                        {
                            return;
                        }
                    }
                });
            }
            else
            {
                ctx.Interactor.Preguntar(ctx.T("corte.instr_mantener"), TipoPregunta.Continuar);
            }

            EstadoRig estado = await rig.ObtenerEstadoAsync(ct).ConfigureAwait(false);
            if (!estado.Transmitiendo)
            {
                return ParcialPrueba.Fallada(ctx.T("corte.radio_no_transmite"));
            }

            await ctx.Fallos.ProvocarAsync(corte, ct).ConfigureAwait(false);
            TimeSpan t0 = ctx.Reloj.Transcurrido;
            double tope = Math.Min(def.TopeTransmisionSegundos, GuardiaTransmision.TopeDuroSegundos);
            TimeSpan limite = t0 + _liberacion + _margen;
            if (limite - t0 > TimeSpan.FromSeconds(tope))
            {
                limite = t0 + TimeSpan.FromSeconds(tope);
            }

            bool liberado = false;
            while (ctx.Reloj.Transcurrido < limite)
            {
                EstadoRig e = await rig.ObtenerEstadoAsync(ct).ConfigureAwait(false);
                if (!e.Transmitiendo)
                {
                    liberado = true;
                    break;
                }

                await ctx.Reloj.EsperarAsync(TimeSpan.FromMilliseconds(50), ct).ConfigureAwait(false);
            }

            double tardo = (ctx.Reloj.Transcurrido - t0).TotalSeconds;
            if (!liberado)
            {
                await ForzarLiberacionAsync(rig).ConfigureAwait(false);
            }

            await ctx.Fallos.RestaurarAsync(corte, ct).ConfigureAwait(false);
            List<Medida> medidas = new() { new Medida("liberacion", Math.Round(tardo, 2), "s") };
            if (!liberado)
            {
                return ParcialPrueba.Fallada(ctx.T("corte.no_libera", Estadistica.Formato(limite.TotalSeconds - t0.TotalSeconds, 0)), medidas);
            }

            return tardo <= (_liberacion + _toleranciaMedicion).TotalSeconds
                ? ParcialPrueba.Superada(medidas)
                : ParcialPrueba.Fallada(ctx.T("corte.libera_tarde", Estadistica.Formato(tardo)), medidas);
        }
        catch (OperationCanceledException)
        {
            await ForzarLiberacionAsync(rig).ConfigureAwait(false);
            return ParcialPrueba.Cancelada(ctx.T("tx.cancelada_a_medias"));
        }
        finally
        {
            if (latidos is not null)
            {
                await latidos.CancelAsync().ConfigureAwait(false);
                if (tareaLatidos is not null)
                {
                    await tareaLatidos.ConfigureAwait(false);
                }

                latidos.Dispose();
            }

            if (movilSimulado is not null)
            {
                await GuardiaTransmision.LiberarConGarantiaAsync(movilSimulado, "movil:simulado").ConfigureAwait(false);
            }
        }
    }

    private static async Task ForzarLiberacionAsync(IControlRig rig)
    {
        for (int i = 0; i < 3; i++)
        {
            try
            {
                await rig.CambiarPttAsync(false, CancellationToken.None).ConfigureAwait(false);
                return;
            }
            catch (Exception)
            {
                // Se reintenta: soltar siempre es seguro.
            }
        }
    }
}

/// <summary>Ejecutores de las pruebas del TNC KISS (HW-TNC).</summary>
public static class PruebasTnc
{
    /// <summary>Registra los ejecutores.</summary>
    /// <param name="r">Registro.</param>
    public static void Registrar(RegistroEjecutores r)
    {
        r.Registrar("HW-TNC-01", Bucle);
        r.Registrar("HW-TNC-02", Escuchar);
    }

    private static async Task<ParcialPrueba> Bucle(ContextoPruebas ctx, DefinicionPrueba def, CancellationToken ct)
    {
        Disponibilidad<ITncKiss> d = await ctx.Dispositivos.ObtenerTncAsync(ct).ConfigureAwait(false);
        if (!d.Disponible)
        {
            return ParcialPrueba.NoProbada(d.Motivo ?? ctx.T("dev.tnc_no"));
        }

        if (d.Dispositivo!.EsReal)
        {
            return ParcialPrueba.NoProbada(ctx.T("tnc.real_no_bucle"));
        }

        byte[] trama = { 0x01, CodecKiss.Fend, 0x02, CodecKiss.Fesc, 0x03, 0xAA, 0x55 };
        byte[]? vuelta = await d.Dispositivo.BucleAsync(trama, ct).ConfigureAwait(false);
        return vuelta is not null && vuelta.AsSpan().SequenceEqual(trama)
            ? ParcialPrueba.Superada(new List<Medida> { new("bytes", trama.Length, "bytes") })
            : ParcialPrueba.Fallada(ctx.T("tnc.no_vuelve"));
    }

    private static async Task<ParcialPrueba> Escuchar(ContextoPruebas ctx, DefinicionPrueba def, CancellationToken ct)
    {
        Disponibilidad<ITncKiss> d = await ctx.Dispositivos.ObtenerTncAsync(ct).ConfigureAwait(false);
        if (!d.Disponible)
        {
            return ParcialPrueba.NoProbada(d.Motivo ?? ctx.T("dev.tnc_no"));
        }

        string? error = await d.Dispositivo!.EscucharAsync(TimeSpan.FromSeconds(2), ctx.Reloj, ct).ConfigureAwait(false);
        if (error is null)
        {
            return ParcialPrueba.Superada(nota: d.Dispositivo.EsReal ? null : ctx.T("tnc.simulado"));
        }

        return string.Equals(error, "ocupado", StringComparison.Ordinal)
            ? ParcialPrueba.NoProbada(ctx.T("tnc.ocupado"))
            : ParcialPrueba.Fallada(ctx.T("tnc.error", error));
    }
}
