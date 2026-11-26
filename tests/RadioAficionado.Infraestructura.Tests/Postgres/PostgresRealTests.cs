using System.Diagnostics;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using RadioAficionado.Dominio.Confirmaciones;
using RadioAficionado.Dominio.Entidades;
using RadioAficionado.Dominio.Interfaces;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Infraestructura.Persistencia;
using RadioAficionado.Infraestructura.Postgres;
using Xunit.Abstractions;

namespace RadioAficionado.Infraestructura.Tests.Postgres;

/// <summary>
/// Hecho que solo se ejecuta con una base de datos PostgreSQL real de PRUEBAS: la cadena de conexion va en la variable de entorno
/// <c>RADIOAFICIONADO_PG_PRUEBAS</c>. Sin ella se SALTA (no falla) y aparece como no ejecutada. Nunca apuntar a una base de datos con datos reales:
/// las pruebas crean un esquema temporal propio y lo borran al terminar.
/// </summary>
public sealed class FactPostgresAttribute : FactAttribute
{
    /// <summary>Nombre de la variable de entorno con la cadena de conexion de pruebas.</summary>
    public const string Variable = "RADIOAFICIONADO_PG_PRUEBAS";

    /// <summary>Crea el atributo y marca la prueba como saltada si no hay base de datos de pruebas.</summary>
    public FactPostgresAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
        {
            Skip = $"Sin PostgreSQL de pruebas: defina {Variable} para ejecutarla (se salta sin fallar).";
        }
    }
}

/// <summary>
/// Pruebas contra PostgreSQL real (PRP saneamiento-tecnico, Fase 7): nomenclatura, tipos de fecha, restricciones y rendimiento.
/// En integracion continua las ejecuta el servicio <c>postgres</c> de <c>ci.yml</c>. Localmente se saltan sin base de datos.
/// </summary>
[Trait("Category", "Postgres")]
public sealed class PostgresRealTests : IAsyncLifetime
{
    private readonly ITestOutputHelper _salida;
    private readonly string _esquema = "pruebas_" + Guid.NewGuid().ToString("N")[..12];
    private string _cadena = string.Empty;

    public PostgresRealTests(ITestOutputHelper salida)
    {
        _salida = salida;
    }

    public async Task InitializeAsync()
    {
        string? baseCadena = Environment.GetEnvironmentVariable(FactPostgresAttribute.Variable);
        if (string.IsNullOrWhiteSpace(baseCadena))
        {
            return;
        }

        await using NpgsqlConnection conexion = new(baseCadena);
        await conexion.OpenAsync();
        await using NpgsqlCommand crear = new($"CREATE SCHEMA {_esquema}", conexion);
        await crear.ExecuteNonQueryAsync();
        _cadena = new NpgsqlConnectionStringBuilder(baseCadena) { SearchPath = _esquema }.ConnectionString;

        await using ContextoRadioAficionado contexto = NuevoContexto();
        await contexto.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        string? baseCadena = Environment.GetEnvironmentVariable(FactPostgresAttribute.Variable);
        if (string.IsNullOrWhiteSpace(baseCadena))
        {
            return;
        }

        await using NpgsqlConnection conexion = new(baseCadena);
        await conexion.OpenAsync();
        await using NpgsqlCommand borrar = new($"DROP SCHEMA IF EXISTS {_esquema} CASCADE", conexion);
        await borrar.ExecuteNonQueryAsync();
    }

    private ContextoRadioAficionado NuevoContexto()
    {
        DbContextOptionsBuilder<ContextoRadioAficionado> opciones = new();
        ConfiguracionPostgres.ConfigurarOpciones(opciones, _cadena);
        return new ContextoRadioAficionado(opciones.Options);
    }

    private async Task<string?> EscalarAsync(string sql)
    {
        await using NpgsqlConnection conexion = new(_cadena);
        await conexion.OpenAsync();
        await using NpgsqlCommand comando = new(sql, conexion);
        object? valor = await comando.ExecuteScalarAsync();
        return valor?.ToString();
    }

    [FactPostgres]
    public async Task Esquema_UsaNombresEnMinusculasConGuionesBajosYFechasTimestamptz()
    {
        // Arrange & Act
        string? tipo = await EscalarAsync(
            $"SELECT data_type FROM information_schema.columns WHERE table_schema = '{_esquema}' AND table_name = 'qsos' AND column_name = 'fecha_hora_inicio'");
        string? tablas = await EscalarAsync(
            $"SELECT string_agg(table_name, ',' ORDER BY table_name) FROM information_schema.tables WHERE table_schema = '{_esquema}'");

        // Assert
        tipo.Should().Be("timestamp with time zone");
        tablas.Should().Contain("qsos").And.Contain("activaciones").And.Contain("registros_confirmacion");
        tablas.Should().NotMatchRegex("[A-Z]", "todas las tablas en minusculas (ADR-008)");
    }

    [FactPostgres]
    public async Task Fechas_IdaYVuelta_ConservanElInstanteAunqueEntreConDesfase()
    {
        // Arrange
        DateTimeOffset conDesfase = new(2026, 6, 1, 14, 30, 15, TimeSpan.FromHours(2));
        Qso qso = Qso.Crear(new Indicativo("EA4ABC"), new Indicativo("W1AW"), conDesfase, Frecuencia.DesdeMHz(14.074), ModoOperacion.FT8, "59");
        await using (ContextoRadioAficionado escritura = NuevoContexto())
        {
            escritura.Qsos.Add(qso);
            await escritura.SaveChangesAsync();
        }

        // Act
        await using ContextoRadioAficionado lectura = NuevoContexto();
        Qso leido = await lectura.Qsos.AsNoTracking().SingleAsync(q => q.Id == qso.Id);

        // Assert
        leido.FechaHoraInicio.Should().Be(conDesfase);
        leido.FechaHoraInicio.Offset.Should().Be(TimeSpan.Zero);
    }

    [FactPostgres]
    public async Task Restricciones_ElServicioDeConfirmacionDesconocidoSeRechazaEnLaBaseDeDatos()
    {
        // Arrange
        Qso qso = Qso.Crear(new Indicativo("EA4ABC"), new Indicativo("W1AW"), DateTimeOffset.UtcNow, Frecuencia.DesdeMHz(14.074), ModoOperacion.FT8, "59");
        await using ContextoRadioAficionado contexto = NuevoContexto();
        contexto.Qsos.Add(qso);
        await contexto.SaveChangesAsync();

        // Act
        Func<Task> insertar = async () => await EscalarAsync(
            $"INSERT INTO registros_confirmacion (id, qso_id, servicio, estado) VALUES (gen_random_uuid(), '{qso.Id}', 'ServicioInventado', 'SinEnviar')");

        // Assert
        (await insertar.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be("23514", "violacion de CHECK");
    }

    [FactPostgres]
    public async Task Rendimiento_ConsultaDeUnMesSobreCienMilContactos_TardaMenosDe100msP95()
    {
        // Arrange: 100 000 contactos repartidos en 5 anos, insertados en la base de datos (generate_series)
        await EscalarAsync($@"
            INSERT INTO qsos (id, indicativo_propio, indicativo_contacto, fecha_hora_inicio, frecuencia, modo, senal_enviada, senal_recibida, fecha_creacion, sincronizado)
            SELECT gen_random_uuid(), 'EA4ABC', 'W' || (g % 9) || 'AB' || chr(65 + (g % 26)),
                   TIMESTAMPTZ '2021-01-01' + (g * interval '26 minutes'), 14074000, 'FT8', '59', '59', now(), false
              FROM generate_series(1, 100000) g");
        await EscalarAsync("ANALYZE qsos");
        await using ContextoRadioAficionado contexto = NuevoContexto();
        DateTimeOffset desde = new(2023, 3, 1, 0, 0, 0, TimeSpan.Zero);
        DateTimeOffset hasta = desde.AddMonths(1);
        List<double> milisegundos = new();

        // Act
        for (int i = 0; i < 30; i++)
        {
            Stopwatch reloj = Stopwatch.StartNew();
            int cuenta = await contexto.Qsos.AsNoTracking().CountAsync(q => q.FechaHoraInicio >= desde && q.FechaHoraInicio < hasta);
            reloj.Stop();
            cuenta.Should().BeGreaterThan(0);
            if (i > 0)
            {
                milisegundos.Add(reloj.Elapsed.TotalMilliseconds); // la primera ejecucion calienta la conexion
            }
        }

        milisegundos.Sort();
        double p95 = milisegundos[(int)Math.Ceiling(milisegundos.Count * 0.95) - 1];
        string plan = await EscalarAsync(
            "EXPLAIN SELECT count(*) FROM qsos WHERE fecha_hora_inicio >= '2023-03-01' AND fecha_hora_inicio < '2023-04-01'") ?? string.Empty;
        _salida.WriteLine($"P95 = {p95:F1} ms. Primera linea del plan: {plan}");

        // Assert
        p95.Should().BeLessThan(100.0);
    }
}
