using System.Diagnostics;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.PruebasHardware.Cli;
using RadioAficionado.PruebasHardware.Medicion;
using RadioAficionado.PruebasHardware.Modelo;
using RadioAficionado.PruebasHardware.Seguridad;

namespace RadioAficionado.PruebasHardware.Pruebas;

/// <summary>
/// Motor que ejecuta una lista de pruebas: aplica el permiso de transmision, ejecuta cada prueba, convierte las excepciones en
/// resultados (sin hardware nunca se falla), y si el usuario interrumpe guarda lo obtenido y marca el resto como no probado.
/// </summary>
public sealed class MotorPruebas
{
    private readonly RegistroEjecutores _registro;

    /// <summary>Crea el motor.</summary>
    /// <param name="registro">Registro de ejecutores (por defecto el completo).</param>
    public MotorPruebas(RegistroEjecutores? registro = null)
    {
        _registro = registro ?? RegistroEjecutores.PorDefecto();
    }

    /// <summary>Ejecuta las pruebas en orden.</summary>
    /// <param name="pruebas">Pruebas a ejecutar.</param>
    /// <param name="ctx">Contexto.</param>
    /// <param name="alTerminar">Se llama con cada resultado en cuanto termina (para guardarlo al momento).</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>Un resultado por prueba (las que no llegaron a ejecutarse quedan como no probadas).</returns>
    public async Task<IReadOnlyList<ResultadoPrueba>> EjecutarAsync(
        IReadOnlyList<DefinicionPrueba> pruebas,
        ContextoPruebas ctx,
        Action<ResultadoPrueba>? alTerminar,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(pruebas);
        ArgumentNullException.ThrowIfNull(ctx);

        List<ResultadoPrueba> resultados = new();
        bool interrumpido = false;

        for (int i = 0; i < pruebas.Count; i++)
        {
            DefinicionPrueba def = pruebas[i];
            ParcialPrueba parcial;

            if (interrumpido || ct.IsCancellationRequested)
            {
                interrumpido = true;
                parcial = ParcialPrueba.NoProbada(ctx.T("motor.interrumpida"));
            }
            else
            {
                ctx.Interactor.Mostrar(ctx.T("motor.progreso", i + 1, pruebas.Count, def.Id, ctx.Traductor.Idioma == "en" ? def.TituloEn : def.Titulo));
                try
                {
                    parcial = await EjecutarUnaAsync(def, ctx, ct).ConfigureAwait(false);
                }
                catch (InterrupcionUsuarioException)
                {
                    interrumpido = true;
                    parcial = ParcialPrueba.NoProbada(ctx.T("motor.sin_respuesta"));
                }
                catch (OperationCanceledException)
                {
                    interrumpido = true;
                    parcial = ParcialPrueba.Cancelada(ctx.T("motor.interrumpida_usuario"));
                }
                catch (Exception ex)
                {
                    parcial = ParcialPrueba.Fallada(ctx.T("motor.excepcion", ex.GetType().Name, ex.Message));
                }
            }

            ResultadoPrueba resultado = new(
                def.Id,
                parcial.Estado,
                ctx.AhoraUtc().ToString("O"),
                ctx.VersionApp,
                ctx.Sistema,
                parcial.Medidas,
                parcial.Ajustes,
                parcial.Nota,
                ctx.Simulado);
            resultados.Add(resultado);
            alTerminar?.Invoke(resultado);
        }

        return resultados;
    }

    private async Task<ParcialPrueba> EjecutarUnaAsync(DefinicionPrueba def, ContextoPruebas ctx, CancellationToken ct)
    {
        if (def.Transmite)
        {
            DecisionTransmision decision = PermisoTransmision.Solicitar(ctx, def);
            if (!decision.Autorizada)
            {
                return decision.EstadoSiNo == EstadoPrueba.Cancelada
                    ? ParcialPrueba.Cancelada(decision.Motivo)
                    : ParcialPrueba.NoProbada(decision.Motivo);
            }
        }

        Ejecutor? ejecutor = _registro.Obtener(def.Id);
        if (ejecutor is null)
        {
            return await PruebaManual.EjecutarAsync(ctx, def, ct).ConfigureAwait(false);
        }

        return await ejecutor(ctx, def, ct).ConfigureAwait(false);
    }
}

/// <summary>Prueba de larga duracion (8 horas por defecto) sin transmitir: registra reconexiones, memoria y muestras perdidas.</summary>
public static class PruebaLarga
{
    /// <summary>Identificador de la prueba de larga duracion.</summary>
    public const string Id = "HW-RIG-10";

    /// <summary>Ejecuta la prueba de larga duracion.</summary>
    /// <param name="ctx">Contexto.</param>
    /// <param name="ct">Token de cancelacion (si se interrumpe, se guarda lo medido hasta ese momento).</param>
    /// <returns>Resultado parcial.</returns>
    public static async Task<ParcialPrueba> EjecutarAsync(ContextoPruebas ctx, CancellationToken ct)
    {
        (IControlRig? rig, ParcialPrueba? no) = await Apoyo.RigAsync(ctx, ct).ConfigureAwait(false);
        if (rig is null)
        {
            return no!;
        }

        TimeSpan duracion = TimeSpan.FromHours(Math.Max(0.001, ctx.Opciones.HorasLarga));
        TimeSpan paso = TimeSpan.FromSeconds(Math.Clamp(duracion.TotalSeconds / 200.0, 1, 30));
        TimeSpan inicio = ctx.Reloj.Transcurrido;
        int lecturas = 0;
        int errores = 0;
        int reconexiones = 0;
        double memoriaInicial = MemoriaMb();
        double memoriaMaxima = memoriaInicial;
        double memoriaServicioMaxima = MemoriaServicioMb();
        bool interrumpida = false;

        IReceptorSdr? sdr = null;
        AcumuladorCaptura? acumulador = null;
        Disponibilidad<IReceptorSdr> d = await ctx.Dispositivos.ObtenerSdrAsync(ctx.Opciones, ct).ConfigureAwait(false);
        if (d.Disponible && d.Dispositivo!.ObtenerDispositivosDisponibles().Count > 0)
        {
            try
            {
                sdr = d.Dispositivo;
                await sdr.ConectarAsync(PruebasSdr.CadenaDeConexion(sdr.ObtenerDispositivosDisponibles()[0]), ct).ConfigureAwait(false);
                acumulador = new AcumuladorCaptura();
                sdr.MuestrasRecibidas += (_, b) => acumulador.Agregar(b);
            }
            catch (Exception)
            {
                sdr = null;
                acumulador = null;
            }
        }

        try
        {
            while (ctx.Reloj.Transcurrido - inicio < duracion && !ct.IsCancellationRequested)
            {
                try
                {
                    await rig.ObtenerEstadoAsync(ct).ConfigureAwait(false);
                    lecturas++;
                }
                catch (OperationCanceledException)
                {
                    interrumpida = true;
                    break;
                }
                catch (Exception)
                {
                    errores++;
                    if (await ctx.Dispositivos.ReconectarRigAsync(ct).ConfigureAwait(false))
                    {
                        reconexiones++;
                        Disponibilidad<IControlRig> nuevo = await ctx.Dispositivos.ObtenerRigAsync(ct).ConfigureAwait(false);
                        if (nuevo.Disponible)
                        {
                            rig = nuevo.Dispositivo!;
                        }
                    }
                }

                memoriaMaxima = Math.Max(memoriaMaxima, MemoriaMb());
                memoriaServicioMaxima = Math.Max(memoriaServicioMaxima, MemoriaServicioMb());
                try
                {
                    await ctx.Reloj.EsperarAsync(paso, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    interrumpida = true;
                    break;
                }
            }
        }
        finally
        {
            if (sdr is not null)
            {
                await sdr.DesconectarAsync(CancellationToken.None).ConfigureAwait(false);
                sdr.Dispose();
            }
        }

        double horas = (ctx.Reloj.Transcurrido - inicio).TotalHours;
        List<Medida> medidas = new()
        {
            new Medida("duracion", Math.Round(horas, 3), "h"),
            new Medida("lecturas", lecturas, "lecturas"),
            new Medida("errores", errores, "errores"),
            new Medida("reconexiones", reconexiones, "reconexiones"),
            new Medida("memoria_herramienta_inicial", Math.Round(memoriaInicial, 1), "MB"),
            new Medida("memoria_herramienta_maxima", Math.Round(memoriaMaxima, 1), "MB")
        };
        if (memoriaServicioMaxima > 0)
        {
            medidas.Add(new Medida("memoria_servicio_maxima", Math.Round(memoriaServicioMaxima, 1), "MB"));
        }

        string notaSdr;
        if (acumulador is not null && sdr is not null)
        {
            ResumenCaptura r = acumulador.Resumen(sdr.TasaDeMuestreoHz);
            medidas.Add(new Medida("muestras_perdidas_estimadas", r.PerdidasEstimadas, "muestras"));
            notaSdr = ctx.T("larga.sdr_medido");
        }
        else
        {
            notaSdr = ctx.T("larga.sin_sdr");
        }

        if (interrumpida || ct.IsCancellationRequested)
        {
            return new ParcialPrueba(EstadoPrueba.NoProbada, medidas, new Dictionary<string, string>(), ctx.T("larga.interrumpida", Estadistica.Formato(horas, 2)) + " " + notaSdr);
        }

        bool crece = memoriaMaxima - memoriaInicial > 100 && memoriaMaxima > memoriaInicial * 1.5;
        if (errores > 0 && reconexiones < errores)
        {
            return ParcialPrueba.Fallada(ctx.T("larga.sin_recuperar", errores, reconexiones), medidas);
        }

        return crece
            ? ParcialPrueba.Fallada(ctx.T("larga.memoria_crece"), medidas)
            : ParcialPrueba.Superada(medidas, nota: notaSdr);
    }

    private static double MemoriaMb()
    {
        using Process p = Process.GetCurrentProcess();
        return p.WorkingSet64 / 1048576.0;
    }

    private static double MemoriaServicioMb()
    {
        try
        {
            Process[] procesos = Process.GetProcessesByName("RadioAficionado.Servicio");
            double max = 0;
            foreach (Process p in procesos)
            {
                max = Math.Max(max, p.WorkingSet64 / 1048576.0);
                p.Dispose();
            }

            return max;
        }
        catch (Exception)
        {
            return 0;
        }
    }
}
