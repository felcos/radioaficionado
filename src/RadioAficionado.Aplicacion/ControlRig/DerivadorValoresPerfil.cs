using RadioAficionado.Dominio.ControlRig;

namespace RadioAficionado.Aplicacion.ControlRig;

/// <summary>
/// Propone los valores de comunicacion de un perfil a partir de las capacidades del modelo (volcado de <c>rigctl -m N -u</c>).
/// </summary>
/// <remarks>
/// Regla (ADR-009 propuesto): baudios = el mayor del rango anunciado que este en la lista blanca; bits de datos, paridad, bits de parada y
/// control de flujo = los anunciados; metodo de PTT = CAT si el modelo sabe activarlo y, si no, la linea RTS en puertos serie.
/// El split nunca se activa solo. Las excepciones por modelo se documentan en <see cref="ExcepcionesPorModelo"/>; no se cura a mano un fichero de 300 modelos.
/// </remarks>
public static class DerivadorValoresPerfil
{
    /// <summary>
    /// Excepciones documentadas a la regla, por identificador de modelo. Vacia hasta que una prueba con radio real demuestre que hace falta.
    /// </summary>
    public static readonly IReadOnlyDictionary<int, Func<PerfilRadio, PerfilRadio>> ExcepcionesPorModelo =
        new Dictionary<int, Func<PerfilRadio, PerfilRadio>>();

    /// <summary>
    /// Crea un perfil propuesto para un modelo: rellena fabricante, modelo y los valores derivados de sus capacidades.
    /// </summary>
    /// <param name="modelo">Modelo elegido en el catalogo.</param>
    /// <param name="capacidades">Capacidades del modelo (null si el motor no esta disponible: se dejan los valores por defecto).</param>
    /// <param name="nombre">Nombre del perfil.</param>
    /// <returns>Perfil propuesto (sin puerto).</returns>
    public static PerfilRadio Proponer(ModeloCatalogo modelo, CapacidadesModelo? capacidades, string nombre)
    {
        ArgumentNullException.ThrowIfNull(modelo);

        PerfilRadio basico = new()
        {
            Nombre = nombre,
            Fabricante = modelo.Fabricante,
            NombreModelo = modelo.Nombre,
            IdModeloHamlib = modelo.IdHamlib,
            ModeloNativo = modelo.ModeloNativo,
            TipoConexion = modelo.IdHamlib > 0 ? TipoConexionPerfil.Hamlib : TipoConexionPerfil.CatNativo
        };

        return capacidades is null ? basico : AplicarCapacidades(basico, capacidades);
    }

    /// <summary>
    /// Aplica a un perfil los valores derivados de las capacidades de su modelo (cuando el usuario cambia de modelo).
    /// </summary>
    /// <param name="perfil">Perfil actual.</param>
    /// <param name="capacidades">Capacidades del modelo.</param>
    /// <returns>Perfil con los valores propuestos.</returns>
    public static PerfilRadio AplicarCapacidades(PerfilRadio perfil, CapacidadesModelo capacidades)
    {
        ArgumentNullException.ThrowIfNull(perfil);
        ArgumentNullException.ThrowIfNull(capacidades);

        PerfilRadio resultado = perfil;

        if (capacidades.TipoPuerto is TipoPuertoModelo.Serie or TipoPuertoModelo.Desconocido)
        {
            resultado = resultado with
            {
                Baudios = ElegirBaudios(capacidades, perfil.Baudios),
                BitsDeDatos = capacidades.BitsDeDatos is 7 or 8 ? capacidades.BitsDeDatos.Value : perfil.BitsDeDatos,
                Paridad = capacidades.Paridad ?? perfil.Paridad,
                BitsDeParada = capacidades.BitsDeParada is 1 or 2 ? capacidades.BitsDeParada.Value : perfil.BitsDeParada,
                ControlFlujo = capacidades.ControlFlujo ?? perfil.ControlFlujo
            };
        }

        MetodoPttPerfil ptt = capacidades.PuedeActivarPttPorCat
            ? MetodoPttPerfil.Cat
            : (capacidades.TipoPuerto == TipoPuertoModelo.Serie ? MetodoPttPerfil.Rts : MetodoPttPerfil.Cat);

        resultado = resultado with { MetodoPtt = ptt, Split = ModoSplit.Ninguno };

        return ExcepcionesPorModelo.TryGetValue(capacidades.IdHamlib, out Func<PerfilRadio, PerfilRadio>? excepcion)
            ? excepcion(resultado)
            : resultado;
    }

    /// <summary>
    /// Elige la velocidad: la mayor de la lista blanca que cabe en el rango anunciado.
    /// </summary>
    /// <param name="capacidades">Capacidades del modelo.</param>
    /// <param name="porDefecto">Valor si el modelo no anuncia rango.</param>
    /// <returns>Velocidad en baudios.</returns>
    public static int ElegirBaudios(CapacidadesModelo capacidades, int porDefecto)
    {
        ArgumentNullException.ThrowIfNull(capacidades);

        if (capacidades.BaudiosMaximo is not int maximo)
        {
            return porDefecto;
        }

        int minimo = capacidades.BaudiosMinimo ?? 0;
        List<int> candidatas = ValidadorPerfilRadio.BaudiosPermitidos.Where(b => b >= minimo && b <= maximo).ToList();
        return candidatas.Count > 0 ? candidatas.Max() : porDefecto;
    }
}
