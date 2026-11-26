using System.Diagnostics;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Medicion;
using RadioAficionado.PruebasHardware.Modelo;
using RadioAficionado.PruebasHardware.Seguridad;

namespace RadioAficionado.PruebasHardware.Pruebas;

/// <summary>Ejecutores de las pruebas de radio y CAT (HW-RIG).</summary>
public static class PruebasRig
{
    /// <summary>Registra los ejecutores.</summary>
    /// <param name="r">Registro.</param>
    public static void Registrar(RegistroEjecutores r)
    {
        r.Registrar("HW-RIG-01", Conectar);
        r.Registrar("HW-RIG-02", LatenciaFrecuencia);
        r.Registrar("HW-RIG-03", ModoYBanda);
        r.Registrar("HW-RIG-04", MedidoresEnTransmision);
        r.Registrar("HW-RIG-05", Split);
        r.Registrar("HW-RIG-06", (c, d, t) => Fallo(c, d, TipoFallo.CableUsb, false, 30, t));
        r.Registrar("HW-RIG-07", (c, d, t) => Fallo(c, d, TipoFallo.RadioApagada, false, 30, t));
        r.Registrar("HW-RIG-08", (c, d, t) => Fallo(c, d, TipoFallo.MotorMuerto, true, 10, t));
    }

    private static async Task<ParcialPrueba> Conectar(ContextoPruebas ctx, DefinicionPrueba def, CancellationToken ct)
    {
        (IControlRig? rig, ParcialPrueba? no) = await Apoyo.RigAsync(ctx, ct).ConfigureAwait(false);
        if (rig is null)
        {
            return no!;
        }

        long inicio = Stopwatch.GetTimestamp();
        EstadoRig estado = await rig.ObtenerEstadoAsync(ct).ConfigureAwait(false);
        double ms = Stopwatch.GetElapsedTime(inicio).TotalMilliseconds;
        List<Medida> medidas = new()
        {
            new Medida("tiempo_lectura", Math.Round(ms, 1), "ms"),
            new Medida("frecuencia", estado.Frecuencia.Hz, "Hz")
        };

        return ms < 5000
            ? ParcialPrueba.Superada(medidas, Apoyo.Ajustes(ctx, rig))
            : ParcialPrueba.Fallada(ctx.T("rig.lectura_lenta", Estadistica.Formato(ms, 0)), medidas, Apoyo.Ajustes(ctx, rig));
    }

    private static async Task<ParcialPrueba> LatenciaFrecuencia(ContextoPruebas ctx, DefinicionPrueba def, CancellationToken ct)
    {
        (IControlRig? rig, ParcialPrueba? no) = await Apoyo.RigAsync(ctx, ct).ConfigureAwait(false);
        if (rig is null)
        {
            return no!;
        }

        EstadoRig original = await rig.ObtenerEstadoAsync(ct).ConfigureAwait(false);
        Frecuencia a = original.Frecuencia;
        Frecuencia b = Frecuencia.DesdeHz(a.Hz + 1000);
        int contador = 0;
        try
        {
            ResultadoLatencia r = await MedidorLatencia.MedirAsync(
                async token =>
                {
                    Frecuencia destino = (contador++ % 2 == 0) ? b : a;
                    await rig.CambiarFrecuenciaAsync(destino, token).ConfigureAwait(false);
                    EstadoRig lectura = await rig.ObtenerEstadoAsync(token).ConfigureAwait(false);
                    return lectura.Frecuencia.Hz == destino.Hz;
                },
                ctx.Opciones.Muestras,
                MedidorLatencia.UmbralFrecuenciaMs,
                null,
                ct).ConfigureAwait(false);
            return Apoyo.DesdeLatencia(ctx, r, "frecuencia", "rig-frecuencia-p95", Apoyo.Ajustes(ctx, rig));
        }
        finally
        {
            await Restaurar(() => rig.CambiarFrecuenciaAsync(a, CancellationToken.None)).ConfigureAwait(false);
        }
    }

    private static async Task<ParcialPrueba> ModoYBanda(ContextoPruebas ctx, DefinicionPrueba def, CancellationToken ct)
    {
        (IControlRig? rig, ParcialPrueba? no) = await Apoyo.RigAsync(ctx, ct).ConfigureAwait(false);
        if (rig is null)
        {
            return no!;
        }

        EstadoRig original = await rig.ObtenerEstadoAsync(ct).ConfigureAwait(false);
        SubModoOperacion destinoSub = original.SubModo == SubModoOperacion.USB ? SubModoOperacion.LSB : SubModoOperacion.USB;
        Frecuencia destinoFrecuencia = original.Frecuencia.Hz >= 10_000_000 ? Frecuencia.DesdeHz(7_100_000) : Frecuencia.DesdeHz(14_200_000);
        try
        {
            await rig.CambiarModoAsync(ModoOperacion.SSB, destinoSub, ct).ConfigureAwait(false);
            EstadoRig tras = await rig.ObtenerEstadoAsync(ct).ConfigureAwait(false);
            if (tras.Modo != ModoOperacion.SSB || (tras.SubModo is not null && tras.SubModo != destinoSub))
            {
                return ParcialPrueba.Fallada(ctx.T("rig.modo_no_refleja"), ajustes: Apoyo.Ajustes(ctx, rig));
            }

            await rig.CambiarFrecuenciaAsync(destinoFrecuencia, ct).ConfigureAwait(false);
            EstadoRig trasBanda = await rig.ObtenerEstadoAsync(ct).ConfigureAwait(false);
            return trasBanda.Frecuencia.Hz == destinoFrecuencia.Hz
                ? ParcialPrueba.Superada(ajustes: Apoyo.Ajustes(ctx, rig))
                : ParcialPrueba.Fallada(ctx.T("rig.banda_no_refleja"), ajustes: Apoyo.Ajustes(ctx, rig));
        }
        finally
        {
            await Restaurar(() => rig.CambiarModoAsync(original.Modo, original.SubModo, CancellationToken.None)).ConfigureAwait(false);
            await Restaurar(() => rig.CambiarFrecuenciaAsync(original.Frecuencia, CancellationToken.None)).ConfigureAwait(false);
        }
    }

    private static async Task<ParcialPrueba> MedidoresEnTransmision(ContextoPruebas ctx, DefinicionPrueba def, CancellationToken ct)
    {
        (IControlRig? rig, ParcialPrueba? no) = await Apoyo.RigAsync(ctx, ct).ConfigureAwait(false);
        if (rig is null)
        {
            return no!;
        }

        Disponibilidad<ICoordinadorPtt> d = await ctx.Dispositivos.ObtenerCoordinadorAsync(MetodoSalida.Cat, null, ct).ConfigureAwait(false);
        if (!d.Disponible)
        {
            return ParcialPrueba.NoProbada(d.Motivo ?? ctx.T("dev.ptt_no"));
        }

        EstadoRig? lectura = null;
        string? errorLectura = null;
        ResultadoTransmision t = await GuardiaTransmision.EjecutarAsync(
            d.Dispositivo!,
            "interno",
            TimeSpan.FromSeconds(GuardiaTransmision.DuracionPorDefectoSegundos),
            def.TopeTransmisionSegundos,
            ctx.Reloj,
            async token =>
            {
                await ctx.Reloj.EsperarAsync(TimeSpan.FromSeconds(0.8), token).ConfigureAwait(false);
                try
                {
                    lectura = await rig.ObtenerEstadoAsync(token).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    errorLectura = ex.Message;
                }
            },
            ct).ConfigureAwait(false);

        ParcialPrueba? problema = ComprobarTransmision(ctx, t);
        if (problema is not null)
        {
            return problema;
        }

        if (lectura is null)
        {
            return ParcialPrueba.Fallada(ctx.T("rig.lectura_error", errorLectura ?? "-"));
        }

        List<Medida> medidas = new()
        {
            new Medida("transmision", Math.Round(t.Transmitido.TotalSeconds, 2), "s"),
            new Medida("swr", lectura.Swr, "relacion"),
            new Medida("alc", lectura.Alc, "%"),
            new Medida("s_meter", lectura.NivelSenal, "unidades")
        };

        bool swrPlausible = lectura.Swr == 0 || (lectura.Swr >= 1.0 && lectura.Swr <= 10.0);
        bool alcPlausible = lectura.Alc is >= 0 and <= 100;
        if (!swrPlausible || !alcPlausible)
        {
            return ParcialPrueba.Fallada(ctx.T("rig.valores_implausibles"), medidas, Apoyo.Ajustes(ctx, rig));
        }

        return ParcialPrueba.Superada(medidas, Apoyo.Ajustes(ctx, rig), lectura.Swr == 0 ? ctx.T("rig.swr_no_disponible") : null);
    }

    private static async Task<ParcialPrueba> Split(ContextoPruebas ctx, DefinicionPrueba def, CancellationToken ct)
    {
        (IControlRig? rig, ParcialPrueba? no) = await Apoyo.RigAsync(ctx, ct).ConfigureAwait(false);
        if (rig is null)
        {
            return no!;
        }

        EstadoRig original = await rig.ObtenerEstadoAsync(ct).ConfigureAwait(false);
        Frecuencia vfoB = Frecuencia.DesdeHz(original.Frecuencia.Hz + 5000);
        try
        {
            await rig.ActivarSplitAsync(false, ct).ConfigureAwait(false);
            EstadoRig ninguno = await rig.ObtenerEstadoAsync(ct).ConfigureAwait(false);
            if (ninguno.SplitActivo)
            {
                return ParcialPrueba.Fallada(ctx.T("rig.split_ninguno"));
            }

            await rig.ActivarSplitAsync(true, ct).ConfigureAwait(false);
            await rig.CambiarFrecuenciaVfoBAsync(vfoB, ct).ConfigureAwait(false);
            EstadoRig radio = await rig.ObtenerEstadoAsync(ct).ConfigureAwait(false);
            if (!radio.SplitActivo || (radio.FrecuenciaVfoB is not null && radio.FrecuenciaVfoB.Value.Hz != vfoB.Hz))
            {
                return ParcialPrueba.Fallada(ctx.T("rig.split_radio"));
            }

            return ParcialPrueba.Superada(ajustes: Apoyo.Ajustes(ctx, rig), nota: ctx.T("rig.split_simulado_nota"));
        }
        finally
        {
            await Restaurar(() => rig.ActivarSplitAsync(original.SplitActivo, CancellationToken.None)).ConfigureAwait(false);
        }
    }

    private static async Task<ParcialPrueba> Fallo(ContextoPruebas ctx, DefinicionPrueba def, TipoFallo tipo, bool seReiniciaSolo, double maxSegundos, CancellationToken ct)
    {
        (IControlRig? rig, ParcialPrueba? no) = await Apoyo.RigAsync(ctx, ct).ConfigureAwait(false);
        if (rig is null)
        {
            return no!;
        }

        await rig.ObtenerEstadoAsync(ct).ConfigureAwait(false);
        await ctx.Fallos.ProvocarAsync(tipo, ct).ConfigureAwait(false);
        TimeSpan t0 = ctx.Reloj.Transcurrido;

        bool detectado = false;
        TimeSpan limiteDeteccion = t0 + TimeSpan.FromSeconds(10);
        while (ctx.Reloj.Transcurrido < limiteDeteccion)
        {
            try
            {
                await rig.ObtenerEstadoAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                detectado = true;
                break;
            }

            await ctx.Reloj.EsperarAsync(TimeSpan.FromMilliseconds(200), ct).ConfigureAwait(false);
        }

        if (!seReiniciaSolo)
        {
            await ctx.Fallos.RestaurarAsync(tipo, ct).ConfigureAwait(false);
        }

        if (!detectado && !seReiniciaSolo)
        {
            return ParcialPrueba.Fallada(ctx.T("fallo.no_detectado"), ajustes: Apoyo.Ajustes(ctx, rig));
        }

        TimeSpan t1 = seReiniciaSolo ? t0 : ctx.Reloj.Transcurrido;
        TimeSpan limite = t1 + TimeSpan.FromSeconds(maxSegundos);
        TimeSpan espera = TimeSpan.FromMilliseconds(200);
        bool recuperado = false;
        while (ctx.Reloj.Transcurrido < limite)
        {
            if (await ctx.Dispositivos.ReconectarRigAsync(ct).ConfigureAwait(false))
            {
                Disponibilidad<IControlRig> nuevo = await ctx.Dispositivos.ObtenerRigAsync(ct).ConfigureAwait(false);
                if (nuevo.Disponible)
                {
                    try
                    {
                        await nuevo.Dispositivo!.ObtenerEstadoAsync(ct).ConfigureAwait(false);
                        recuperado = true;
                        break;
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        // Todavia no responde: se reintenta con espera creciente.
                    }
                }
            }

            await ctx.Reloj.EsperarAsync(espera, ct).ConfigureAwait(false);
            espera = TimeSpan.FromMilliseconds(Math.Min(espera.TotalMilliseconds * 2, 5000));
        }

        double tardo = (ctx.Reloj.Transcurrido - t1).TotalSeconds;
        List<Medida> medidas = new() { new Medida("recuperacion", Math.Round(tardo, 2), "s") };
        if (!recuperado)
        {
            return ParcialPrueba.Fallada(ctx.T("fallo.no_recupera", Estadistica.Formato(maxSegundos, 0)), medidas, Apoyo.Ajustes(ctx, rig));
        }

        string? texto = ctx.Interactor.Preguntar(ctx.T("fallo.pregunta_app"), TipoPregunta.Comprobacion);
        RespuestaManual r = InterpreteRespuestas.Interpretar(texto);
        if (r == RespuestaManual.Interrumpido)
        {
            throw new InterrupcionUsuarioException();
        }

        return r switch
        {
            RespuestaManual.Si => ParcialPrueba.Superada(medidas, Apoyo.Ajustes(ctx, rig), ctx.T("fallo.recuperada", Estadistica.Formato(tardo))),
            RespuestaManual.No => ParcialPrueba.Fallada(ctx.T("fallo.app_no_correcto"), medidas, Apoyo.Ajustes(ctx, rig)),
            _ => new ParcialPrueba(EstadoPrueba.NoProbada, medidas, Apoyo.Ajustes(ctx, rig), ctx.T("fallo.app_omitido", Estadistica.Formato(tardo)))
        };
    }

    /// <summary>Comprueba el resultado de una transmision protegida y devuelve el fallo, o null si fue correcta.</summary>
    /// <param name="ctx">Contexto.</param>
    /// <param name="t">Resultado de la transmision.</param>
    /// <returns>Fallo o null.</returns>
    internal static ParcialPrueba? ComprobarTransmision(ContextoPruebas ctx, ResultadoTransmision t)
    {
        if (t.Cancelada)
        {
            return ParcialPrueba.Cancelada(ctx.T("tx.cancelada_a_medias"));
        }

        if (!t.Liberada)
        {
            return ParcialPrueba.Fallada(ctx.T("tx.ptt_sin_liberar"));
        }

        if (!t.Activada)
        {
            return ParcialPrueba.Fallada(t.Error ?? ctx.T("tx.no_activada"));
        }

        if (t.Error is not null)
        {
            return ParcialPrueba.Fallada(t.Error);
        }

        return null;
    }

    private static async Task Restaurar(Func<Task> accion)
    {
        try
        {
            await accion().ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Restaurar el estado previo es de cortesia: si la radio no responde, la prueba ya informo de ello.
        }
    }
}

/// <summary>Ejecutores de las pruebas de PTT y transmision (HW-PTT).</summary>
public static class PruebasPtt
{
    /// <summary>Registra los ejecutores.</summary>
    /// <param name="r">Registro.</param>
    public static void Registrar(RegistroEjecutores r)
    {
        r.Registrar("HW-PTT-01", (c, d, t) => TransmitirUnaVez(c, d, MetodoSalida.Cat, 2.0, t));
        r.Registrar("HW-PTT-02", LineasSerie);
        r.Registrar("HW-PTT-03", Cm108);
        r.Registrar("HW-PTT-04", (c, d, t) => TransmitirUnaVez(c, d, MetodoSalida.Gpio, 2.0, t));
        r.Registrar("HW-PTT-06", LimiteDeTiempo);
        r.Registrar("HW-PTT-07", LatenciaPtt);
    }

    private static async Task<ParcialPrueba> TransmitirUnaVez(ContextoPruebas ctx, DefinicionPrueba def, MetodoSalida metodo, double segundos, CancellationToken ct)
    {
        Disponibilidad<ICoordinadorPtt> d = await ctx.Dispositivos.ObtenerCoordinadorAsync(metodo, null, ct).ConfigureAwait(false);
        if (!d.Disponible)
        {
            return ParcialPrueba.NoProbada(d.Motivo ?? ctx.T("dev.ptt_no"));
        }

        ResultadoTransmision t = await GuardiaTransmision.EjecutarAsync(
            d.Dispositivo!, "interno", TimeSpan.FromSeconds(segundos), def.TopeTransmisionSegundos, ctx.Reloj, null, ct).ConfigureAwait(false);
        ParcialPrueba? problema = RutaProblema(ctx, t);
        if (problema is not null)
        {
            return problema;
        }

        Dictionary<string, string> ajustes = new() { ["metodo_ptt"] = metodo.ToString().ToLowerInvariant() };
        List<Medida> medidas = new() { new Medida("transmision", Math.Round(t.Transmitido.TotalSeconds, 2), "s") };
        return t.Transmitido.TotalSeconds <= segundos + 0.5
            ? ParcialPrueba.Superada(medidas, ajustes)
            : ParcialPrueba.Fallada(ctx.T("ptt.excede", Estadistica.Formato(t.Transmitido.TotalSeconds)), medidas, ajustes);
    }

    private static async Task<ParcialPrueba> LineasSerie(ContextoPruebas ctx, DefinicionPrueba def, CancellationToken ct)
    {
        List<Medida> medidas = new();
        foreach (MetodoSalida metodo in new[] { MetodoSalida.Dtr, MetodoSalida.Rts })
        {
            ParcialPrueba p = await TransmitirUnaVez(ctx, def, metodo, 1.0, ct).ConfigureAwait(false);
            if (p.Estado != EstadoPrueba.Superada)
            {
                return p;
            }

            medidas.AddRange(p.Medidas.Select(m => new Medida(metodo.ToString().ToLowerInvariant() + "_" + m.Nombre, m.Valor, m.Unidad)));
        }

        return ParcialPrueba.Superada(medidas, new Dictionary<string, string> { ["metodos"] = "dtr,rts" });
    }

    private static async Task<ParcialPrueba> Cm108(ContextoPruebas ctx, DefinicionPrueba def, CancellationToken ct)
    {
        Disponibilidad<ICoordinadorPtt> d = await ctx.Dispositivos.ObtenerCoordinadorAsync(MetodoSalida.Cm108, null, ct).ConfigureAwait(false);
        if (!d.Disponible)
        {
            return ParcialPrueba.NoProbada(d.Motivo ?? ctx.T("dev.ptt_no"));
        }

        ICoordinadorPtt ptt = d.Dispositivo!;
        TimeSpan acumulado = TimeSpan.Zero;
        ResultadoLatencia r;
        try
        {
            r = await MedidorLatencia.MedirPropioAsync(
                async token =>
                {
                    TimeSpan inicio = ctx.Reloj.Transcurrido;
                    RespuestaPtt a = await ptt.ActivarAsync("interno", false, token).ConfigureAwait(false);
                    if (!a.Exito)
                    {
                        return null;
                    }

                    long cronometro = Stopwatch.GetTimestamp();
                    await ptt.LiberarAsync("interno", true, CancellationToken.None).ConfigureAwait(false);
                    double ms = Stopwatch.GetElapsedTime(cronometro).TotalMilliseconds;
                    acumulado += ctx.Reloj.Transcurrido - inicio;
                    return ptt.Transmitiendo ? null : ms;
                },
                ctx.Opciones.Muestras,
                MedidorLatencia.UmbralLiberacionCm108Ms,
                () => acumulado.TotalSeconds < GuardiaTransmision.DuracionPorDefectoSegundos,
                ct).ConfigureAwait(false);
        }
        finally
        {
            await GuardiaTransmision.LiberarConGarantiaAsync(ptt, "interno").ConfigureAwait(false);
        }

        if (ptt.Transmitiendo)
        {
            return ParcialPrueba.Fallada(ctx.T("tx.ptt_sin_liberar"));
        }

        return Apoyo.DesdeLatencia(ctx, r, "liberacion", "ptt-cm108-liberacion-p95", new Dictionary<string, string> { ["metodo_ptt"] = "cm108" });
    }

    private static async Task<ParcialPrueba> LimiteDeTiempo(ContextoPruebas ctx, DefinicionPrueba def, CancellationToken ct)
    {
        Disponibilidad<ICoordinadorPtt> d = await ctx.Dispositivos.ObtenerCoordinadorAsync(MetodoSalida.Cat, null, ct).ConfigureAwait(false);
        if (!d.Disponible)
        {
            return ParcialPrueba.NoProbada(d.Motivo ?? ctx.T("dev.ptt_no"));
        }

        ICoordinadorPtt ptt = d.Dispositivo!;
        TimeSpan previo = ptt.LimiteTransmision;
        ptt.Configurar(new ConfiguracionPtt { LimiteSegundos = ConfiguracionPtt.LimiteMinimoSegundos }, MetodoPttPerfil.Cat);
        if (Math.Abs(ptt.LimiteTransmision.TotalSeconds - ConfiguracionPtt.LimiteMinimoSegundos) > 0.01)
        {
            ptt.Configurar(new ConfiguracionPtt { LimiteSegundos = (int)previo.TotalSeconds }, MetodoPttPerfil.Cat);
            return ParcialPrueba.NoProbada(ctx.T("ptt.limite_no_configurable"));
        }

        TimeSpan inicio = TimeSpan.Zero;
        bool activada = false;
        try
        {
            RespuestaPtt a = await ptt.ActivarAsync("interno", false, ct).ConfigureAwait(false);
            if (!a.Exito)
            {
                return ParcialPrueba.Fallada(ctx.T("tx.no_activada"));
            }

            activada = true;
            inicio = ctx.Reloj.Transcurrido;
            TimeSpan tope = inicio + TimeSpan.FromSeconds(Math.Min(def.TopeTransmisionSegundos, GuardiaTransmision.TopeDuroSegundos));
            while (ptt.Transmitiendo && ctx.Reloj.Transcurrido < tope)
            {
                await ctx.Reloj.EsperarAsync(TimeSpan.FromMilliseconds(250), ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            return ParcialPrueba.Cancelada(ctx.T("tx.cancelada_a_medias"));
        }
        finally
        {
            bool seguiaTransmitiendo = activada && ptt.Transmitiendo;
            await GuardiaTransmision.LiberarConGarantiaAsync(ptt, "interno").ConfigureAwait(false);
            ptt.Configurar(new ConfiguracionPtt { LimiteSegundos = Math.Clamp((int)previo.TotalSeconds, ConfiguracionPtt.LimiteMinimoSegundos, ConfiguracionPtt.LimiteMaximoSegundos) }, MetodoPttPerfil.Cat);
            _ = seguiaTransmitiendo;
        }

        double tardo = (ctx.Reloj.Transcurrido - inicio).TotalSeconds;
        List<Medida> medidas = new() { new Medida("liberacion_automatica", Math.Round(tardo, 2), "s") };
        Dictionary<string, string> ajustes = new() { ["limite_prueba_s"] = "10" };

        if (tardo >= GuardiaTransmision.TopeDuroSegundos - 0.01)
        {
            return ParcialPrueba.Fallada(ctx.T("ptt.no_se_libero_sola"), medidas, ajustes);
        }

        return tardo >= ConfiguracionPtt.LimiteMinimoSegundos - 1.0
            ? ParcialPrueba.Superada(medidas, ajustes, ctx.T("ptt.limite_restaurado", Estadistica.Formato(previo.TotalSeconds, 0)))
            : ParcialPrueba.Fallada(ctx.T("ptt.libero_antes", Estadistica.Formato(tardo)), medidas, ajustes);
    }

    private static async Task<ParcialPrueba> LatenciaPtt(ContextoPruebas ctx, DefinicionPrueba def, CancellationToken ct)
    {
        Disponibilidad<ICoordinadorPtt> d = await ctx.Dispositivos.ObtenerCoordinadorAsync(MetodoSalida.Cat, null, ct).ConfigureAwait(false);
        if (!d.Disponible)
        {
            return ParcialPrueba.NoProbada(d.Motivo ?? ctx.T("dev.ptt_no"));
        }

        ICoordinadorPtt ptt = d.Dispositivo!;
        TimeSpan acumulado = TimeSpan.Zero;
        ResultadoLatencia r;
        try
        {
            r = await MedidorLatencia.MedirPropioAsync(
                async token =>
                {
                    TimeSpan inicio = ctx.Reloj.Transcurrido;
                    long cronometro = Stopwatch.GetTimestamp();
                    RespuestaPtt a = await ptt.ActivarAsync("interno", false, token).ConfigureAwait(false);
                    double ms = Stopwatch.GetElapsedTime(cronometro).TotalMilliseconds;
                    await ptt.LiberarAsync("interno", true, CancellationToken.None).ConfigureAwait(false);
                    acumulado += ctx.Reloj.Transcurrido - inicio;
                    return a.Exito ? ms : null;
                },
                ctx.Opciones.Muestras,
                MedidorLatencia.UmbralPttMs,
                () => acumulado.TotalSeconds < GuardiaTransmision.DuracionPorDefectoSegundos,
                ct).ConfigureAwait(false);
        }
        finally
        {
            await GuardiaTransmision.LiberarConGarantiaAsync(ptt, "interno").ConfigureAwait(false);
        }

        if (ptt.Transmitiendo)
        {
            return ParcialPrueba.Fallada(ctx.T("tx.ptt_sin_liberar"));
        }

        return Apoyo.DesdeLatencia(ctx, r, "ptt", "ptt-activacion-p95", new Dictionary<string, string> { ["metodo_ptt"] = "cat" });
    }

    private static ParcialPrueba? RutaProblema(ContextoPruebas ctx, ResultadoTransmision t) => PruebasRig.ComprobarTransmision(ctx, t);
}
