using Microsoft.Extensions.Logging;
using RadioAficionado.Aplicacion.Interoperabilidad;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Interoperabilidad;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Adif;

namespace RadioAficionado.Infraestructura.Interoperabilidad;

/// <summary>Convierte un contacto entrante de otra aplicacion en un contacto del logbook, validando cada dato.</summary>
public static class ConstructorQsoEntrante
{
    /// <summary>Margen de reloj que se tolera hacia el futuro antes de rechazar el contacto.</summary>
    public static readonly TimeSpan MargenFuturo = TimeSpan.FromMinutes(10);

    /// <summary>Crea el contacto o explica por que no se puede.</summary>
    /// <param name="contacto">Contacto entrante.</param>
    /// <param name="indicativoPropioPorDefecto">Indicativo propio configurado, si la aplicacion origen no lo envia.</param>
    /// <param name="ahora">Hora actual (UTC).</param>
    /// <param name="motivo">Motivo del rechazo.</param>
    public static Qso? Crear(ContactoEntrante contacto, string indicativoPropioPorDefecto, DateTimeOffset ahora, out string? motivo)
    {
        ArgumentNullException.ThrowIfNull(contacto);
        motivo = null;

        Indicativo indicativo;
        try
        {
            indicativo = new Indicativo(contacto.Indicativo);
        }
        catch (ArgumentException)
        {
            motivo = $"indicativo no valido: {Acotar(contacto.Indicativo)}";
            return null;
        }

        Indicativo propio;
        string textoPropio = !string.IsNullOrWhiteSpace(contacto.IndicativoPropio) ? contacto.IndicativoPropio : indicativoPropioPorDefecto;
        try
        {
            propio = new Indicativo(string.IsNullOrWhiteSpace(textoPropio) ? "N0CALL" : textoPropio);
        }
        catch (ArgumentException)
        {
            propio = new Indicativo("N0CALL");
        }

        if (contacto.FrecuenciaHz <= 0)
        {
            motivo = "frecuencia no valida";
            return null;
        }

        Frecuencia frecuencia;
        try
        {
            frecuencia = Frecuencia.DesdeHz(contacto.FrecuenciaHz);
        }
        catch (ArgumentException)
        {
            motivo = "frecuencia fuera de rango";
            return null;
        }

        ModoOperacion modo = ModoOperacion.SSB;
        string? textoModo = contacto.Modo?.Trim();
        if (string.IsNullOrWhiteSpace(textoModo) || !ModoOperacionExtensiones.IntentarDesdeAdif(textoModo, out modo))
        {
            if (textoModo is "USB" or "LSB")
            {
                modo = ModoOperacion.SSB;
            }
            else
            {
                motivo = $"modo no reconocido: {Acotar(textoModo)}";
                return null;
            }
        }

        if (contacto.Inicio > ahora + MargenFuturo)
        {
            motivo = "la hora de inicio esta en el futuro";
            return null;
        }

        DateTimeOffset inicio = contacto.Inicio > ahora ? ahora : contacto.Inicio;
        string enviado = !string.IsNullOrWhiteSpace(contacto.SenalEnviada) ? contacto.SenalEnviada.Trim() : (modo.EsDigital() ? "-10" : "59");

        Localizador? localizador = null;
        if (AnalizadorMensajeCq.EsCuadricula(contacto.Localizador))
        {
            localizador = new Localizador(contacto.Localizador!.Trim());
        }

        double? potencia = contacto.PotenciaVatios is > 0 ? contacto.PotenciaVatios : null;
        string? notas = string.IsNullOrWhiteSpace(contacto.Notas) ? null : (contacto.Notas.Length > 500 ? contacto.Notas[..500] : contacto.Notas);

        Qso qso = Qso.Crear(propio, indicativo, inicio, frecuencia, modo, enviado, potencia, localizador, notas);

        if (!string.IsNullOrWhiteSpace(contacto.SenalRecibida))
        {
            DateTimeOffset fin = contacto.Fin.HasValue && contacto.Fin.Value >= inicio ? (contacto.Fin.Value > ahora ? ahora : contacto.Fin.Value) : inicio.AddMinutes(1) > ahora ? ahora : inicio.AddMinutes(1);
            qso.Completar(fin < inicio ? inicio : fin, contacto.SenalRecibida.Trim());
        }

        return qso;
    }

    private static string Acotar(string? texto)
    {
        string limpio = texto ?? string.Empty;
        return limpio.Length > 30 ? limpio[..30] : limpio;
    }
}

/// <summary>
/// Incorpora contactos de otras aplicaciones al logbook (UDP de WSJT-X, mensajes de N1MM+, ADIF) detectando duplicados por
/// indicativo, banda, modo y hora con tolerancia, conservando los campos ADIF desconocidos y avisando a los suscriptores.
/// </summary>
public sealed class ServicioImportacionContactos : IServicioImportacionContactos
{
    private const int MaximoDetalles = 50;

    private readonly IRepositorioQso _repositorio;
    private readonly IUnidadDeTrabajo _unidadDeTrabajo;
    private readonly IDetectorDuplicados _detector;
    private readonly IPublicadorQsoGuardado _publicador;
    private readonly IRepositorioCamposAdif _camposAdif;
    private readonly IServicioConfiguracion _configuracion;
    private readonly TimeProvider _reloj;
    private readonly ILogger<ServicioImportacionContactos> _logger;

    /// <summary>Crea el servicio.</summary>
    public ServicioImportacionContactos(
        IRepositorioQso repositorio,
        IUnidadDeTrabajo unidadDeTrabajo,
        IDetectorDuplicados detector,
        IPublicadorQsoGuardado publicador,
        IRepositorioCamposAdif camposAdif,
        IServicioConfiguracion configuracion,
        ILogger<ServicioImportacionContactos> logger,
        TimeProvider? reloj = null)
    {
        _repositorio = repositorio ?? throw new ArgumentNullException(nameof(repositorio));
        _unidadDeTrabajo = unidadDeTrabajo ?? throw new ArgumentNullException(nameof(unidadDeTrabajo));
        _detector = detector ?? throw new ArgumentNullException(nameof(detector));
        _publicador = publicador ?? throw new ArgumentNullException(nameof(publicador));
        _camposAdif = camposAdif ?? throw new ArgumentNullException(nameof(camposAdif));
        _configuracion = configuracion ?? throw new ArgumentNullException(nameof(configuracion));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _reloj = reloj ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public async Task<DetalleContactoEntrante> ImportarContactoAsync(ContactoEntrante contacto, TimeSpan tolerancia, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(contacto);
        string propio = await ObtenerIndicativoPropioAsync(ct).ConfigureAwait(false);
        Qso? qso = ConstructorQsoEntrante.Crear(contacto, propio, _reloj.GetUtcNow(), out string? motivo);
        if (qso is null)
        {
            return new DetalleContactoEntrante(ResultadoContactoEntrante.Rechazado, motivo, null);
        }

        if (await _detector.EsDuplicadoAsync(contacto.Indicativo, qso.FechaHoraInicio, qso.Frecuencia.ObtenerBanda(), qso.Modo, tolerancia, ct).ConfigureAwait(false))
        {
            return new DetalleContactoEntrante(ResultadoContactoEntrante.Duplicado, "ya existe un contacto equivalente", null);
        }

        await _repositorio.AgregarAsync(qso, ct).ConfigureAwait(false);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        _publicador.NotificarGuardado(qso, contacto.Origen);
        _logger.LogInformation("Contacto recibido por {Origen} guardado: {Indicativo}.", contacto.Origen, qso.IndicativoContacto.Valor);
        return new DetalleContactoEntrante(ResultadoContactoEntrante.Guardado, null, qso.Id);
    }

    /// <inheritdoc />
    public async Task<ResumenImportacion> ImportarAdifAsync(string adif, string origen, string perfil, TimeSpan tolerancia, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(adif);
        ResultadoParserAdif lectura = ParserAdif.Parsear(adif);
        List<string> detalles = new();
        List<Qso> guardados = new();
        int duplicados = 0;
        int rechazados = 0;
        int indice = 0;

        foreach (RegistroAdif registro in lectura.Registros)
        {
            ct.ThrowIfCancellationRequested();
            indice++;
            Qso? qso = ConvertidorAdifQso.ConvertirAQso(registro);
            if (qso is null)
            {
                rechazados++;
                Anotar(detalles, $"registro {indice}: no se pudo interpretar ({registro.Indicativo ?? "sin indicativo"})");
                continue;
            }

            BandaRadio? banda = qso.Frecuencia.ObtenerBanda();
            bool repetidoEnFichero = DetectorDuplicados.EsDuplicado(guardados, qso.IndicativoContacto.Valor, qso.FechaHoraInicio, banda, qso.Modo, tolerancia);
            if (repetidoEnFichero || await _detector.EsDuplicadoAsync(qso.IndicativoContacto.Valor, qso.FechaHoraInicio, banda, qso.Modo, tolerancia, ct).ConfigureAwait(false))
            {
                duplicados++;
                Anotar(detalles, $"registro {indice}: duplicado ({qso.IndicativoContacto.Valor} {qso.FechaHoraInicio:yyyy-MM-dd HH:mm})");
                continue;
            }

            await _repositorio.AgregarAsync(qso, ct).ConfigureAwait(false);
            string? extras = CamposAdifDesconocidos.ASerializar(CamposAdifDesconocidos.Extraer(registro));
            if (extras is not null)
            {
                await _camposAdif.GuardarAsync(qso.Id, extras, ct).ConfigureAwait(false);
            }

            guardados.Add(qso);
        }

        if (guardados.Count > 0)
        {
            await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
            foreach (Qso qso in guardados)
            {
                _publicador.NotificarGuardado(qso, origen);
            }
        }

        foreach (string advertencia in lectura.Advertencias.Take(5))
        {
            Anotar(detalles, "aviso del lector ADIF: " + advertencia);
        }

        _logger.LogInformation("Importacion ADIF ({Perfil}): {Nuevos} nuevos, {Duplicados} duplicados, {Rechazados} rechazados.", perfil, guardados.Count, duplicados, rechazados);
        return new ResumenImportacion(guardados.Count, duplicados, rechazados, detalles);
    }

    private async Task<string> ObtenerIndicativoPropioAsync(CancellationToken ct)
    {
        try
        {
            return (await _configuracion.CargarAsync(ct).ConfigureAwait(false)).Estacion.IndicativoPropio ?? string.Empty;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return string.Empty;
        }
    }

    private static void Anotar(List<string> detalles, string texto)
    {
        if (detalles.Count < MaximoDetalles)
        {
            detalles.Add(texto.Length > 200 ? texto[..200] : texto);
        }
    }
}
