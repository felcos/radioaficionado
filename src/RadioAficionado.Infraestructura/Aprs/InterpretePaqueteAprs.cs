using RadioAficionado.Dominio.Aprs;
using RadioAficionado.Dominio.Packet;

namespace RadioAficionado.Infraestructura.Aprs;

/// <summary>
/// Interprete de paquetes APRS completos: une la lectura de posicion normal y comprimida (<see cref="ParserAprs"/>) con Mic-E, meteorologia,
/// estado, telemetria, mensajes y confirmaciones, objetos y elementos (<see cref="InterpreteAprs"/>). Nunca lanza por datos invalidos:
/// un formato desconocido devuelve una interpretacion vacia y el texto crudo se conserva en el paquete.
/// </summary>
public sealed class InterpretePaqueteAprs : IInterpretePaqueteAprs
{
    /// <inheritdoc />
    public InterpretacionAprs Interpretar(PaqueteAprs paquete)
    {
        ArgumentNullException.ThrowIfNull(paquete);
        string contenido = paquete.Contenido ?? string.Empty;
        if (contenido.Length == 0)
        {
            return InterpretacionAprs.Vacia;
        }

        try
        {
            if (InterpreteAprs.EsMicE(paquete.Destino, contenido))
            {
                PosicionAprs? micE = InterpreteAprs.DecodificarMicE(paquete.Destino, contenido);
                return micE is null
                    ? InterpretacionAprs.Vacia with { PosicionInvalida = true }
                    : InterpretacionAprs.Vacia with { Posicion = micE, EsMicE = true };
            }

            switch (contenido[0])
            {
                case '!' or '=' or '/' or '@':
                {
                    PosicionAprs? posicion = ParserAprs.ParsearPosicion(contenido);
                    MeteorologiaAprs? meteo = posicion is { Simbolo: '_' } ? InterpreteAprs.ParsearMeteorologia(contenido) : null;
                    return InterpretacionAprs.Vacia with { Posicion = posicion, PosicionInvalida = posicion is null, Meteorologia = meteo };
                }

                case '_':
                    return InterpretacionAprs.Vacia with { Meteorologia = InterpreteAprs.ParsearMeteorologia(contenido) };
                case ':':
                    return InterpretacionAprs.Vacia with { Mensaje = InterpreteAprs.ParsearMensaje(contenido) };
                case ';':
                {
                    ObjetoAprs? objeto = ParserAprs.ParsearObjeto(contenido);
                    // La posicion de un objeto no es la de la estacion que lo emite: solo se rellena Objeto.
                    return InterpretacionAprs.Vacia with { Objeto = objeto };
                }

                case ')':
                    return InterpretarElemento(contenido);
                case '>':
                    return InterpretacionAprs.Vacia with { Estado = InterpreteAprs.ParsearEstado(contenido) };
                case 'T' when contenido.StartsWith("T#", StringComparison.Ordinal):
                    return InterpretacionAprs.Vacia with { Telemetria = InterpreteAprs.ParsearTelemetria(contenido) };
                default:
                    return InterpretacionAprs.Vacia;
            }
        }
        catch (Exception excepcion) when (excepcion is ArgumentException or FormatException or OverflowException or IndexOutOfRangeException)
        {
            return InterpretacionAprs.Vacia with { PosicionInvalida = true };
        }
    }

    /// <summary>Elemento: <c>)NOMBRE!posicion</c> (vivo) o <c>)NOMBRE_posicion</c> (eliminado), con el nombre de 3 a 9 caracteres.</summary>
    private static InterpretacionAprs InterpretarElemento(string contenido)
    {
        int fin = -1;
        for (int i = 4; i <= Math.Min(10, contenido.Length - 1); i++)
        {
            if (contenido[i] is '!' or '_')
            {
                fin = i;
                break;
            }
        }

        if (fin < 0)
        {
            return InterpretacionAprs.Vacia;
        }

        string nombre = contenido[1..fin];
        bool vivo = contenido[fin] == '!';
        PosicionAprs? posicion = ParserAprs.ParsearPosicion("!" + contenido[(fin + 1)..]);
        if (posicion is null)
        {
            return InterpretacionAprs.Vacia;
        }

        ObjetoAprs objeto = new(nombre.Trim(), posicion.Coordenadas, vivo, posicion.Comentario);
        return InterpretacionAprs.Vacia with { Objeto = objeto };
    }
}
