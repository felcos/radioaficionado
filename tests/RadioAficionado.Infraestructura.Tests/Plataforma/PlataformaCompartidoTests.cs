using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using RadioAficionado.Compartido.Plataforma;

namespace RadioAficionado.Infraestructura.Tests.Plataforma;

public sealed class CifradorFrasePasoTests
{
    [Fact]
    public void Descifrar_ConLaMismaFrase_DevuelveLosDatosOriginales()
    {
        byte[] datos = Encoding.UTF8.GetBytes("secreto de prueba");

        byte[] sobre = CifradorFrasePaso.Cifrar(datos, "frase de paso larga");
        byte[]? claro = CifradorFrasePaso.Descifrar(sobre, "frase de paso larga");

        claro.Should().Equal(datos);
    }

    [Fact]
    public void Descifrar_ConFraseIncorrecta_DevuelveNulo()
    {
        byte[] sobre = CifradorFrasePaso.Cifrar([1, 2, 3], "frase correcta 1");

        CifradorFrasePaso.Descifrar(sobre, "frase incorrecta").Should().BeNull();
    }

    [Fact]
    public void Descifrar_ConSobreAlterado_DevuelveNulo()
    {
        byte[] sobre = CifradorFrasePaso.Cifrar(Encoding.UTF8.GetBytes("datos"), "frase correcta 1");
        sobre[^1] ^= 0xFF;

        CifradorFrasePaso.Descifrar(sobre, "frase correcta 1").Should().BeNull();
    }

    [Fact]
    public void Cifrar_DosVecesLosMismosDatos_ProduceSobresDistintos()
    {
        byte[] a = CifradorFrasePaso.Cifrar([9, 9, 9], "frase correcta 1");
        byte[] b = CifradorFrasePaso.Cifrar([9, 9, 9], "frase correcta 1");

        a.Should().NotEqual(b);
    }

    [Fact]
    public void Cifrar_SinFrase_Lanza()
    {
        Action accion = () => CifradorFrasePaso.Cifrar([1], " ");

        accion.Should().Throw<ArgumentException>();
    }
}

public sealed class PoliticaRetencionCopiasTests
{
    private static DateTimeOffset F(int anio, int mes, int dia, int hora = 12) => new(anio, mes, dia, hora, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Conservar_SinCopias_DevuelveVacio()
    {
        PoliticaRetencionCopias.Conservar([], 7, 4, 6).Should().BeEmpty();
    }

    [Fact]
    public void Conservar_SiempreConservaLaMasReciente()
    {
        DateTimeOffset[] fechas = [F(2026, 1, 1), F(2026, 6, 1)];

        IReadOnlySet<DateTimeOffset> conservadas = PoliticaRetencionCopias.Conservar(fechas, 0, 0, 0);

        conservadas.Should().BeEquivalentTo([F(2026, 6, 1)]);
    }

    [Fact]
    public void Conservar_DiariasQuedaLaMasRecienteDeCadaDia()
    {
        DateTimeOffset[] fechas = [F(2026, 5, 10, 8), F(2026, 5, 10, 20), F(2026, 5, 9, 9), F(2026, 5, 8, 9)];

        IReadOnlySet<DateTimeOffset> conservadas = PoliticaRetencionCopias.Conservar(fechas, 2, 0, 0);

        conservadas.Should().BeEquivalentTo([F(2026, 5, 10, 20), F(2026, 5, 9, 9)]);
    }

    [Fact]
    public void Conservar_SemanalesYMensuales_AnadenCopiasMasAntiguas()
    {
        List<DateTimeOffset> fechas = [];
        for (int i = 0; i < 90; i++)
        {
            fechas.Add(F(2026, 1, 1).AddDays(i));
        }

        IReadOnlySet<DateTimeOffset> conservadas = PoliticaRetencionCopias.Conservar(fechas, 3, 4, 3);

        conservadas.Count.Should().BeGreaterThan(3).And.BeLessThan(12);
    }

    [Fact]
    public void Conservar_ConValoresNegativos_NoLanza()
    {
        Action accion = () => PoliticaRetencionCopias.Conservar([F(2026, 1, 1)], -1, -1, -1);

        accion.Should().NotThrow();
    }
}

public sealed class SaneadorDiagnosticoTests
{
    private readonly SaneadorDiagnostico _saneador = new(["ValorSecretoConocido99"]);

    [Theory]
    [InlineData("password=hunter2xyzEjemplo", "hunter2xyzEjemplo")]
    [InlineData("Authorization: Bearer abc123def456ghi789", "abc123def456ghi789")]
    [InlineData("conexion https://usuario:claveSecreta@host.local/x", "claveSecreta")]
    [InlineData("{\"token\":\"tok_valor_privado\"}", "tok_valor_privado")]
    [InlineData("usa ra_AbCdEfGh_0123456789abcdefghij0123456789", "0123456789abcdefghij0123456789")]
    [InlineData("clave maestra ValorSecretoConocido99 expuesta", "ValorSecretoConocido99")]
    [InlineData("hash QWxhZGRpbjpvcGVuIHNlc2FtZVF3ZXJ0eTEyMzQ1Njc4OTBhYmNkZWY", "QWxhZGRpbjpvcGVuIHNlc2FtZVF3ZXJ0eTEyMzQ1Njc4OTBhYmNkZWY")]
    public void SanearTexto_ConSecretoSembrado_NoLoConserva(string entrada, string secreto)
    {
        string salida = _saneador.SanearTexto(entrada);

        salida.Should().NotContain(secreto);
    }

    [Theory]
    [InlineData("C:\\Users\\felipe.costales\\AppData\\Roaming\\x.log", "felipe.costales")]
    [InlineData("/home/maria/.config/RadioAficionado", "maria")]
    [InlineData("/Users/pepe/Library/x", "pepe")]
    public void SanearRutas_ConNombreDeUsuario_LoSustituyePorMarcador(string ruta, string usuario)
    {
        string salida = SaneadorDiagnostico.SanearRutas(ruta);

        salida.Should().NotContain(usuario).And.Contain(SaneadorDiagnostico.MarcadorUsuario);
    }

    [Fact]
    public void SanearJson_OcultaCamposSecretosEnCualquierNivel()
    {
        string json = "{\"Estacion\":{\"Indicativo\":\"EA4ABC\",\"PasswordQrz\":\"p4ss-secreta\"},\"Lista\":[{\"ApiKey\":\"k-123-secreta\"}],\"Rig\":{\"Host\":\"localhost\"}}";

        string salida = _saneador.SanearJson(json);

        salida.Should().NotContain("p4ss-secreta").And.NotContain("k-123-secreta").And.Contain("EA4ABC").And.Contain("localhost");
    }

    [Fact]
    public void SanearJson_ConTextoQueNoEsJson_SeSaneaComoTexto()
    {
        string salida = _saneador.SanearJson("password=abc12345Ejemplo {roto");

        salida.Should().NotContain("abc12345Ejemplo");
    }

    [Theory]
    [InlineData("Password", true)]
    [InlineData("ContrasenaWinlink", true)]
    [InlineData("ClaveApi", true)]
    [InlineData("TokenSesion", true)]
    [InlineData("Indicativo", false)]
    [InlineData("Host", false)]
    public void EsCampoSecreto_ClasificaPorNombre(string nombre, bool esperado)
    {
        SaneadorDiagnostico.EsCampoSecreto(nombre).Should().Be(esperado);
    }

    [Fact]
    public void SanearTexto_ConTextoNormal_NoLoAltera()
    {
        string salida = _saneador.SanearTexto("Conectado a rigctld en localhost:4532, banda 20m, modo USB");

        salida.Should().Be("Conectado a rigctld en localhost:4532, banda 20m, modo USB");
    }
}

public sealed class FirmaActualizacionTests
{
    private static ManifiestoActualizacion Manifiesto(string version = "2.0.0", string canal = "estable") =>
        new(version, canal, new DateTimeOffset(2026, 11, 26, 0, 0, 0, TimeSpan.Zero), new Dictionary<string, string> { ["es"] = "Novedades" },
            [new ComponenteActualizacion("Servicio.zip", "win-x64", "Servicio.zip", new string('a', 64), 10)]);

    [Fact]
    public void Verificar_ConFirmaAutentica_DevuelveElManifiesto()
    {
        (string privada, string publica) = FirmadorManifiesto.GenerarPar();
        SobreManifiestoFirmado sobre = FirmadorManifiesto.Firmar(Manifiesto(), privada);

        ResultadoVerificacionManifiesto resultado = new VerificadorFirmaActualizacion(publica).Verificar(sobre);

        resultado.Valido.Should().BeTrue();
        resultado.Manifiesto!.Version.Should().Be("2.0.0");
    }

    [Fact]
    public void Verificar_ConCargaAlterada_Rechaza()
    {
        (string privada, string publica) = FirmadorManifiesto.GenerarPar();
        SobreManifiestoFirmado sobre = FirmadorManifiesto.Firmar(Manifiesto(), privada);
        SobreManifiestoFirmado alterado = sobre with { Carga = sobre.Carga.Replace("2.0.0", "9.9.9", StringComparison.Ordinal) };

        ResultadoVerificacionManifiesto resultado = new VerificadorFirmaActualizacion(publica).Verificar(alterado);

        resultado.Valido.Should().BeFalse();
        resultado.Motivo.Should().Be("firma_invalida");
    }

    [Fact]
    public void Verificar_ConOtraClave_Rechaza()
    {
        (string privada, _) = FirmadorManifiesto.GenerarPar();
        (_, string otraPublica) = FirmadorManifiesto.GenerarPar();
        SobreManifiestoFirmado sobre = FirmadorManifiesto.Firmar(Manifiesto(), privada);

        new VerificadorFirmaActualizacion(otraPublica).Verificar(sobre).Valido.Should().BeFalse();
    }

    [Fact]
    public void Verificar_SinClavePublica_RechazaTodo()
    {
        (string privada, _) = FirmadorManifiesto.GenerarPar();
        SobreManifiestoFirmado sobre = FirmadorManifiesto.Firmar(Manifiesto(), privada);

        new VerificadorFirmaActualizacion(null).Verificar(sobre).Motivo.Should().Be("sin_clave_publica");
    }

    [Theory]
    [InlineData("no es base64 !!")]
    [InlineData("")]
    public void Verificar_ConFirmaBasura_RechazaSinLanzar(string firma)
    {
        (_, string publica) = FirmadorManifiesto.GenerarPar();

        ResultadoVerificacionManifiesto resultado = new VerificadorFirmaActualizacion(publica).Verificar(new SobreManifiestoFirmado("{}", firma));

        resultado.Valido.Should().BeFalse();
    }

    [Fact]
    public void CoincideSuma_ConSumaYTamanoCorrectos_EsVerdadero()
    {
        byte[] datos = [1, 2, 3, 4];
        ComponenteActualizacion c = new("x.zip", "win-x64", "x.zip", ManifiestoActualizacionJson.Sha256Hex(datos), datos.Length);

        VerificadorFirmaActualizacion.CoincideSuma(c, ManifiestoActualizacionJson.Sha256Hex(datos), datos.Length).Should().BeTrue();
    }

    [Fact]
    public void CoincideSuma_ConTamanoDistinto_EsFalso()
    {
        ComponenteActualizacion c = new("x.zip", "win-x64", "x.zip", new string('b', 64), 10);

        VerificadorFirmaActualizacion.CoincideSuma(c, new string('b', 64), 11).Should().BeFalse();
    }

    [Fact]
    public void Firmar_ProduceFirmasValidasDeOtroProcesoEquivalente()
    {
        (string privada, string publica) = FirmadorManifiesto.GenerarPar();
        SobreManifiestoFirmado sobre = FirmadorManifiesto.Firmar(Manifiesto(), privada);
        string json = ManifiestoActualizacionJson.SerializarSobre(sobre);

        SobreManifiestoFirmado? leido = ManifiestoActualizacionJson.LeerSobre(json);

        new VerificadorFirmaActualizacion(publica).Verificar(leido).Valido.Should().BeTrue();
    }
}

public sealed class PermisosYManifiestosTests
{
    [Theory]
    [InlineData("GET", "/api/logbook", "lectura")]
    [InlineData("POST", "/api/logbook/registrar", "escritura-log")]
    [InlineData("DELETE", "/api/logbook/abc", "escritura-log")]
    [InlineData("POST", "/api/ptt/activar", "control")]
    [InlineData("POST", "/api/control-rig/conectar", "control")]
    [InlineData("POST", "/api/configuracion/preferencias", "config")]
    [InlineData("GET", "/api/plataforma/credenciales", "config")]
    [InlineData("GET", "/api/plataforma/exportar", "config")]
    [InlineData("POST", "/api/ruta-nueva-sin-clasificar", "config")]
    public void Requerido_SegunMetodoYRuta(string metodo, string ruta, string esperado)
    {
        PoliticaPermisosApi.Requerido(metodo, ruta).Should().Be(esperado);
    }

    [Theory]
    [InlineData("datos/tema.json", true)]
    [InlineData("tema.json", true)]
    [InlineData("../fuera.json", false)]
    [InlineData("a/../../b", false)]
    [InlineData("/etc/passwd", false)]
    [InlineData("C:\\Windows\\x", false)]
    [InlineData("", false)]
    public void EsRutaRelativaSegura_Clasifica(string ruta, bool esperado)
    {
        ManifiestoExtension.EsRutaRelativaSegura(ruta).Should().Be(esperado);
    }

    private static ManifiestoExtension Valido() =>
        new("mi-extension", "Mi extension", "1.0.0", "datos", "Descripcion", [PermisosLocales.Lectura], [new ContribucionExtension("tema", "tema.json")], null);

    [Fact]
    public void Validar_ConManifiestoCorrecto_NoDaErrores()
    {
        Valido().Validar().Should().BeEmpty();
    }

    [Fact]
    public void Validar_ConDatosInvalidos_ListaCadaMotivo()
    {
        ManifiestoExtension m = Valido() with { Id = "MAL ID", Version = "x", Tipo = "otro", Permisos = ["root"] };

        IReadOnlyList<ErrorManifiesto> errores = m.Validar();

        errores.Select(e => e.Codigo).Should().Contain(["id_invalido", "version_invalida", "tipo_invalido", "permiso_desconocido:root"]);
    }

    [Fact]
    public void Validar_ProcesoSinComandoOConRutaInsegura_Falla()
    {
        ManifiestoExtension m = Valido() with { Tipo = "proceso", Contribuciones = null, Comando = "../malo.exe" };

        m.Validar().Select(e => e.Codigo).Should().Contain("comando_invalido");
    }

    [Fact]
    public void FirmaWebhook_Verificar_AceptaLaFirmaPropiaYRechazaCuerpoAlterado()
    {
        DateTimeOffset ahora = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
        long marca = ahora.ToUnixTimeSeconds();
        string firma = FirmaWebhook.Firmar("secreto", marca, "{\"a\":1}");

        FirmaWebhook.Verificar("secreto", marca, "{\"a\":1}", firma, ahora, TimeSpan.FromMinutes(5)).Should().BeTrue();
        FirmaWebhook.Verificar("secreto", marca, "{\"a\":2}", firma, ahora, TimeSpan.FromMinutes(5)).Should().BeFalse();
    }

    [Fact]
    public void FirmaWebhook_Verificar_RechazaMarcaAntigua()
    {
        DateTimeOffset ahora = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);
        long marca = ahora.AddHours(-2).ToUnixTimeSeconds();
        string firma = FirmaWebhook.Firmar("secreto", marca, "x");

        FirmaWebhook.Verificar("secreto", marca, "x", firma, ahora, TimeSpan.FromMinutes(5)).Should().BeFalse();
    }

    [Fact]
    public void Existe_SoloAceptaPermisosConocidos()
    {
        PermisosLocales.Existe("lectura").Should().BeTrue();
        PermisosLocales.Existe("superusuario").Should().BeFalse();
        PermisosLocales.Existe(null).Should().BeFalse();
    }

    [Fact]
    public void ManifiestoPaquete_IdaYVuelta_ConservaLosCampos()
    {
        ManifiestoPaquete m = new(1, "1.2.3", DateTimeOffset.UtcNow, [new AreaPaquete("configuracion", [new FicheroPaquete("configuracion.json", "abc", 3)])], false);

        ManifiestoPaquete? leido = ManifiestoPaquete.DesdeJson(m.ALJson());

        leido!.Areas.Single().Ficheros.Single().Ruta.Should().Be("configuracion.json");
        ManifiestoPaquete.DesdeJson("{basura").Should().BeNull();
        _ = SHA256.HashData([1]);
    }
}
