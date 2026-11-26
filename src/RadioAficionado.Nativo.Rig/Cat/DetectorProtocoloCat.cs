namespace RadioAficionado.Nativo.Rig.Cat;

/// <summary>
/// Envia un comando al radio y lee una respuesta del tamano indicado (abstrae el puerto serie para poder probar la deteccion).
/// </summary>
/// <param name="comando">Bytes del comando.</param>
/// <param name="tamanoRespuesta">Bytes esperados en la respuesta.</param>
/// <param name="ct">Token de cancelacion.</param>
/// <returns>Bytes recibidos.</returns>
public delegate Task<byte[]> EnviarYLeerCat(byte[] comando, int tamanoRespuesta, CancellationToken ct);

/// <summary>
/// Detecta el protocolo CAT de un radio probando Yaesu, Kenwood e Icom (IC-7300) por ese orden.
/// </summary>
/// <remarks>
/// <para>Extraido de <see cref="ClienteCatSerial"/> sin cambiar su logica, para poder caracterizarlo con pruebas (Fase 0 del PRP de control de radio).</para>
/// <para>Limitaciones conocidas (se mantienen): solo prueba la direccion CI-V 0x94 de Icom; Yaesu se prueba antes que Kenwood y
/// ambos usan la orden <c>FA;</c>, asi que un Kenwood o Elecraft puede detectarse como Yaesu si la respuesta cabe en el parseo de Yaesu.</para>
/// </remarks>
public static class DetectorProtocoloCat
{
    /// <summary>
    /// Prueba cada protocolo en orden y devuelve el primero cuya respuesta de frecuencia sea valida.
    /// </summary>
    /// <param name="enviarYLeer">Funcion que envia un comando y lee la respuesta.</param>
    /// <param name="ct">Token de cancelacion.</param>
    /// <returns>El protocolo detectado, o null si ninguno respondio.</returns>
    public static async Task<IProtocoloCat?> DetectarAsync(EnviarYLeerCat enviarYLeer, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(enviarYLeer);

        IProtocoloCat[] protocolosAProbar = new IProtocoloCat[]
        {
            new ProtocoloYaesu(),
            new ProtocoloKenwood(),
            new ProtocoloIcom(0x94) // IC-7300 como direccion por defecto
        };

        foreach (IProtocoloCat protocolo in protocolosAProbar)
        {
            try
            {
                byte[] comando = protocolo.ComandoLeerFrecuencia();
                byte[] respuesta = await enviarYLeer(comando, protocolo.TamanoRespuestaFrecuencia, ct).ConfigureAwait(false);
                long frecuencia = protocolo.ParsearFrecuencia(respuesta);

                if (frecuencia > 0)
                {
                    return protocolo;
                }
            }
            catch (TimeoutException)
            {
                // Este protocolo no respondio, probar el siguiente.
            }
            catch (InvalidOperationException)
            {
                // Respuesta invalida para este protocolo, probar el siguiente.
            }
        }

        return null;
    }
}
