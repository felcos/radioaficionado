using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using RadioAficionado.Compartido.Plataforma;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.Plataforma;
using RadioAficionado.Infraestructura.Backup;
using RadioAficionado.Infraestructura.Plataforma;

namespace RadioAficionado.Infraestructura.Tests.Plataforma;

public sealed class ServicioBackupRestauracionTests : PlataformaBase
{
    private string Copias => Path.Combine(Raiz, "backups");

    private ServicioBackup Servicio(IRegistroAuditoriaConfig? auditoria = null) =>
        new(Datos, Copias, NullLogger<ServicioBackup>.Instance, null, auditoria);

    [Fact]
    public async Task CrearBackup_EscribeManifiestoConSumasYSePuedeVerificar()
    {
        Escribir("configuracion.json", "{\"a\":1}");
        ServicioBackup s = Servicio();

        ResultadoBackup r = await s.CrearBackupAsync();
        ResultadoVerificacionCopia v = await s.VerificarAsync(r.RutaArchivo);

        File.Exists(Path.Combine(r.RutaArchivo, ServicioBackup.NombreManifiestoCopia)).Should().BeTrue();
        v.Integra.Should().BeTrue();
        v.ConManifiesto.Should().BeTrue();
        v.Ficheros.Should().Be(1);
    }

    [Fact]
    public async Task Verificar_TrasAlterarUnFicheroDeLaCopia_DetectaElProblema()
    {
        Escribir("configuracion.json", "{\"a\":1}");
        ServicioBackup s = Servicio();
        ResultadoBackup r = await s.CrearBackupAsync();
        File.WriteAllText(Path.Combine(r.RutaArchivo, "configuracion.json"), "{\"a\":2}");

        ResultadoVerificacionCopia v = await s.VerificarAsync(r.RutaArchivo);

        v.Integra.Should().BeFalse();
        v.Problemas.Should().Contain("distinto:configuracion.json");
    }

    [Fact]
    public async Task Verificar_ConRutaFueraDeLaCarpetaDeCopias_NoLaAcepta()
    {
        ServicioBackup s = Servicio();

        ResultadoVerificacionCopia v = await s.VerificarAsync(Datos);

        v.Integra.Should().BeFalse();
        v.Problemas.Should().Contain("copia_no_encontrada");
    }

    [Fact]
    public async Task Restaurar_Total_CreaAntesUnaCopiaDelEstadoActual()
    {
        Escribir("configuracion.json", "{\"version\":\"vieja\"}");
        ServicioBackup s = Servicio();
        ResultadoBackup copia = await s.CrearBackupAsync();
        Escribir("configuracion.json", "{\"version\":\"nueva\"}");

        ResultadoRestauracion r = await s.RestaurarAsync(copia.RutaArchivo, null, false);

        r.Exito.Should().BeTrue();
        File.ReadAllText(Path.Combine(Datos, "configuracion.json")).Should().Contain("vieja");
        r.CopiaPrevia.Should().NotBeNull();
        File.ReadAllText(Path.Combine(r.CopiaPrevia!, "configuracion.json")).Should().Contain("nueva");
    }

    [Fact]
    public async Task Restaurar_Parcial_NoCambiaElResto()
    {
        Escribir("configuracion.json", "{\"v\":1}");
        Escribir("otra.db", "datos-viejos");
        ServicioBackup s = Servicio();
        ResultadoBackup copia = await s.CrearBackupAsync();
        Escribir("configuracion.json", "{\"v\":2}");
        Escribir("otra.db", "datos-nuevos");

        ResultadoRestauracion r = await s.RestaurarAsync(copia.RutaArchivo, ["configuracion.json"], false);

        r.Exito.Should().BeTrue();
        File.ReadAllText(Path.Combine(Datos, "otra.db")).Should().Be("datos-nuevos");
    }

    [Fact]
    public async Task Restaurar_BaseDeDatosSinConfirmar_SeRechaza()
    {
        Escribir("otra.db", "datos");
        ServicioBackup s = Servicio();
        ResultadoBackup copia = await s.CrearBackupAsync();

        ResultadoRestauracion r = await s.RestaurarAsync(copia.RutaArchivo, ["otra.db"], false);

        r.Exito.Should().BeFalse();
        r.Mensaje.Should().Be("base_datos_requiere_confirmacion");
    }

    [Theory]
    [InlineData("../secreto.json")]
    [InlineData("sub/dir.json")]
    public async Task Restaurar_ConNombreDeFicheroQueEscapaDeLaCopia_SeRechaza(string nombre)
    {
        Escribir("configuracion.json", "{}");
        ServicioBackup s = Servicio();
        ResultadoBackup copia = await s.CrearBackupAsync();

        ResultadoRestauracion r = await s.RestaurarAsync(copia.RutaArchivo, [nombre], false);

        r.Exito.Should().BeFalse();
    }

    [Fact]
    public async Task Restaurar_CopiaDanada_NoRestauraNada()
    {
        Escribir("configuracion.json", "{\"v\":1}");
        ServicioBackup s = Servicio();
        ResultadoBackup copia = await s.CrearBackupAsync();
        File.WriteAllText(Path.Combine(copia.RutaArchivo, "configuracion.json"), "corrupto");
        Escribir("configuracion.json", "{\"v\":2}");

        ResultadoRestauracion r = await s.RestaurarAsync(copia.RutaArchivo, null, false);

        r.Exito.Should().BeFalse();
        r.Mensaje.Should().Be("copia_danada");
        File.ReadAllText(Path.Combine(Datos, "configuracion.json")).Should().Contain("\"v\":2");
    }

    [Fact]
    public async Task Restaurar_AnotaElCambioEnElRegistro()
    {
        Escribir("configuracion.json", "{\"v\":1}");
        RegistroAuditoriaConfig auditoria = new(Datos);
        ServicioBackup s = Servicio(auditoria);
        ResultadoBackup copia = await s.CrearBackupAsync();

        await s.RestaurarAsync(copia.RutaArchivo, null, false);

        (await auditoria.UltimasAsync(5)).Should().Contain(e => e.Tipo == "restauracion");
    }

    [Fact]
    public async Task AplicarRetencion_BorraLasQueNoCumplenYConservaLaMasReciente()
    {
        Directory.CreateDirectory(Copias);
        foreach (string nombre in new[] { "backup_20260101_100000", "backup_20260102_100000", "backup_20260103_100000", "backup_20260103_180000" })
        {
            Directory.CreateDirectory(Path.Combine(Copias, nombre));
            File.WriteAllText(Path.Combine(Copias, nombre, "x.json"), "{}");
        }

        int borradas = await Servicio().AplicarRetencionAsync(2, 0, 0);

        borradas.Should().Be(2);
        Directory.GetDirectories(Copias).Select(Path.GetFileName).Should().BeEquivalentTo("backup_20260103_180000", "backup_20260102_100000");
    }

    [Fact]
    public async Task ListarCopias_DevuelveLaMasRecientePrimeraYIndicaManifiesto()
    {
        Escribir("configuracion.json", "{}");
        ServicioBackup s = Servicio();
        await s.CrearBackupAsync();
        Directory.CreateDirectory(Path.Combine(Copias, "backup_20200101_000000"));
        File.WriteAllText(Path.Combine(Copias, "backup_20200101_000000", "vieja.json"), "{}");

        IReadOnlyList<InfoCopia> lista = s.ListarCopias();

        lista.Should().HaveCount(2);
        lista[0].TieneManifiesto.Should().BeTrue();
        lista[1].TieneManifiesto.Should().BeFalse();
    }
}

public sealed class PlanificadorBackupsTests : PlataformaBase
{
    private DateTimeOffset _ahora = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private (PlanificadorBackups Plan, ServicioBackup Backup, ServicioAjustesPlataforma Ajustes) Crear()
    {
        ServicioBackup backup = new(Datos, Path.Combine(Raiz, "backups"), NullLogger<ServicioBackup>.Instance);
        ServicioAjustesPlataforma ajustes = new(Datos);
        PlanificadorBackups plan = new(backup, ajustes, Datos, NullLogger<PlanificadorBackups>.Instance, () => _ahora);
        return (plan, backup, ajustes);
    }

    [Theory]
    [InlineData(25, 24, true)]
    [InlineData(24, 24, true)]
    [InlineData(23, 24, false)]
    [InlineData(1, 1, true)]
    public void DebeCrear_SegunLaFrecuencia(int horasDesdeLaUltima, int frecuencia, bool esperado)
    {
        DateTimeOffset ahora = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

        PlanificadorBackups.DebeCrear(ahora.AddHours(-horasDesdeLaUltima), ahora, frecuencia).Should().Be(esperado);
    }

    [Fact]
    public void DebeCrear_SinCopiasPrevias_EsVerdadero()
    {
        PlanificadorBackups.DebeCrear(null, DateTimeOffset.UtcNow, 24).Should().BeTrue();
    }

    [Fact]
    public async Task Ejecutar_CuandoToca_CreaYVerificaLaCopia()
    {
        Escribir("configuracion.json", "{}");
        (PlanificadorBackups plan, ServicioBackup backup, _) = Crear();

        ResultadoPlanificador r = await plan.EjecutarSiProcedeAsync();

        r.Codigo.Should().Be("creada");
        backup.ListarCopias().Should().HaveCount(1);
    }

    [Fact]
    public async Task Ejecutar_ConUnaCopiaReciente_NoHaceNada()
    {
        Escribir("configuracion.json", "{}");
        (PlanificadorBackups plan, ServicioBackup backup, _) = Crear();
        await backup.CrearBackupAsync();
        _ = backup.ListarCopias();
        _ahora = DateTimeOffset.UtcNow;

        ResultadoPlanificador r = await plan.EjecutarSiProcedeAsync();

        r.Codigo.Should().Be("no_toca");
    }

    [Fact]
    public async Task Ejecutar_Desactivado_NoCreaNada()
    {
        Escribir("configuracion.json", "{}");
        (PlanificadorBackups plan, ServicioBackup backup, ServicioAjustesPlataforma ajustes) = Crear();
        ajustes.Guardar(AjustesPlataforma.PorDefecto with { Copias = new AjustesCopias(Automatica: false) });

        ResultadoPlanificador r = await plan.EjecutarSiProcedeAsync();

        r.Codigo.Should().Be("desactivado");
        backup.ListarCopias().Should().BeEmpty();
    }

    [Fact]
    public async Task Ejecutar_ConOtroProcesoCopiando_NoDuplicaLaCopia()
    {
        Escribir("configuracion.json", "{}");
        (PlanificadorBackups plan, ServicioBackup backup, _) = Crear();
        using FileStream bloqueo = new(Path.Combine(Datos, "copias.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        ResultadoPlanificador r = await plan.EjecutarSiProcedeAsync();

        r.Codigo.Should().Be("ocupado");
        backup.ListarCopias().Should().BeEmpty();
    }

    [Fact]
    public async Task Ejecutar_SiLaCopiaNuevaFalla_ConservaLasAnterioresYNoAplicaRetencion()
    {
        // Sin ficheros que copiar CrearBackupAsync devuelve fallo: la copia anterior debe seguir intacta.
        string copias = Path.Combine(Raiz, "backups");
        Directory.CreateDirectory(Path.Combine(copias, "backup_20200101_000000"));
        File.WriteAllText(Path.Combine(copias, "backup_20200101_000000", "x.json"), "{}");
        (PlanificadorBackups plan, ServicioBackup backup, ServicioAjustesPlataforma ajustes) = Crear();
        ajustes.Guardar(AjustesPlataforma.PorDefecto with { Copias = new AjustesCopias(Diarias: 0, Semanales: 0, Mensuales: 0) });

        ResultadoPlanificador r = await plan.EjecutarSiProcedeAsync();

        r.Codigo.Should().Be("fallo");
        backup.ListarCopias().Should().ContainSingle(c => c.Nombre == "backup_20200101_000000");
    }
}

public sealed class CarpetaDatosTests : PlataformaBase
{
    [Fact]
    public void Resolver_SinNada_UsaLaPredeterminada()
    {
        UbicacionDatos u = ResolutorCarpetaDatos.Resolver(Datos, Raiz, valorEntorno: "");

        u.Origen.Should().Be("predeterminada");
        u.Carpeta.Should().Be(Datos);
    }

    [Fact]
    public void Resolver_ConMarcaPortable_UsaLaCarpetaDatosJuntoAlEjecutable()
    {
        string exe = Path.Combine(Raiz, "app");
        Directory.CreateDirectory(exe);
        File.WriteAllText(Path.Combine(exe, ResolutorCarpetaDatos.NombreMarcaPortable), string.Empty);

        UbicacionDatos u = ResolutorCarpetaDatos.Resolver(Datos, exe, valorEntorno: "");

        u.Origen.Should().Be("portable");
        u.Carpeta.Should().Be(Path.Combine(exe, "datos"));
    }

    [Fact]
    public void Resolver_ConPuntero_UsaLaUnidadElegida()
    {
        string externa = Path.Combine(Raiz, "externa");
        Directory.CreateDirectory(externa);
        ResolutorCarpetaDatos.GuardarPuntero(Datos, externa);

        UbicacionDatos u = ResolutorCarpetaDatos.Resolver(Datos, null, valorEntorno: "");

        u.Origen.Should().Be("puntero");
        u.Carpeta.Should().Be(externa);
        u.Disponible.Should().BeTrue();
    }

    [Fact]
    public void Resolver_ConUnidadExternaDesconectada_AvisaDeQueNoEstaDisponible()
    {
        ResolutorCarpetaDatos.GuardarPuntero(Datos, Path.Combine(Raiz, "no-existe", "ni-el-padre", "datos"));

        UbicacionDatos u = ResolutorCarpetaDatos.Resolver(Datos, null, valorEntorno: "");

        u.Disponible.Should().BeFalse();
    }

    [Fact]
    public void Resolver_ElEntornoGanaAlPunteroYAlPortable()
    {
        ResolutorCarpetaDatos.GuardarPuntero(Datos, Path.Combine(Raiz, "otra"));

        UbicacionDatos u = ResolutorCarpetaDatos.Resolver(Datos, null, valorEntorno: Raiz);

        u.Origen.Should().Be("entorno");
    }

    [Fact]
    public void QuitarPuntero_VuelveALaPredeterminada()
    {
        ResolutorCarpetaDatos.GuardarPuntero(Datos, Path.Combine(Raiz, "otra"));

        ResolutorCarpetaDatos.QuitarPuntero(Datos).Should().BeTrue();

        ResolutorCarpetaDatos.Resolver(Datos, null, valorEntorno: "").Origen.Should().Be("predeterminada");
    }

    [Fact]
    public void Bloqueo_ElSegundoEquipoVeElAvisoYNoEscribe()
    {
        string compartida = Path.Combine(Raiz, "compartida");

        using BloqueoCarpetaDatos? primero = BloqueoCarpetaDatos.Intentar(compartida, out string? ocupadoPrimero);
        BloqueoCarpetaDatos? segundo = BloqueoCarpetaDatos.Intentar(compartida, out string? ocupadoPor);

        primero.Should().NotBeNull();
        ocupadoPrimero.Should().BeNull();
        segundo.Should().BeNull();
        ocupadoPor.Should().Contain("equipo");
    }

    [Fact]
    public void Bloqueo_TrasLiberarse_OtroPuedeTomarlo()
    {
        string compartida = Path.Combine(Raiz, "compartida2");
        BloqueoCarpetaDatos? primero = BloqueoCarpetaDatos.Intentar(compartida, out _);
        primero!.Dispose();

        using BloqueoCarpetaDatos? segundo = BloqueoCarpetaDatos.Intentar(compartida, out _);

        segundo.Should().NotBeNull();
    }
}

public sealed class AlmacenCredencialesLocalesTests : PlataformaBase
{
    private DateTimeOffset _ahora = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private AlmacenCredencialesLocales Crear() => new(Datos, () => _ahora);

    [Fact]
    public async Task Validar_ConCredencialCreadaYPermiso_EsValida()
    {
        AlmacenCredencialesLocales a = Crear();
        CredencialCreada c = await a.CrearAsync("Script", [PermisosLocales.Lectura, PermisosLocales.EscrituraLog]);

        a.Validar(c.Valor, PermisosLocales.Lectura).Should().Be(EstadoCredencial.Valida);
        a.Validar("Bearer " + c.Valor, PermisosLocales.EscrituraLog).Should().Be(EstadoCredencial.Valida);
    }

    [Fact]
    public async Task Validar_SinElPermiso_EsSinPermiso()
    {
        AlmacenCredencialesLocales a = Crear();
        CredencialCreada c = await a.CrearAsync("Solo lectura", [PermisosLocales.Lectura]);

        a.Validar(c.Valor, PermisosLocales.Control).Should().Be(EstadoCredencial.SinPermiso);
        a.Validar(c.Valor, PermisosLocales.EscrituraLog).Should().Be(EstadoCredencial.SinPermiso);
    }

    [Theory]
    [InlineData(null, EstadoCredencial.NoPresentada)]
    [InlineData("", EstadoCredencial.NoPresentada)]
    [InlineData("cualquier-cosa", EstadoCredencial.Invalida)]
    [InlineData("ra_abcdefgh_noexiste0123456789abcdef", EstadoCredencial.Invalida)]
    public void Validar_ConValoresInvalidos(string? valor, EstadoCredencial esperado)
    {
        Crear().Validar(valor, PermisosLocales.Lectura).Should().Be(esperado);
    }

    [Fact]
    public async Task Revocar_DejaDeFuncionarAlInstante()
    {
        AlmacenCredencialesLocales a = Crear();
        CredencialCreada c = await a.CrearAsync("Temporal", [PermisosLocales.Lectura]);
        a.Validar(c.Valor, PermisosLocales.Lectura).Should().Be(EstadoCredencial.Valida);

        bool revocada = await a.RevocarAsync(c.Credencial.Id);

        revocada.Should().BeTrue();
        a.Validar(c.Valor, PermisosLocales.Lectura).Should().Be(EstadoCredencial.Invalida);
    }

    [Fact]
    public async Task Revocar_DesdeOtroProcesoSeVeEnMenosDe5Segundos()
    {
        AlmacenCredencialesLocales servicio = Crear();
        CredencialCreada c = await servicio.CrearAsync("Compartida", [PermisosLocales.Lectura]);
        servicio.Validar(c.Valor, PermisosLocales.Lectura).Should().Be(EstadoCredencial.Valida);
        AlmacenCredencialesLocales otro = new(Datos, () => _ahora);

        await otro.RevocarAsync(c.Credencial.Id);
        _ahora = _ahora.AddSeconds(3);

        servicio.Validar(c.Valor, PermisosLocales.Lectura).Should().Be(EstadoCredencial.Invalida);
    }

    [Fact]
    public async Task Crear_NoGuardaElValorEnElFichero()
    {
        AlmacenCredencialesLocales a = Crear();

        CredencialCreada c = await a.CrearAsync("Privada", [PermisosLocales.Config]);

        string fichero = File.ReadAllText(Path.Combine(Datos, AlmacenCredencialesLocales.NombreFichero));
        fichero.Should().NotContain(c.Valor).And.NotContain(c.Valor[(AlmacenCredencialesLocales.PrefijoValor.Length + 9)..]);
        fichero.Should().Contain(c.Credencial.Prefijo);
    }

    [Fact]
    public async Task Crear_ConPermisoDesconocido_Lanza()
    {
        Func<Task> accion = () => Crear().CrearAsync("Mala", ["superusuario"]);

        await accion.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Crear_SinPermisos_ConcedeSoloLectura()
    {
        CredencialCreada c = await Crear().CrearAsync("Vacia", []);

        c.Credencial.Permisos.Should().Equal(PermisosLocales.Lectura);
    }

    [Fact]
    public async Task Validar_PersisteEntreInstancias()
    {
        CredencialCreada c = await Crear().CrearAsync("Persistente", [PermisosLocales.Lectura]);

        new AlmacenCredencialesLocales(Datos, () => _ahora).Validar(c.Valor, PermisosLocales.Lectura).Should().Be(EstadoCredencial.Valida);
    }

    [Fact]
    public async Task RevocarDePropietario_RevocaTodasLasSuyas()
    {
        AlmacenCredencialesLocales a = Crear();
        CredencialCreada uno = await a.CrearAsync("e1", [PermisosLocales.Lectura], "extension:x");
        CredencialCreada dos = await a.CrearAsync("e2", [PermisosLocales.Lectura], "extension:x");
        CredencialCreada ajena = await a.CrearAsync("otra", [PermisosLocales.Lectura], "extension:y");

        int n = await a.RevocarDePropietarioAsync("extension:x");

        n.Should().Be(2);
        a.Validar(uno.Valor, PermisosLocales.Lectura).Should().Be(EstadoCredencial.Invalida);
        a.Validar(dos.Valor, PermisosLocales.Lectura).Should().Be(EstadoCredencial.Invalida);
        a.Validar(ajena.Valor, PermisosLocales.Lectura).Should().Be(EstadoCredencial.Valida);
    }

    [Fact]
    public async Task Validar_AnotaElUltimoUso()
    {
        AlmacenCredencialesLocales a = Crear();
        CredencialCreada c = await a.CrearAsync("Uso", [PermisosLocales.Lectura]);

        a.Validar(c.Valor, PermisosLocales.Lectura);

        (await a.ListarAsync()).Single().UltimoUso.Should().Be(_ahora);
    }
}
