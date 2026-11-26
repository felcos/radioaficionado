using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using RadioAficionado.Dominio.Packet;
using RadioAficionado.Servicio.Resources;

namespace RadioAficionado.Servicio.Tests.Packet;

/// <summary>i18n (paridad es/en, claves del script y de las vistas, marcadores) y reglas de la pantalla de Packet: sin colores fijos, sin HTML inyectado, con ids coherentes.</summary>
public sealed class PacketRecursosTests
{
    private static string Raiz()
    {
        DirectoryInfo? d = new(AppContext.BaseDirectory);
        while (d is not null)
        {
            if (File.Exists(Path.Combine(d.FullName, "RadioAficionado.slnx")))
            {
                return d.FullName;
            }

            d = d.Parent;
        }

        throw new InvalidOperationException("No se encontro la raiz del repositorio.");
    }

    private static Dictionary<string, string> Recursos(string cultura)
    {
        string ruta = Path.Combine(Raiz(), "src", "RadioAficionado.Servicio", "Resources", $"RecursoCompartido.{cultura}.resx");
        return XDocument.Load(ruta).Descendants("data").ToDictionary(x => x.Attribute("name")!.Value, x => x.Element("value")!.Value);
    }

    private static string Leer(params string[] partes) => File.ReadAllText(Path.Combine(new[] { Raiz(), "src", "RadioAficionado.Servicio" }.Concat(partes).ToArray()));

    [Fact]
    public void Claves_EnEspanolEIngles_SonLasMismasYNoEstanVacias()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");

        // Act
        List<string> pktEs = es.Keys.Where(k => k.StartsWith("Pkt_", StringComparison.Ordinal)).OrderBy(k => k).ToList();
        List<string> pktEn = en.Keys.Where(k => k.StartsWith("Pkt_", StringComparison.Ordinal)).OrderBy(k => k).ToList();

        // Assert
        pktEs.Should().Equal(pktEn);
        pktEs.Where(k => k != "Pkt_Causa_Ninguna").Should().OnlyContain(k => es[k].Length > 0 && en[k].Length > 0);
        es.Should().ContainKeys("Titulo_Packet", "Nav_Packet");
        en.Should().ContainKeys("Titulo_Packet", "Nav_Packet");
    }

    [Fact]
    public void ClavesPacket_CoincidenConLasClavesPktDeLosRecursos()
    {
        // Arrange
        List<string> enRecursos = Recursos("es").Keys.Where(k => k.StartsWith("Pkt_", StringComparison.Ordinal)).ToList();

        // Assert
        ClavesPacket.Todas.Should().BeEquivalentTo(enRecursos);
    }

    [Fact]
    public void Marcadores_EnEspanolEIngles_SonLosMismosEnCadaTexto()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");
        Dictionary<string, string> en = Recursos("en");
        Regex marcador = new(@"\{\d+\}");

        // Act
        List<string> distintos = es.Keys.Where(k => k.StartsWith("Pkt_", StringComparison.Ordinal))
            .Where(k => !marcador.Matches(es[k]).Select(m => m.Value).OrderBy(v => v).SequenceEqual(marcador.Matches(en[k]).Select(m => m.Value).OrderBy(v => v)))
            .ToList();

        // Assert
        distintos.Should().BeEmpty();
    }

    [Fact]
    public void Script_UsaSoloClavesQueExisten()
    {
        // Arrange
        string js = Leer("wwwroot", "js", "packet.js");
        // Las claves que acaban en "_" son prefijos que el script completa con un codigo del servidor (se comprueban aparte).
        HashSet<string> usadas = Regex.Matches(js, @"['""](Pkt_[A-Za-z0-9_]+)['""]").Select(m => m.Groups[1].Value).Where(c => !c.EndsWith('_')).ToHashSet();
        Dictionary<string, string> es = Recursos("es");

        // Act
        List<string> faltan = usadas.Where(c => !es.ContainsKey(c)).ToList();

        // Assert
        faltan.Should().BeEmpty();
    }

    [Fact]
    public void Script_LosPrefijosTraducidosTienenTodasSusClaves()
    {
        // Arrange
        Dictionary<string, string> es = Recursos("es");

        // Assert: estados y motivos que el servidor puede devolver
        foreach (EstadoEnlaceTnc e in Enum.GetValues<EstadoEnlaceTnc>())
        {
            es.Should().ContainKey("Pkt_Estado_" + e);
        }

        foreach (CausaFalloTnc c in Enum.GetValues<CausaFalloTnc>())
        {
            es.Should().ContainKey("Pkt_Causa_" + c);
        }

        foreach (MotivoDenegacionTransmision m in Enum.GetValues<MotivoDenegacionTransmision>().Where(x => x != MotivoDenegacionTransmision.Ninguno))
        {
            es.Should().ContainKey("Pkt_Motivo_" + m);
        }

        foreach (EstadoMensajeAprs m in Enum.GetValues<EstadoMensajeAprs>())
        {
            es.Should().ContainKey("Pkt_MsgEstado_" + m);
        }

        foreach (EstadoProcesoTnc p in Enum.GetValues<EstadoProcesoTnc>())
        {
            es.Should().ContainKey("Pkt_Dw_Estado_" + p);
        }

        foreach (string accion in new[] { "correcto", "sin_tramas", "iniciar_tnc", "iniciar_tnc_agw", "cerrar_otro_programa", "revisar_puerto_serie", "revisar_direccion", "sin_respuesta", "limite_reintentos", "revisar_configuracion" })
        {
            es.Should().ContainKey("Pkt_Accion_" + accion);
        }

        foreach (string region in new[] { "Region1", "Region2", "Region3" })
        {
            es.Should().ContainKey("Pkt_Tx_Aviso_" + region);
        }
    }

    [Fact]
    public void Vista_UsaSoloClavesQueExistenYTodosLosIdsDelScriptEstanEnLaVista()
    {
        // Arrange
        string vista = Leer("Views", "Operacion", "Packet.cshtml");
        string js = Leer("wwwroot", "js", "packet.js");
        Dictionary<string, string> es = Recursos("es");
        HashSet<string> claves = Regex.Matches(vista, @"L\[""([A-Za-z0-9_]+)""\]").Select(m => m.Groups[1].Value).ToHashSet();
        HashSet<string> idsVista = Regex.Matches(vista, @"id=""(pkt-[a-z0-9\-]+)""").Select(m => m.Groups[1].Value).ToHashSet();
        HashSet<string> idsScript = Regex.Matches(js, @"(?:el|enlazar)\('(pkt-[a-z0-9\-]+)'").Select(m => m.Groups[1].Value).ToHashSet();

        // Act / Assert
        claves.Where(c => !es.ContainsKey(c)).Should().BeEmpty();
        idsScript.Where(i => i != "pkt-textos" && !idsVista.Contains(i)).Should().BeEmpty();
    }

    [Fact]
    public void Estilos_UsanSoloTokensDelTema_SinColoresFijos()
    {
        // Arrange
        string css = Leer("wwwroot", "css", "packet.css");

        // Assert
        Regex.IsMatch(css, @"#[0-9a-fA-F]{3,8}\b").Should().BeFalse("los colores salen de los tokens del tema");
        Regex.IsMatch(css, @"\b(rgb|hsl)a?\(").Should().BeFalse();
        css.Should().Contain("var(--tema-");
    }

    [Fact]
    public void Script_NoInyectaHtmlNiUsaCdnNiJquery()
    {
        // Arrange
        string js = Leer("wwwroot", "js", "packet.js");

        // Assert
        js.Should().StartWith("'use strict';");
        js.Should().NotContain("innerHTML").And.NotContain("insertAdjacentHTML").And.NotContain("document.write").And.NotContain("eval(");
        js.Should().NotContain("jQuery").And.NotContain("$(").And.NotContain("http://").And.NotContain("https://");
        js.Should().NotContain("var ");
    }

    [Fact]
    public void Vista_NoCargaRecursosExternos()
    {
        // Arrange
        string vista = Leer("Views", "Operacion", "Packet.cshtml");

        // Assert
        vista.Should().NotContain("http://").And.NotContain("https://");
    }
}
