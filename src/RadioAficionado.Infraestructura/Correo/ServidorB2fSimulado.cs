using RadioAficionado.Dominio.Correo;

namespace RadioAficionado.Infraestructura.Correo;

/// <summary>
/// Servidor de Winlink simulado, en proceso y sin red (nada sale a Internet ni a la radio), para pruebas y demostraciones sin cuenta ni enlace.
/// </summary>
/// <remarks>
/// <para>Guarda los mensajes pendientes de descarga y los aceptados en la subida, y permite simular los fallos de una sesion real: contrasena rechazada,
/// corte tras N mensajes, falta de conexion y re-entrega de lo ya enviado (para probar que no hay duplicados). Los mensajes se serializan con el codec B2F,
/// de modo que cada prueba de sesion ejerce tambien el formato.</para>
/// </remarks>
public sealed class ServidorB2fSimulado
{
    private readonly object _cerrojo = new();
    private readonly ICodecMensajeB2f _codec;
    private readonly List<byte[]> _pendientesDescarga = [];
    private readonly List<byte[]> _historicoEntregado = [];
    private readonly Dictionary<string, byte[]> _aceptados = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Crea el servidor.</summary>
    /// <param name="codec">Codec de mensajes.</param>
    public ServidorB2fSimulado(ICodecMensajeB2f codec)
    {
        _codec = codec ?? throw new ArgumentNullException(nameof(codec));
    }

    /// <summary>Contrasena que el servidor acepta; nulo acepta cualquiera.</summary>
    public string? ContrasenaEsperada { get; set; }

    /// <summary>Si es true, la sesion falla como si no hubiera conexion.</summary>
    public bool SinConexion { get; set; }

    /// <summary>Si no es nulo, la sesion se corta tras aceptar ese numero de mensajes de subida.</summary>
    public int? CortarTrasSubir { get; set; }

    /// <summary>Si es true, en cada sesion se vuelven a ofrecer todos los mensajes ya descargados (prueba de duplicados).</summary>
    public bool ReentregarTodo { get; set; }

    /// <summary>Mensajes aceptados en la subida, por identificador.</summary>
    public IReadOnlyCollection<string> Aceptados
    {
        get
        {
            lock (_cerrojo)
            {
                return _aceptados.Keys.ToList();
            }
        }
    }

    /// <summary>Anade un mensaje para que el usuario lo descargue en su proxima sesion.</summary>
    /// <param name="mensaje">Mensaje con identificador.</param>
    public void Publicar(MensajeCorreo mensaje)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        byte[] bytes = _codec.Escribir(mensaje);
        lock (_cerrojo)
        {
            _pendientesDescarga.Add(bytes);
        }
    }

    /// <summary>Abre una sesion: comprueba conexion y credenciales.</summary>
    /// <param name="contrasena">Contrasena enviada por el cliente.</param>
    /// <returns>Causa (<c>ninguna</c> si va bien).</returns>
    public string Autenticar(string? contrasena)
    {
        if (SinConexion)
        {
            return CausasCorreo.SinConexion;
        }

        if (ContrasenaEsperada is not null && !string.Equals(ContrasenaEsperada, contrasena, StringComparison.Ordinal))
        {
            return CausasCorreo.CredencialesRechazadas;
        }

        return ResultadoPasarela.SinFallo;
    }

    /// <summary>Acepta un mensaje de subida; si el identificador ya se aceptó antes, lo confirma sin guardarlo otra vez.</summary>
    /// <param name="datos">Mensaje serializado.</param>
    /// <returns>Identificador aceptado.</returns>
    public string Aceptar(byte[] datos)
    {
        MensajeCorreo mensaje = _codec.Leer(datos);
        lock (_cerrojo)
        {
            _aceptados.TryAdd(mensaje.Mid!, datos);
        }

        return mensaje.Mid!;
    }

    /// <summary>Entrega los mensajes pendientes de descarga.</summary>
    /// <returns>Mensajes serializados.</returns>
    public IReadOnlyList<byte[]> EntregarPendientes()
    {
        lock (_cerrojo)
        {
            List<byte[]> entrega = ReentregarTodo ? _historicoEntregado.Concat(_pendientesDescarga).ToList() : _pendientesDescarga.ToList();
            _historicoEntregado.AddRange(_pendientesDescarga);
            _pendientesDescarga.Clear();
            return entrega;
        }
    }
}

/// <summary>Pasarela que habla con <see cref="ServidorB2fSimulado"/> (modo de demostracion y pruebas de sesion).</summary>
public sealed class PasarelaSimulada : IPasarelaCorreo
{
    private readonly ServidorB2fSimulado _servidor;
    private readonly ICodecMensajeB2f _codec;

    /// <summary>Crea la pasarela.</summary>
    /// <param name="servidor">Servidor simulado.</param>
    /// <param name="codec">Codec.</param>
    public PasarelaSimulada(ServidorB2fSimulado servidor, ICodecMensajeB2f codec)
    {
        _servidor = servidor ?? throw new ArgumentNullException(nameof(servidor));
        _codec = codec ?? throw new ArgumentNullException(nameof(codec));
    }

    /// <inheritdoc />
    public string Nombre => "Simulador";

    /// <inheritdoc />
    public Task<(string Causa, string Detalle)> ProbarAsync(CancellationToken ct)
    {
        return Task.FromResult((ResultadoPasarela.SinFallo, "Servidor simulado local (no sale nada a Internet ni a la radio)."));
    }

    /// <inheritdoc />
    public Task<ResultadoPasarela> EjecutarSesionAsync(SolicitudSesionPasarela solicitud, IProgress<string>? progreso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(solicitud);
        string causa = _servidor.Autenticar(solicitud.Contrasena);
        if (causa != ResultadoPasarela.SinFallo)
        {
            return Task.FromResult(new ResultadoPasarela(causa, [], [], 0, 0, "El simulador rechazo la sesion."));
        }

        List<string> entregados = [];
        long enviados = 0;
        string causaFinal = ResultadoPasarela.SinFallo;
        foreach (MensajeCorreo mensaje in solicitud.Salida)
        {
            ct.ThrowIfCancellationRequested();
            if (_servidor.CortarTrasSubir is int limite && entregados.Count >= limite)
            {
                causaFinal = CausasCorreo.SinConexion;
                break;
            }

            byte[] datos = _codec.Escribir(mensaje);
            entregados.Add(_servidor.Aceptar(datos));
            enviados += datos.Length;
            progreso?.Report("Enviado " + mensaje.Mid);
        }

        List<MensajeCorreo> recibidos = [];
        long bytesRecibidos = 0;
        if (causaFinal == ResultadoPasarela.SinFallo)
        {
            foreach (byte[] datos in _servidor.EntregarPendientes())
            {
                recibidos.Add(_codec.Leer(datos));
                bytesRecibidos += datos.Length;
            }
        }

        return Task.FromResult(new ResultadoPasarela(causaFinal, entregados, recibidos, enviados, bytesRecibidos, causaFinal == ResultadoPasarela.SinFallo ? null : "Sesion cortada por el simulador."));
    }
}
