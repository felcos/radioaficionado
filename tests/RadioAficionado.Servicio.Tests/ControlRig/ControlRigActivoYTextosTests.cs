using System.Globalization;
using FluentAssertions;
using RadioAficionado.Dominio.ControlRig;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Tests.Rig.Dobles;
using RadioAficionado.Servicio.ControlRig;

namespace RadioAficionado.Servicio.Tests.ControlRig;

/// <summary>
/// Pruebas de <see cref="ControlRigActivo"/>: el <see cref="IControlRig"/> que usan el relay y el resto del Servicio.
/// </summary>
public sealed class ControlRigActivoTests
{
    [Fact]
    public async Task SinRadio_NoEstaConectadoYLasOrdenesLanzan()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        await using ControlRigActivo control = new(entorno.Servicio);

        // Act
        Func<Task> accion = async () => await control.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(7_074_000));

        // Assert
        control.EstaConectado.Should().BeFalse();
        await accion.Should().ThrowAsync<InvalidOperationException>().WithMessage("*radio*");
    }

    [Fact]
    public async Task ConRadioActivo_DelegaLasOrdenes()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);
        await using ControlRigActivo control = new(entorno.Servicio);

        // Act
        await control.CambiarFrecuenciaAsync(Frecuencia.DesdeHz(7_074_000));
        await control.CambiarPttAsync(true);

        // Assert
        control.EstaConectado.Should().BeTrue();
        entorno.Fabrica.Creados[0].Control.Llamadas.Should().Contain(new[] { "FREQ 7074000", "PTT 1" });
        control.ModeloRadio.Should().Contain("FT-891");
    }

    [Fact]
    public async Task Conectar_ActivaElUltimoPerfilUsado()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());
        await entorno.Repositorio.EstablecerActivoAsync(perfil.Id);
        await using ControlRigActivo control = new(entorno.Servicio);

        // Act
        await control.ConectarAsync();

        // Assert
        entorno.Servicio.Conectado.Should().BeTrue();
    }

    [Fact]
    public async Task Conectar_SinPerfilGuardado_LanzaConElMotivo()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        await using ControlRigActivo control = new(entorno.Servicio);

        // Act
        Func<Task> accion = async () => await control.ConectarAsync();

        // Assert
        await accion.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Desconectar_LiberaElRadioDelServicio()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);
        await using ControlRigActivo control = new(entorno.Servicio);

        // Act
        await control.DesconectarAsync();

        // Assert
        entorno.Servicio.Conectado.Should().BeFalse();
        control.EstaConectado.Should().BeFalse();
    }

    [Fact]
    public async Task EventoDeEstado_SeReenviaYSigueFuncionandoTrasCambiarDePerfil()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio primero = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib("Primero"));
        PerfilRadio segundo = await entorno.GuardarAsync(EntornoConexionRig.PerfilNativo("Segundo"));
        await entorno.Servicio.ActivarPerfilAsync(primero.Id);
        await using ControlRigActivo control = new(entorno.Servicio);
        List<EstadoRig> recibidos = new();
        control.EstadoCambiado += (_, e) => recibidos.Add(e);

        // Act
        entorno.Fabrica.Creados[0].Control.EmitirEstado(new EstadoRig { Frecuencia = Frecuencia.DesdeHz(7_000_000) });
        await entorno.Servicio.ActivarPerfilAsync(segundo.Id);
        entorno.Fabrica.Creados[1].Control.EmitirEstado(new EstadoRig { Frecuencia = Frecuencia.DesdeHz(3_700_000) });
        entorno.Fabrica.Creados[0].Control.EmitirEstado(new EstadoRig { Frecuencia = Frecuencia.DesdeHz(1_800_000) });

        // Assert: llegan los del radio activo y no los del que se cerro.
        recibidos.Select(e => e.Frecuencia.Hz).Should().Equal(7_000_000L, 3_700_000L);
    }

    [Fact]
    public async Task DisposeAsync_NoCierraElRadio()
    {
        // Arrange
        await using EntornoConexionRig entorno = new();
        PerfilRadio perfil = await entorno.GuardarAsync(EntornoConexionRig.PerfilHamlib());
        await entorno.Servicio.ActivarPerfilAsync(perfil.Id);
        ControlRigActivo control = new(entorno.Servicio);

        // Act
        await control.DisposeAsync();

        // Assert
        entorno.Servicio.Conectado.Should().BeTrue();
    }
}

/// <summary>
/// Pruebas de los textos del control de radio en espanol e ingles (i18n).
/// </summary>
public sealed class TextosControlRigTests
{
    [Fact]
    public void CadaCodigoTieneTextoEnEspanolEIngles()
    {
        // Act & Assert
        foreach (string codigo in TextosControlRig.CodigosConocidos)
        {
            string es = TextosControlRig.Obtener(codigo, "es", "a", "b");
            string en = TextosControlRig.Obtener(codigo, "en", "a", "b");
            es.Should().NotBeNullOrWhiteSpace(codigo);
            en.Should().NotBeNullOrWhiteSpace(codigo);
        }
    }

    [Fact]
    public void LosCodigosPublicosEstanTodosDefinidos()
    {
        // Arrange
        IEnumerable<string> declarados = typeof(TextosControlRig.Codigos)
            .GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!);

        // Assert
        declarados.Should().OnlyContain(c => TextosControlRig.CodigosConocidos.Contains(c));
    }

    [Fact]
    public void LosTextosEnInglesSonDistintosDeLosDeEspanol()
    {
        // Arrange: PuertoOcupado es el mensaje ya redactado por quien detecta el fallo.
        IEnumerable<string> codigos = TextosControlRig.CodigosConocidos.Where(c => c != TextosControlRig.Codigos.PuertoOcupado);

        // Act & Assert
        foreach (string codigo in codigos)
        {
            TextosControlRig.Obtener(codigo, "en", "x", "y").Should().NotBe(TextosControlRig.Obtener(codigo, "es", "x", "y"), codigo);
        }
    }

    [Fact]
    public void Obtener_ConArgumentos_LosInserta()
    {
        // Act
        string texto = TextosControlRig.Obtener(TextosControlRig.Codigos.ConectadoExterno, "en", "localhost", "4532");

        // Assert
        texto.Should().Be("Connected to external rigctld at localhost:4532.");
    }

    [Fact]
    public void Obtener_IdiomaDesconocido_UsaEspanol()
    {
        // Act & Assert
        TextosControlRig.Obtener(TextosControlRig.Codigos.Desconectado, "fr").Should().Be("Desconectado.");
    }

    [Fact]
    public void Obtener_CodigoDesconocido_DevuelveElCodigo()
    {
        // Act & Assert
        TextosControlRig.Obtener("no_existe", "es").Should().Be("no_existe");
    }

    [Fact]
    public void Crear_UsaElIdiomaDeLaInterfazActual()
    {
        // Arrange
        CultureInfo anterior = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("en");

            // Act
            MensajeRig mensaje = TextosControlRig.Crear(TextosControlRig.Codigos.Desconectado);

            // Assert
            mensaje.Texto.Should().Be("Disconnected.");
            mensaje.Codigo.Should().Be(TextosControlRig.Codigos.Desconectado);
        }
        finally
        {
            CultureInfo.CurrentUICulture = anterior;
        }
    }

    [Fact]
    public void Crear_ConservaLosArgumentosParaQueLaInterfazTraduzca()
    {
        // Act
        MensajeRig mensaje = TextosControlRig.Crear(TextosControlRig.Codigos.ErrorConexion, "timeout");

        // Assert
        mensaje.Argumentos.Should().Equal("timeout");
    }
}
