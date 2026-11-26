namespace RadioAficionado.Compartido.Contratos;

/// <summary>El invitado quiere unirse al receptor compartido del propietario (la web solo enruta: valida el Servicio de casa).</summary>
/// <param name="IdConexion">Conexion del invitado en la web.</param>
/// <param name="Token">Token de invitacion (la web no lo guarda ni lo registra).</param>
/// <param name="BajaTasa">Modo de baja tasa de datos.</param>
public sealed record UnirseSdrDto(string IdConexion, string Token, bool BajaTasa);

/// <summary>Comando de un invitado sobre su propio receptor virtual.</summary>
/// <param name="IdConexion">Conexion del invitado.</param>
/// <param name="IdSesion">Sesion asignada por el Servicio.</param>
/// <param name="Comando">Nombre del comando.</param>
/// <param name="Numero">Valor numerico.</param>
/// <param name="Texto">Valor de texto.</param>
/// <param name="Activo">Valor booleano.</param>
public sealed record ComandoSdrDto(string IdConexion, string IdSesion, string Comando, double? Numero, string? Texto, bool? Activo);

/// <summary>Resultado de una union o de un comando, para el invitado.</summary>
/// <param name="IdConexion">Conexion del invitado.</param>
/// <param name="IdSesion">Sesion (null si no se unio).</param>
/// <param name="Codigo">Codigo equivalente a HTTP (200, 401, 403, 409, 429, 503).</param>
/// <param name="Mensaje">Mensaje sin datos sensibles.</param>
/// <param name="Aviso">Aviso no fatal.</param>
public sealed record ResultadoSdrDto(string IdConexion, string? IdSesion, int Codigo, string Mensaje, string? Aviso);

/// <summary>Linea de espectro ya filtrada a las bandas del invitado.</summary>
/// <param name="IdConexion">Conexion destino.</param>
/// <param name="Magnitudes">Magnitudes en dB mapeadas a bytes (0 a 255 entre -120 y 0 dB).</param>
/// <param name="ResolucionHz">Resolucion por bin.</param>
/// <param name="FrecuenciaMinHz">Frecuencia del primer bin.</param>
public sealed record EspectroSdrDto(string IdConexion, byte[] Magnitudes, double ResolucionHz, long FrecuenciaMinHz);

/// <summary>Audio del receptor virtual de un invitado para el respaldo por el relay (G.711 mu-law a 8 kHz: 64 kbit/s).</summary>
/// <param name="IdConexion">Conexion destino.</param>
/// <param name="Datos">Muestras codificadas.</param>
/// <param name="TasaHz">Tasa de muestreo.</param>
/// <param name="Codec">Codec (<c>pcmu</c>).</param>
public sealed record AudioSdrDto(string IdConexion, byte[] Datos, int TasaHz, string Codec);

/// <summary>Una sesion de invitado se cerro.</summary>
/// <param name="IdConexion">Conexion del invitado.</param>
/// <param name="Motivo">Motivo mostrable.</param>
public sealed record SesionCerradaSdrDto(string IdConexion, string Motivo);
