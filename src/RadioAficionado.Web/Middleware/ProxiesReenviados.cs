using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace RadioAficionado.Web.Middleware;

/// <summary>
/// Configuracion de <c>UseForwardedHeaders</c> (M4 de la auditoria 2026-11-26): la Web va detras de nginx, asi que sin esto todos los usuarios
/// comparten la IP 127.0.0.1. Solo se confia en <c>X-Forwarded-For</c> si la peticion llega de un proxy conocido: por defecto solo loopback; se
/// amplia con <c>Proxy:Confiables</c> (lista de IP o rangos CIDR; imprescindible si nginx corre en otro contenedor o equipo: sin ello todos los
/// usuarios comparten la IP del proxy en los limitadores y en el filtro del panel). Una peticion directa de un tercero no puede falsear su IP.
/// </summary>
public static class ProxiesReenviados
{
    /// <summary>Seccion de configuracion con la lista de IP de proxies de confianza.</summary>
    public const string Seccion = "Proxy:Confiables";

    /// <summary>Aplica las opciones: solo <c>X-For</c>, un salto, proxies conocidos = loopback + los configurados.</summary>
    /// <param name="opciones">Opciones a rellenar.</param>
    /// <param name="configuracion">Configuracion de la aplicacion.</param>
    public static void Configurar(ForwardedHeadersOptions opciones, IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        ArgumentNullException.ThrowIfNull(configuracion);
        // M3 (auditoria 2026-11-27): tambien X-Forwarded-Proto, o con TLS terminado en nginx la Web cree que va por HTTP (enlaces http, HSTS ausente).
        opciones.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        opciones.ForwardLimit = 1;
        opciones.KnownProxies.Clear();
        opciones.KnownIPNetworks.Clear();
        opciones.KnownProxies.Add(IPAddress.Loopback);
        opciones.KnownProxies.Add(IPAddress.IPv6Loopback);
        foreach (string texto in configuracion.GetSection(Seccion).Get<string[]>() ?? [])
        {
            if (string.IsNullOrWhiteSpace(texto))
            {
                continue;
            }

            string limpio = texto.Trim();

            // L6 (revision 2026-11-27): acepta tambien un rango CIDR (por ejemplo la red de Docker, 172.17.0.0/16) para el proxy en otro contenedor.
            if (limpio.Contains('/', StringComparison.Ordinal) && System.Net.IPNetwork.TryParse(limpio, out System.Net.IPNetwork red))
            {
                opciones.KnownIPNetworks.Add(red);
            }
            else if (IPAddress.TryParse(limpio, out IPAddress? ip))
            {
                opciones.KnownProxies.Add(ip);
            }
        }
    }
}
