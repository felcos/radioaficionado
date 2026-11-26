using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using RadioAficionado.Dominio.Correo;

namespace RadioAficionado.Infraestructura.Correo.Persistencia;

/// <summary>
/// Repositorio del buzon de correo de radio sobre <see cref="ContextoCorreoRadio"/> (solo SQLite). Cifra cuerpo y adjuntos con <see cref="CifradorBuzon"/>,
/// no duplica mensajes con el mismo identificador de Winlink y lista sin tocar los blobs (5000 mensajes en menos de 1 s).
/// </summary>
public sealed class RepositorioCorreo : IRepositorioCorreo
{
    private const string FormatoFecha = "O";

    private readonly IDbContextFactory<ContextoCorreoRadio> _fabrica;
    private readonly CifradorBuzon _cifrador;

    /// <summary>Crea el repositorio.</summary>
    /// <param name="fabrica">Fabrica de contextos.</param>
    /// <param name="cifrador">Cifrador del buzon.</param>
    public RepositorioCorreo(IDbContextFactory<ContextoCorreoRadio> fabrica, CifradorBuzon cifrador)
    {
        _fabrica = fabrica ?? throw new ArgumentNullException(nameof(fabrica));
        _cifrador = cifrador ?? throw new ArgumentNullException(nameof(cifrador));
    }

    /// <inheritdoc />
    public async Task<bool> GuardarAsync(MensajeCorreo mensaje, bool cifrar, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        await using ContextoCorreoRadio contexto = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);

        if (!string.IsNullOrWhiteSpace(mensaje.Mid))
        {
            bool duplicado = await contexto.MensajesCorreo
                .AnyAsync(m => m.Mid == mensaje.Mid && m.Id != mensaje.Id, ct).ConfigureAwait(false);
            if (duplicado)
            {
                return false;
            }
        }

        FilaMensajeCorreo? fila = await contexto.MensajesCorreo
            .Include(m => m.Adjuntos)
            .FirstOrDefaultAsync(m => m.Id == mensaje.Id, ct).ConfigureAwait(false);
        bool nueva = fila is null;
        if (fila is null)
        {
            fila = new FilaMensajeCorreo { Id = mensaje.Id };
            contexto.MensajesCorreo.Add(fila);
        }
        else
        {
            contexto.AdjuntosCorreo.RemoveRange(fila.Adjuntos);
            fila.Adjuntos.Clear();
        }

        fila.Mid = string.IsNullOrWhiteSpace(mensaje.Mid) ? null : mensaje.Mid;
        fila.Carpeta = mensaje.Carpeta.ToString();
        fila.Estado = mensaje.Estado.ToString();
        fila.Origen = mensaje.Origen ?? string.Empty;
        fila.Destinos = string.Join(';', mensaje.Destinos);
        fila.Copia = mensaje.Copia.Count == 0 ? null : string.Join(';', mensaje.Copia);
        fila.Asunto = mensaje.Asunto ?? string.Empty;
        fila.Cuerpo = _cifrador.ProtegerCuerpo(Encoding.UTF8.GetBytes(mensaje.Cuerpo ?? string.Empty), cifrar);
        fila.Cifrado = cifrar;
        fila.Leido = mensaje.Leido;
        fila.Tamano = mensaje.Tamano;
        fila.NumAdjuntos = mensaje.Adjuntos.Count;
        fila.Fecha = mensaje.Fecha.UtcDateTime.ToString(FormatoFecha, CultureInfo.InvariantCulture);
        fila.SesionId = mensaje.SesionId;
        fila.Motivo = mensaje.Motivo;
        fila.OrigenModulo = mensaje.OrigenModulo;

        foreach (AdjuntoCorreo adjunto in mensaje.Adjuntos)
        {
            fila.Adjuntos.Add(new FilaAdjuntoCorreo
            {
                Id = adjunto.Id == Guid.Empty ? Guid.NewGuid() : adjunto.Id,
                MensajeId = fila.Id,
                Nombre = adjunto.Nombre,
                Tamano = adjunto.Tamano,
                Contenido = _cifrador.ProtegerAdjunto(adjunto.Contenido, cifrar),
                Huella = Convert.ToHexString(SHA256.HashData(adjunto.Contenido))
            });
        }

        try
        {
            await contexto.SaveChangesAsync(ct).ConfigureAwait(false);
        }
        catch (DbUpdateException) when (nueva && !string.IsNullOrWhiteSpace(mensaje.Mid))
        {
            // Carrera con otra insercion del mismo identificador: el indice unico lo impide, no se duplica.
            return false;
        }

        mensaje.Cifrado = cifrar;
        return true;
    }

    /// <inheritdoc />
    public async Task<MensajeCorreo?> ObtenerAsync(Guid id, CancellationToken ct = default)
    {
        await using ContextoCorreoRadio contexto = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        FilaMensajeCorreo? fila = await contexto.MensajesCorreo.AsNoTracking()
            .Include(m => m.Adjuntos)
            .FirstOrDefaultAsync(m => m.Id == id, ct).ConfigureAwait(false);
        return fila is null ? null : Convertir(fila);
    }

    /// <inheritdoc />
    public async Task<bool> ExisteMidAsync(string mid, CancellationToken ct = default)
    {
        await using ContextoCorreoRadio contexto = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await contexto.MensajesCorreo.AsNoTracking().AnyAsync(m => m.Mid == mid, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ResumenMensajeCorreo>> ListarAsync(CarpetaCorreo carpeta, int saltar, int tomar, CancellationToken ct = default)
    {
        string nombre = carpeta.ToString();
        await using ContextoCorreoRadio contexto = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        List<ResumenFila> filas = await contexto.MensajesCorreo.AsNoTracking()
            .Where(m => m.Carpeta == nombre)
            .OrderByDescending(m => m.Fecha)
            .Skip(Math.Max(0, saltar))
            .Take(Math.Clamp(tomar, 1, 5000))
            .Select(m => new ResumenFila(m.Id, m.Mid, m.Carpeta, m.Estado, m.Origen, m.Destinos, m.Asunto, m.Leido, m.Tamano, m.Fecha, m.Motivo, m.NumAdjuntos))
            .ToListAsync(ct).ConfigureAwait(false);
        return filas.Select(ConvertirResumen).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<CarpetaCorreo, (int Total, int NoLeidos)>> ContarAsync(CancellationToken ct = default)
    {
        await using ContextoCorreoRadio contexto = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        List<GrupoCarpeta> grupos = await contexto.MensajesCorreo.AsNoTracking()
            .GroupBy(m => m.Carpeta)
            .Select(g => new GrupoCarpeta(g.Key, g.Count(), g.Count(m => !m.Leido)))
            .ToListAsync(ct).ConfigureAwait(false);

        Dictionary<CarpetaCorreo, (int Total, int NoLeidos)> resultado = Enum.GetValues<CarpetaCorreo>().ToDictionary(c => c, _ => (0, 0));
        foreach (GrupoCarpeta grupo in grupos)
        {
            if (Enum.TryParse(grupo.Carpeta, out CarpetaCorreo carpeta))
            {
                resultado[carpeta] = (grupo.Total, grupo.NoLeidos);
            }
        }

        return resultado;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ResumenMensajeCorreo>> BuscarAsync(CriterioBusquedaCorreo criterio, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(criterio);
        await using ContextoCorreoRadio contexto = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        int limite = Math.Clamp(criterio.Limite, 1, 5000);

        IQueryable<FilaMensajeCorreo> consulta = contexto.MensajesCorreo.AsNoTracking();
        if (criterio.Carpeta is CarpetaCorreo carpeta)
        {
            string nombre = carpeta.ToString();
            consulta = consulta.Where(m => m.Carpeta == nombre);
        }
        else
        {
            string papelera = CarpetaCorreo.Papelera.ToString();
            consulta = consulta.Where(m => m.Carpeta != papelera);
        }

        if (criterio.Desde is DateTimeOffset desde)
        {
            string texto = desde.UtcDateTime.ToString(FormatoFecha, CultureInfo.InvariantCulture);
            consulta = consulta.Where(m => string.Compare(m.Fecha, texto) >= 0);
        }

        if (criterio.Hasta is DateTimeOffset hasta)
        {
            string texto = hasta.UtcDateTime.ToString(FormatoFecha, CultureInfo.InvariantCulture);
            consulta = consulta.Where(m => string.Compare(m.Fecha, texto) <= 0);
        }

        string buscado = (criterio.Texto ?? string.Empty).Trim();
        if (buscado.Length == 0)
        {
            return (await Proyectar(consulta.OrderByDescending(m => m.Fecha).Take(limite), ct).ConfigureAwait(false)).ToList();
        }

        string patron = "%" + buscado.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
        IQueryable<FilaMensajeCorreo> porMetadatos = consulta.Where(m =>
            EF.Functions.Like(m.Origen, patron, "\\")
            || EF.Functions.Like(m.Destinos, patron, "\\")
            || EF.Functions.Like(m.Asunto, patron, "\\"));
        List<ResumenMensajeCorreo> resultado = (await Proyectar(porMetadatos.OrderByDescending(m => m.Fecha).Take(limite), ct).ConfigureAwait(false)).ToList();

        if (criterio.BuscarEnCuerpo)
        {
            HashSet<Guid> ya = resultado.Select(r => r.Id).ToHashSet();
            List<CuerpoFila> candidatos = await consulta.Where(m => !m.Cifrado).OrderByDescending(m => m.Fecha)
                .Select(m => new CuerpoFila(m.Id, m.Cuerpo)).ToListAsync(ct).ConfigureAwait(false);
            List<Guid> coincidencias = candidatos
                .Where(c => !ya.Contains(c.Id) && Encoding.UTF8.GetString(c.Cuerpo).Contains(buscado, StringComparison.OrdinalIgnoreCase))
                .Select(c => c.Id).ToList();
            if (coincidencias.Count > 0)
            {
                IReadOnlyList<ResumenMensajeCorreo> extra = await Proyectar(
                    contexto.MensajesCorreo.AsNoTracking().Where(m => coincidencias.Contains(m.Id)), ct).ConfigureAwait(false);
                resultado.AddRange(extra);
            }

            resultado = resultado.OrderByDescending(r => r.Fecha).Take(limite).ToList();
        }

        return resultado;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<MensajeCorreo>> ObtenerColaAsync(CancellationToken ct = default)
    {
        string enCola = EstadoMensajeCorreo.EnCola.ToString();
        await using ContextoCorreoRadio contexto = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        List<FilaMensajeCorreo> filas = await contexto.MensajesCorreo.AsNoTracking()
            .Include(m => m.Adjuntos)
            .Where(m => m.Estado == enCola)
            .OrderBy(m => m.Fecha)
            .ToListAsync(ct).ConfigureAwait(false);
        return filas.Select(Convertir).ToList();
    }

    /// <inheritdoc />
    public async Task<int> RestablecerEnviandoAsync(CancellationToken ct = default)
    {
        string enviando = EstadoMensajeCorreo.Enviando.ToString();
        string enCola = EstadoMensajeCorreo.EnCola.ToString();
        await using ContextoCorreoRadio contexto = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        return await contexto.MensajesCorreo.Where(m => m.Estado == enviando)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Estado, enCola), ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> MoverAsync(Guid id, CarpetaCorreo carpeta, EstadoMensajeCorreo? estado = null, string? motivo = null, Guid? sesionId = null, CancellationToken ct = default)
    {
        await using ContextoCorreoRadio contexto = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        FilaMensajeCorreo? fila = await contexto.MensajesCorreo.FirstOrDefaultAsync(m => m.Id == id, ct).ConfigureAwait(false);
        if (fila is null)
        {
            return false;
        }

        fila.Carpeta = carpeta.ToString();
        if (estado is EstadoMensajeCorreo nuevo)
        {
            fila.Estado = nuevo.ToString();
            fila.Motivo = motivo;
        }

        if (sesionId is Guid sesion)
        {
            fila.SesionId = sesion;
        }

        await contexto.SaveChangesAsync(ct).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc />
    public async Task<bool> MarcarLeidoAsync(Guid id, bool leido, CancellationToken ct = default)
    {
        await using ContextoCorreoRadio contexto = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        int filas = await contexto.MensajesCorreo.Where(m => m.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.Leido, leido), ct).ConfigureAwait(false);
        return filas > 0;
    }

    /// <inheritdoc />
    public async Task<bool> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        await using ContextoCorreoRadio contexto = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        FilaMensajeCorreo? fila = await contexto.MensajesCorreo.FirstOrDefaultAsync(m => m.Id == id, ct).ConfigureAwait(false);
        if (fila is null)
        {
            return false;
        }

        contexto.MensajesCorreo.Remove(fila);
        await contexto.SaveChangesAsync(ct).ConfigureAwait(false);
        return true;
    }

    /// <inheritdoc />
    public async Task<int> VaciarPapeleraAsync(CancellationToken ct = default)
    {
        string papelera = CarpetaCorreo.Papelera.ToString();
        await using ContextoCorreoRadio contexto = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        List<FilaMensajeCorreo> filas = await contexto.MensajesCorreo.Where(m => m.Carpeta == papelera).ToListAsync(ct).ConfigureAwait(false);
        contexto.MensajesCorreo.RemoveRange(filas);
        await contexto.SaveChangesAsync(ct).ConfigureAwait(false);
        return filas.Count;
    }

    /// <inheritdoc />
    public async Task GuardarSesionAsync(SesionCorreo sesion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        await using ContextoCorreoRadio contexto = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        FilaSesionCorreo? fila = await contexto.SesionesCorreo.FirstOrDefaultAsync(s => s.Id == sesion.Id, ct).ConfigureAwait(false);
        if (fila is null)
        {
            fila = new FilaSesionCorreo { Id = sesion.Id };
            contexto.SesionesCorreo.Add(fila);
        }

        fila.Inicio = sesion.Inicio.UtcDateTime.ToString(FormatoFecha, CultureInfo.InvariantCulture);
        fila.Fin = sesion.Fin?.UtcDateTime.ToString(FormatoFecha, CultureInfo.InvariantCulture);
        fila.Transporte = sesion.Transporte.ToString();
        fila.Destino = sesion.Destino;
        fila.Resultado = sesion.Resultado.ToString();
        fila.Enviados = sesion.Enviados;
        fila.Recibidos = sesion.Recibidos;
        fila.BytesEnviados = sesion.BytesEnviados;
        fila.BytesRecibidos = sesion.BytesRecibidos;
        fila.Resumen = sesion.Resumen;
        fila.Causa = sesion.Causa;
        await contexto.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SesionCorreo>> ListarSesionesAsync(int tomar, CancellationToken ct = default)
    {
        await using ContextoCorreoRadio contexto = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        List<FilaSesionCorreo> filas = await contexto.SesionesCorreo.AsNoTracking()
            .OrderByDescending(s => s.Inicio).Take(Math.Clamp(tomar, 1, 1000)).ToListAsync(ct).ConfigureAwait(false);
        return filas.Select(f => new SesionCorreo
        {
            Id = f.Id,
            Inicio = Fecha(f.Inicio),
            Fin = f.Fin is null ? null : Fecha(f.Fin),
            Transporte = Enum.Parse<TransporteCorreo>(f.Transporte),
            Destino = f.Destino,
            Resultado = Enum.Parse<ResultadoSesionCorreo>(f.Resultado),
            Enviados = f.Enviados,
            Recibidos = f.Recibidos,
            BytesEnviados = f.BytesEnviados,
            BytesRecibidos = f.BytesRecibidos,
            Resumen = f.Resumen,
            Causa = f.Causa
        }).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PlantillaCorreo>> ListarPlantillasAsync(bool incluirOcultas, CancellationToken ct = default)
    {
        await using ContextoCorreoRadio contexto = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        List<FilaPlantillaCorreo> filas = await contexto.PlantillasCorreo.AsNoTracking()
            .Where(p => incluirOcultas || !p.Oculta).OrderBy(p => p.Categoria).ThenBy(p => p.Nombre).ToListAsync(ct).ConfigureAwait(false);
        return filas.Select(f => new PlantillaCorreo
        {
            Id = f.Id,
            Nombre = f.Nombre,
            Categoria = f.Categoria,
            Asunto = f.Asunto,
            Cuerpo = f.Cuerpo,
            DeFabrica = f.DeFabrica,
            Oculta = f.Oculta
        }).ToList();
    }

    /// <inheritdoc />
    public async Task GuardarPlantillaAsync(PlantillaCorreo plantilla, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(plantilla);
        await using ContextoCorreoRadio contexto = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        FilaPlantillaCorreo? fila = await contexto.PlantillasCorreo.FirstOrDefaultAsync(p => p.Id == plantilla.Id, ct).ConfigureAwait(false);
        if (fila is null)
        {
            fila = new FilaPlantillaCorreo { Id = plantilla.Id };
            contexto.PlantillasCorreo.Add(fila);
        }

        fila.Nombre = plantilla.Nombre;
        fila.Categoria = plantilla.Categoria;
        fila.Asunto = plantilla.Asunto;
        fila.Cuerpo = plantilla.Cuerpo;
        fila.DeFabrica = plantilla.DeFabrica;
        fila.Oculta = plantilla.Oculta;
        await contexto.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> EliminarPlantillaAsync(Guid id, CancellationToken ct = default)
    {
        await using ContextoCorreoRadio contexto = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        int filas = await contexto.PlantillasCorreo.Where(p => p.Id == id && !p.DeFabrica).ExecuteDeleteAsync(ct).ConfigureAwait(false);
        return filas > 0;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ContactoCorreo>> ListarContactosAsync(CancellationToken ct = default)
    {
        await using ContextoCorreoRadio contexto = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        List<FilaContactoCorreo> filas = await contexto.ContactosCorreo.AsNoTracking().OrderBy(c => c.Nombre).ToListAsync(ct).ConfigureAwait(false);
        return filas.Select(f => new ContactoCorreo { Id = f.Id, Nombre = f.Nombre, Direccion = f.Direccion }).ToList();
    }

    /// <inheritdoc />
    public async Task GuardarContactoAsync(ContactoCorreo contacto, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(contacto);
        await using ContextoCorreoRadio contexto = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        string direccion = contacto.Direccion.Trim().ToUpperInvariant();
        FilaContactoCorreo? fila = await contexto.ContactosCorreo
            .FirstOrDefaultAsync(c => c.Id == contacto.Id || c.Direccion == direccion, ct).ConfigureAwait(false);
        if (fila is null)
        {
            fila = new FilaContactoCorreo { Id = contacto.Id };
            contexto.ContactosCorreo.Add(fila);
        }

        fila.Nombre = contacto.Nombre.Trim();
        fila.Direccion = direccion;
        await contexto.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<bool> EliminarContactoAsync(Guid id, CancellationToken ct = default)
    {
        await using ContextoCorreoRadio contexto = await _fabrica.CreateDbContextAsync(ct).ConfigureAwait(false);
        int filas = await contexto.ContactosCorreo.Where(c => c.Id == id).ExecuteDeleteAsync(ct).ConfigureAwait(false);
        return filas > 0;
    }

    private static async Task<IReadOnlyList<ResumenMensajeCorreo>> Proyectar(IQueryable<FilaMensajeCorreo> consulta, CancellationToken ct)
    {
        List<ResumenFila> filas = await consulta
            .Select(m => new ResumenFila(m.Id, m.Mid, m.Carpeta, m.Estado, m.Origen, m.Destinos, m.Asunto, m.Leido, m.Tamano, m.Fecha, m.Motivo, m.NumAdjuntos))
            .ToListAsync(ct).ConfigureAwait(false);
        return filas.Select(ConvertirResumen).ToList();
    }

    private static ResumenMensajeCorreo ConvertirResumen(ResumenFila f) => new(
        f.Id,
        f.Mid,
        Enum.Parse<CarpetaCorreo>(f.Carpeta),
        Enum.Parse<EstadoMensajeCorreo>(f.Estado),
        f.Origen,
        f.Destinos,
        f.Asunto,
        f.Leido,
        f.Tamano,
        Fecha(f.Fecha),
        f.Motivo,
        f.NumAdjuntos > 0);

    private MensajeCorreo Convertir(FilaMensajeCorreo fila)
    {
        MensajeCorreo mensaje = new()
        {
            Id = fila.Id,
            Mid = fila.Mid,
            Carpeta = Enum.Parse<CarpetaCorreo>(fila.Carpeta),
            Estado = Enum.Parse<EstadoMensajeCorreo>(fila.Estado),
            Origen = fila.Origen,
            Destinos = Separar(fila.Destinos),
            Copia = Separar(fila.Copia),
            Asunto = fila.Asunto,
            Leido = fila.Leido,
            Fecha = Fecha(fila.Fecha),
            SesionId = fila.SesionId,
            Motivo = fila.Motivo,
            OrigenModulo = fila.OrigenModulo,
            Cifrado = fila.Cifrado
        };

        byte[]? cuerpo = _cifrador.RecuperarCuerpo(fila.Cuerpo, fila.Cifrado);
        if (cuerpo is null)
        {
            mensaje.ContenidoIlegible = true;
        }
        else
        {
            mensaje.Cuerpo = Encoding.UTF8.GetString(cuerpo);
        }

        foreach (FilaAdjuntoCorreo adjunto in fila.Adjuntos)
        {
            byte[]? contenido = _cifrador.RecuperarAdjunto(adjunto.Contenido, fila.Cifrado);
            if (contenido is null)
            {
                mensaje.ContenidoIlegible = true;
                continue;
            }

            mensaje.Adjuntos.Add(new AdjuntoCorreo { Id = adjunto.Id, Nombre = adjunto.Nombre, Contenido = contenido });
        }

        return mensaje;
    }

    private static List<string> Separar(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? [] : texto.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private static DateTimeOffset Fecha(string texto) =>
        DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset f) ? f : DateTimeOffset.MinValue;

    private sealed record GrupoCarpeta(string Carpeta, int Total, int NoLeidos);

    private sealed record CuerpoFila(Guid Id, byte[] Cuerpo);

    private sealed record ResumenFila(Guid Id, string? Mid, string Carpeta, string Estado, string Origen, string Destinos, string Asunto, bool Leido, int Tamano, string Fecha, string? Motivo, int NumAdjuntos);
}
