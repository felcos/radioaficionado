using FluentAssertions;
using RadioAficionado.Aplicacion.Demo;
using RadioAficionado.Dominio.Calidad;
using RadioAficionado.Dominio.Demo;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Demo;

namespace RadioAficionado.Infraestructura.Tests.Demo;

/// <summary>
/// Sesiones doradas: una sesion de ejemplo se reproduce y se compara con el comparador unico de decodificaciones; la comprobacion falla
/// indicando la diferencia si lo reproducido ya no coincide con lo guardado.
/// </summary>
public sealed class SesionesDoradasTests : CarpetaTemporalDemo
{
    private static SesionLeida Leida(IEnumerable<(double T, string Texto, int Hz, int Snr)> decodificaciones)
    {
        ManifiestoSesion manifiesto = new() { InicioUtc = Inicio, DuracionSegundos = 60 };
        List<EventoSesion> eventos = new();
        long n = 1;
        foreach ((double t, string texto, int hz, int snr) in decodificaciones)
        {
            EventoSesion e = EventoSesion.Crear("decodificacion", t, Inicio.AddSeconds(t), new { texto, hz, snr, dt = 0.1, modo = "FT8" });
            e.Orden = n++;
            eventos.Add(e);
        }

        return new SesionLeida(manifiesto, eventos, new ResultadoValidacionSesion(true, manifiesto, Array.Empty<string>(), Array.Empty<string>(), null));
    }

    private static readonly (double, string, int, int)[] Dorada =
    {
        (1.0, "CQ K1ABC FN42", 1000, -10), (1.0, "CQ W9XYZ EN52", 1800, -14), (16.0, "K1ABC EA4TST IN80", 1000, -9), (31.0, "EA4TST K1ABC -05", 1000, -11)
    };

    [Fact]
    public async Task Reproducir_UnaSesionDorada_LasDecodificacionesReproducidasCoincidenConLasGuardadas()
    {
        // Arrange
        SesionLeida dorada = Leida(Dorada);
        ReproductorSesion reproductor = new(dorada, new RelojDemoManual(Inicio));
        List<EventoSesion> reproducidos = new();
        reproductor.EventoReproducido += (_, e) => reproducidos.Add(e);

        // Act
        reproductor.AvanzarHasta(100);
        ManifiestoSesion m = new() { InicioUtc = Inicio };
        SesionLeida actual = new(m, reproducidos, dorada.Resultado);
        DiferenciaReprocesado diferencia = ReprocesadorSesion.Comparar(dorada, actual);
        await Task.CompletedTask;

        // Assert
        diferencia.Identica.Should().BeTrue();
        diferencia.Coincidencias.Should().Be(4);
    }

    [Fact]
    public void Comparar_SiUnaDecodificacionDesaparece_LaComprobacionIndicaCualEs()
    {
        // Arrange
        SesionLeida dorada = Leida(Dorada);
        SesionLeida actual = Leida(Dorada.Where(d => d.Item2 != "CQ W9XYZ EN52"));

        // Act
        DiferenciaReprocesado diferencia = ReprocesadorSesion.Comparar(dorada, actual);

        // Assert
        diferencia.Identica.Should().BeFalse();
        diferencia.Perdidos.Should().ContainSingle(p => p.Texto == "CQ W9XYZ EN52");
        diferencia.Extras.Should().BeEmpty();
    }

    [Fact]
    public void Comparar_SiAparecenMensajesNuevos_SeListanComoExtras()
    {
        // Arrange
        SesionLeida dorada = Leida(Dorada);
        SesionLeida actual = Leida(Dorada.Concat(new[] { (31.0, "CQ DL1XX JO62", 2200, -20) }));

        // Act
        DiferenciaReprocesado diferencia = ReprocesadorSesion.Comparar(dorada, actual);

        // Assert
        diferencia.Perdidos.Should().BeEmpty();
        diferencia.Extras.Should().ContainSingle(p => p.Texto == "CQ DL1XX JO62");
    }

    [Fact]
    public void Comparar_LaFrecuenciaDentroDeLaToleranciaSigueCoincidiendo()
    {
        // Arrange
        SesionLeida dorada = Leida(Dorada);
        SesionLeida actual = Leida(Dorada.Select(d => (d.Item1, d.Item2, d.Item3 + 6, d.Item4)));

        // Assert
        ReprocesadorSesion.Comparar(dorada, actual).Identica.Should().BeTrue();
        ReprocesadorSesion.Comparar(dorada, actual, toleranciaHz: 3).Identica.Should().BeFalse();
    }

    [Fact]
    public async Task ReprocesarAsync_ConElAudioGrabado_ElDecodificadorActualDaLaDiferenciaConLoGrabado()
    {
        // Arrange: sesion real con audio y decodificaciones grabadas; el decodificador de pruebas devuelve todo menos un mensaje.
        string ruta = await GrabarSesionDeEjemploAsync();
        SesionLeida sesion = Abrir(ruta, out ContenidoZipSesion contenido);
        using (contenido)
        {
            IReadOnlyList<MensajeReferencia> grabadas = UtilidadesSesion.DecodificacionesComoReferencia(sesion.Eventos);
            int periodosPedidos = 0;
            int muestrasRecibidas = 0;

            // Act
            DiferenciaReprocesado diferencia = await ReprocesadorSesion.ReprocesarAsync(sesion, contenido, (solicitud, _) =>
            {
                periodosPedidos++;
                muestrasRecibidas = solicitud.Pcm.Length;
                IReadOnlyList<MensajeReferencia> salida = grabadas.Where(g => g.IdPeriodo == solicitud.IdPeriodo && !g.Texto.StartsWith("EA4TST K1ABC", StringComparison.Ordinal)).ToList();
                return Task.FromResult(salida);
            });

            // Assert
            diferencia.Periodos.Should().Be(1);
            periodosPedidos.Should().Be(1);
            muestrasRecibidas.Should().Be(15 * 12000);
            diferencia.Perdidos.Should().ContainSingle();
            diferencia.Coincidencias.Should().Be(1);
        }
    }
}
