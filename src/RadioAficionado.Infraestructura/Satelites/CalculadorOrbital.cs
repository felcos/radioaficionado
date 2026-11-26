using System.Globalization;
using RadioAficionado.Compartido.Constantes;
using RadioAficionado.Dominio.ObjetosDeValor;
using RadioAficionado.Dominio.Satelites;

namespace RadioAficionado.Infraestructura.Satelites;

/// <summary>
/// Calculador orbital simplificado basado en SGP4 para satélites en órbita baja terrestre (LEO).
/// Precisión objetivo: ±1 grado en posición, ±30 segundos en predicción de pasos.
/// Suficiente para operaciones de radioaficionado con satélites amateur.
/// </summary>
public sealed class CalculadorOrbital
{
    /// <summary>Constante gravitacional terrestre (km³/s²).</summary>
    private const double Mu = 398600.4418;

    /// <summary>Radio ecuatorial de la Tierra en km (WGS-84).</summary>
    private const double RadioTerrestreKm = 6378.137;

    /// <summary>Aplanamiento terrestre (WGS-84).</summary>
    private const double Aplanamiento = 1.0 / 298.257223563;

    /// <summary>J2 — segundo armónico zonal del geopotencial.</summary>
    private const double J2 = 1.08263e-3;

    /// <summary>Minutos por día sidéreo.</summary>
    private const double MinutosPorDia = 1440.0;

    /// <summary>2π.</summary>
    private const double DosPi = 2.0 * Math.PI;

    /// <summary>
    /// Parsea un TLE (Two-Line Element) a partir de tres líneas de texto.
    /// </summary>
    /// <param name="linea0">Línea 0 — nombre del satélite.</param>
    /// <param name="linea1">Línea 1 — datos de identificación y época.</param>
    /// <param name="linea2">Línea 2 — elementos orbitales.</param>
    /// <param name="validarSuma">Si es true, exige que la suma de verificacion (columna 69) de las lineas 1 y 2 sea correcta.</param>
    /// <returns>Objeto <see cref="Tle"/> con los elementos parseados.</returns>
    /// <exception cref="FormatException">Si las líneas no tienen el formato TLE correcto o la suma de verificacion falla.</exception>
    public static Tle ParsearTle(string linea0, string linea1, string linea2, bool validarSuma = false)
    {
        if (string.IsNullOrWhiteSpace(linea0))
        {
            throw new ArgumentException("La línea 0 (nombre) no puede estar vacía.", nameof(linea0));
        }

        if (string.IsNullOrWhiteSpace(linea1) || linea1.Length < 69)
        {
            throw new FormatException("La línea 1 del TLE no tiene el formato correcto (mínimo 69 caracteres).");
        }

        if (string.IsNullOrWhiteSpace(linea2) || linea2.Length < 69)
        {
            throw new FormatException("La línea 2 del TLE no tiene el formato correcto (mínimo 69 caracteres).");
        }

        if (validarSuma && (!SumaVerificacionCorrecta(linea1) || !SumaVerificacionCorrecta(linea2)))
        {
            throw new FormatException("La suma de verificacion del TLE no coincide (linea corrupta).");
        }

        string nombre = linea0.Trim();

        // Línea 1: número NORAD, época, derivada movimiento medio, BSTAR
        int numeroNorad = int.Parse(linea1.Substring(2, 5).Trim(), CultureInfo.InvariantCulture);
        int anioEpoca = int.Parse(linea1.Substring(18, 2).Trim(), CultureInfo.InvariantCulture);
        double diaEpoca = double.Parse(linea1.Substring(20, 12).Trim(), CultureInfo.InvariantCulture);

        // Derivada del movimiento medio (posición 33-43)
        double derivadaMM = double.Parse(linea1.Substring(33, 10).Trim(), CultureInfo.InvariantCulture);

        // BSTAR (posición 53-61): formato especial con exponente implícito
        double bstar = ParsearExponenteImplicito(linea1.Substring(53, 8).Trim());

        // Convertir época a DateTime
        int anioCompleto = anioEpoca < 57 ? 2000 + anioEpoca : 1900 + anioEpoca;
        DateTime epoca = new DateTime(anioCompleto, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            .AddTicks((long)Math.Round((diaEpoca - 1.0) * TimeSpan.TicksPerDay));

        // Línea 2: elementos orbitales
        double inclinacion = double.Parse(linea2.Substring(8, 8).Trim(), CultureInfo.InvariantCulture);
        double raan = double.Parse(linea2.Substring(17, 8).Trim(), CultureInfo.InvariantCulture);

        // Excentricidad: punto decimal implícito al inicio
        string excentricidadTexto = "0." + linea2.Substring(26, 7).Trim();
        double excentricidad = double.Parse(excentricidadTexto, CultureInfo.InvariantCulture);

        double argPerigeo = double.Parse(linea2.Substring(34, 8).Trim(), CultureInfo.InvariantCulture);
        double anomaliaMedia = double.Parse(linea2.Substring(43, 8).Trim(), CultureInfo.InvariantCulture);
        double movimientoMedio = double.Parse(linea2.Substring(52, 11).Trim(), CultureInfo.InvariantCulture);

        int numeroRevolucion = 0;
        string revTexto = linea2.Substring(63, 5).Trim();
        if (!string.IsNullOrWhiteSpace(revTexto))
        {
            int.TryParse(revTexto, CultureInfo.InvariantCulture, out numeroRevolucion);
        }

        return new Tle(
            nombre,
            numeroNorad,
            epoca,
            inclinacion,
            raan,
            excentricidad,
            argPerigeo,
            anomaliaMedia,
            movimientoMedio,
            derivadaMM,
            bstar,
            numeroRevolucion);
    }

    /// <summary>
    /// Calcula la suma de verificacion de una linea de TLE (suma de digitos, cada signo menos vale 1, modulo 10).
    /// </summary>
    /// <param name="linea">Linea 1 o 2 del TLE (69 caracteres).</param>
    /// <returns>True si el ultimo caracter coincide con la suma de los 68 anteriores.</returns>
    public static bool SumaVerificacionCorrecta(string linea)
    {
        if (string.IsNullOrWhiteSpace(linea) || linea.Length < 69 || !char.IsDigit(linea[68]))
        {
            return false;
        }

        int suma = 0;
        for (int i = 0; i < 68; i++)
        {
            char c = linea[i];
            if (char.IsDigit(c))
            {
                suma += c - '0';
            }
            else if (c == '-')
            {
                suma += 1;
            }
        }

        return suma % 10 == linea[68] - '0';
    }

    /// <summary>
    /// Parsea múltiples TLE desde un texto con formato estándar (nombre, linea 1, linea 2). Tolera lineas sueltas y
    /// elementos sin nombre; descarta los malformados.
    /// </summary>
    /// <param name="textoTle">Texto con TLEs, separados por saltos de línea.</param>
    /// <param name="validarSuma">Si es true, descarta los elementos cuya suma de verificacion no coincide.</param>
    /// <returns>Lista de TLEs parseados.</returns>
    public static IReadOnlyList<Tle> ParsearMultiplesTle(string textoTle, bool validarSuma = false)
    {
        return AnalizarTle(textoTle, validarSuma).Elementos;
    }

    /// <summary>
    /// Analiza un texto de TLE y devuelve los elementos validos y la cantidad de elementos descartados.
    /// </summary>
    /// <param name="textoTle">Texto con TLEs.</param>
    /// <param name="validarSuma">Si es true, descarta los elementos con suma de verificacion incorrecta.</param>
    /// <returns>Elementos validos y numero de descartados.</returns>
    public static ResultadoAnalisisTle AnalizarTle(string textoTle, bool validarSuma = false)
    {
        if (string.IsNullOrWhiteSpace(textoTle))
        {
            return new ResultadoAnalisisTle(Array.Empty<Tle>(), 0, Array.Empty<string>());
        }

        string[] lineas = textoTle.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
        List<Tle> resultados = new();
        List<string> bloques = new();
        int descartados = 0;

        for (int i = 0; i < lineas.Length; i++)
        {
            string l1 = lineas[i].Trim();
            if (!EsLineaTle(l1, '1'))
            {
                continue;
            }

            if (i + 1 >= lineas.Length || !EsLineaTle(lineas[i + 1].Trim(), '2'))
            {
                descartados++;
                continue;
            }

            string l2 = lineas[i + 1].Trim();
            string l0 = "NORAD " + (l1.Length >= 7 ? l1.Substring(2, 5).Trim() : "?");
            if (i > 0)
            {
                string anterior = lineas[i - 1].Trim();
                if (!EsLineaTle(anterior, '1') && !EsLineaTle(anterior, '2'))
                {
                    l0 = anterior.StartsWith("0 ", StringComparison.Ordinal) ? anterior[2..].Trim() : anterior;
                }
            }

            try
            {
                resultados.Add(ParsearTle(l0, l1, l2, validarSuma));
                bloques.Add(l0 + "\n" + l1 + "\n" + l2);
            }
            catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
            {
                // Elemento malformado: se descarta y se cuenta.
                descartados++;
            }

            i++;
        }

        return new ResultadoAnalisisTle(resultados.AsReadOnly(), descartados, bloques.AsReadOnly());
    }

    private static bool EsLineaTle(string linea, char numero)
    {
        return linea.Length >= 2 && linea[0] == numero && linea[1] == ' ';
    }

    /// <summary>
    /// Calcula el estado (posicion y velocidad radial) de un satelite con el modelo SGP4 completo. Para orbitas de espacio
    /// profundo (no soportadas por SGP4) recurre al modelo simplificado y a una derivada numerica de la distancia.
    /// </summary>
    /// <param name="tle">Elementos TLE del satelite.</param>
    /// <param name="observador">Coordenadas del observador en tierra.</param>
    /// <param name="momento">Fecha y hora UTC.</param>
    /// <returns>Estado con la velocidad radial en km/s (positiva si se aleja).</returns>
    public static EstadoDopplerSatelite CalcularEstado(Tle tle, Coordenadas observador, DateTime momento)
    {
        ArgumentNullException.ThrowIfNull(tle);
        if (PropagadorSgp4.EsEspacioProfundo(tle))
        {
            return CalcularEstadoSimplificado(tle, observador, momento);
        }

        return CalcularEstado(PropagadorSgp4.Crear(tle), observador, momento);
    }

    /// <summary>
    /// Calcula el estado con un propagador SGP4 ya inicializado (evita reinicializar en bucles de prediccion).
    /// </summary>
    /// <param name="propagador">Propagador inicializado.</param>
    /// <param name="observador">Coordenadas del observador.</param>
    /// <param name="momento">Fecha y hora UTC.</param>
    /// <returns>Estado con velocidad radial.</returns>
    public static EstadoDopplerSatelite CalcularEstado(PropagadorSgp4 propagador, Coordenadas observador, DateTime momento)
    {
        ArgumentNullException.ThrowIfNull(propagador);
        VectorEstadoTeme vector = propagador.Propagar(momento);
        return GeometriaObservador.Observar(vector, observador, momento);
    }

    private static EstadoDopplerSatelite CalcularEstadoSimplificado(Tle tle, Coordenadas observador, DateTime momento)
    {
        PosicionSatelite antes = CalcularPosicionSimplificada(tle, observador, momento.AddSeconds(-0.5));
        PosicionSatelite ahora = CalcularPosicionSimplificada(tle, observador, momento);
        PosicionSatelite despues = CalcularPosicionSimplificada(tle, observador, momento.AddSeconds(0.5));
        return new EstadoDopplerSatelite(ahora, despues.Distancia - antes.Distancia, GeometriaObservador.AUtc(momento));
    }

    /// <summary>
    /// Calcula la posición de un satélite en un momento dado, vista desde un observador en tierra.
    /// Usa el propagador SGP4 completo (<see cref="PropagadorSgp4"/>); para órbitas de espacio profundo,
    /// que SGP4 no cubre, recurre al modelo simplificado.
    /// </summary>
    /// <param name="tle">Elementos TLE del satélite.</param>
    /// <param name="observador">Coordenadas del observador en tierra.</param>
    /// <param name="momento">Fecha y hora UTC del cálculo.</param>
    /// <returns>Posición del satélite relativa al observador.</returns>
    public static PosicionSatelite CalcularPosicion(Tle tle, Coordenadas observador, DateTime momento)
    {
        if (tle is null)
        {
            throw new ArgumentNullException(nameof(tle));
        }

        if (!PropagadorSgp4.EsEspacioProfundo(tle))
        {
            return CalcularEstado(PropagadorSgp4.Crear(tle), observador, momento).Posicion;
        }

        return CalcularPosicionSimplificada(tle, observador, momento);
    }

    /// <summary>
    /// Modelo kepleriano con perturbaciones seculares J2 usado antes del SGP4 completo. Se conserva como respaldo para
    /// órbitas de espacio profundo y como referencia de comparación en los tests (Art. 5: no se elimina).
    /// </summary>
    /// <param name="tle">Elementos TLE del satélite.</param>
    /// <param name="observador">Coordenadas del observador en tierra.</param>
    /// <param name="momento">Fecha y hora UTC del cálculo.</param>
    /// <returns>Posición del satélite relativa al observador.</returns>
    public static PosicionSatelite CalcularPosicionSimplificada(Tle tle, Coordenadas observador, DateTime momento)
    {
        if (tle is null)
        {
            throw new ArgumentNullException(nameof(tle));
        }

        // Tiempo transcurrido desde la época en minutos
        double deltaMinutos = (GeometriaObservador.AUtc(momento) - tle.Epoca).TotalMinutes;

        // Elementos orbitales en radianes
        double inclinacion = tle.InclinacionGrados * ConstantesRadio.GradosARadianes;
        double raan0 = tle.AscensionRectaGrados * ConstantesRadio.GradosARadianes;
        double excentricidad = tle.Excentricidad;
        double argPerigeo0 = tle.ArgumentoPerigeoGrados * ConstantesRadio.GradosARadianes;
        double anomaliaMedia0 = tle.AnomaliaMediaGrados * ConstantesRadio.GradosARadianes;
        double movimientoMedioRadMin = tle.MovimientoMedioRevDia * DosPi / MinutosPorDia;

        // Semieje mayor a partir del movimiento medio
        double n0 = tle.MovimientoMedioRevDia * DosPi / 86400.0; // rad/s
        double a0 = Math.Pow(Mu / (n0 * n0), 1.0 / 3.0); // km

        // Perturbaciones seculares J2
        double cosI = Math.Cos(inclinacion);
        double sinI = Math.Sin(inclinacion);
        double p = a0 * (1.0 - excentricidad * excentricidad);
        double factorJ2 = 1.5 * J2 * (RadioTerrestreKm / p) * (RadioTerrestreKm / p);

        // Tasa de precesión del RAAN
        double raanPunto = -factorJ2 * movimientoMedioRadMin * cosI;

        // Tasa de precesión del argumento del perigeo
        double argPerigeoPunto = factorJ2 * movimientoMedioRadMin * (2.0 - 2.5 * sinI * sinI);

        // Elementos propagados
        double anomaliaMedia = anomaliaMedia0 + movimientoMedioRadMin * deltaMinutos;
        anomaliaMedia = NormalizarAngulo(anomaliaMedia);

        double raan = raan0 + raanPunto * deltaMinutos;
        double argPerigeo = argPerigeo0 + argPerigeoPunto * deltaMinutos;

        // Resolver ecuación de Kepler (anomalía excéntrica)
        double anomaliaExcentrica = ResolverKepler(anomaliaMedia, excentricidad);

        // Anomalía verdadera
        double sinE = Math.Sin(anomaliaExcentrica);
        double cosE = Math.Cos(anomaliaExcentrica);
        double anomaliaVerdadera = Math.Atan2(
            Math.Sqrt(1.0 - excentricidad * excentricidad) * sinE,
            cosE - excentricidad);

        // Radio orbital
        double radio = a0 * (1.0 - excentricidad * cosE);

        // Posición en el plano orbital
        double argLatitud = anomaliaVerdadera + argPerigeo;
        double cosArgLat = Math.Cos(argLatitud);
        double sinArgLat = Math.Sin(argLatitud);
        double cosRaan = Math.Cos(raan);
        double sinRaan = Math.Sin(raan);

        // Coordenadas ECI (Earth-Centered Inertial)
        double xEci = radio * (cosRaan * cosArgLat - sinRaan * sinArgLat * cosI);
        double yEci = radio * (sinRaan * cosArgLat + cosRaan * sinArgLat * cosI);
        double zEci = radio * sinArgLat * sinI;

        // Convertir ECI a ECEF (rotar por GMST)
        double gmst = CalcularGmst(momento);
        double cosGmst = Math.Cos(gmst);
        double sinGmst = Math.Sin(gmst);

        double xEcef = xEci * cosGmst + yEci * sinGmst;
        double yEcef = -xEci * sinGmst + yEci * cosGmst;
        double zEcef = zEci;

        // Coordenadas geodésicas del punto subsatélite
        double longitudSat = Math.Atan2(yEcef, xEcef) * ConstantesRadio.RadianesAGrados;
        double latitudSat = Math.Atan2(zEcef, Math.Sqrt(xEcef * xEcef + yEcef * yEcef)) * ConstantesRadio.RadianesAGrados;
        double altitudSat = radio - RadioTerrestreKm;

        // Posición del observador en ECEF
        double latObs = observador.Latitud * ConstantesRadio.GradosARadianes;
        double lonObs = observador.Longitud * ConstantesRadio.GradosARadianes;
        double cosLatObs = Math.Cos(latObs);
        double sinLatObs = Math.Sin(latObs);
        double cosLonObs = Math.Cos(lonObs);
        double sinLonObs = Math.Sin(lonObs);

        double xObs = RadioTerrestreKm * cosLatObs * cosLonObs;
        double yObs = RadioTerrestreKm * cosLatObs * sinLonObs;
        double zObs = RadioTerrestreKm * sinLatObs;

        // Vector desde observador al satélite
        double dx = xEcef - xObs;
        double dy = yEcef - yObs;
        double dz = zEcef - zObs;

        double distancia = Math.Sqrt(dx * dx + dy * dy + dz * dz);

        // Convertir a coordenadas topocéntricas (Sur, Este, Arriba)
        double sur = sinLatObs * cosLonObs * dx + sinLatObs * sinLonObs * dy - cosLatObs * dz;
        double este = -sinLonObs * dx + cosLonObs * dy;
        double arriba = cosLatObs * cosLonObs * dx + cosLatObs * sinLonObs * dy + sinLatObs * dz;

        // Azimut y elevación
        double azimut = Math.Atan2(este, -sur) * ConstantesRadio.RadianesAGrados;
        if (azimut < 0.0)
        {
            azimut += 360.0;
        }

        double elevacion = Math.Asin(arriba / distancia) * ConstantesRadio.RadianesAGrados;

        bool visible = elevacion > 0.0;

        return new PosicionSatelite(
            latitudSat,
            longitudSat,
            altitudSat,
            azimut,
            elevacion,
            distancia,
            visible);
    }

    /// <summary>
    /// Predice los pasos de un satélite sobre una ubicación en un rango de tiempo. Muestrea cada 30 s y refina por
    /// biseccion el inicio (AOS) y el fin (LOS) y por busqueda ternaria la elevacion maxima, de modo que el error de
    /// los tiempos es de milisegundos respecto del propio modelo orbital.
    /// </summary>
    /// <param name="tle">Elementos TLE del satélite.</param>
    /// <param name="satelite">Datos del satélite amateur.</param>
    /// <param name="observador">Coordenadas del observador.</param>
    /// <param name="desde">Inicio del rango (UTC).</param>
    /// <param name="hasta">Fin del rango (UTC).</param>
    /// <param name="elevacionMinima">Elevación mínima en grados para considerar un paso válido.</param>
    /// <returns>Lista de pasos ordenados cronológicamente.</returns>
    public static IReadOnlyList<PasoSatelite> PredecirPasos(
        Tle tle,
        SateliteAmateur satelite,
        Coordenadas observador,
        DateTime desde,
        DateTime hasta,
        double elevacionMinima = 5.0)
    {
        if (tle is null)
        {
            throw new ArgumentNullException(nameof(tle));
        }

        if (satelite is null)
        {
            throw new ArgumentNullException(nameof(satelite));
        }

        List<PasoSatelite> pasos = new();
        DateTime inicio = GeometriaObservador.AUtc(desde);
        DateTime fin = GeometriaObservador.AUtc(hasta);
        PropagadorSgp4? propagador = PropagadorSgp4.EsEspacioProfundo(tle) ? null : PropagadorSgp4.Crear(tle);

        PosicionSatelite Posicionar(DateTime t)
        {
            return propagador is null
                ? CalcularPosicionSimplificada(tle, observador, t)
                : CalcularEstado(propagador, observador, t).Posicion;
        }

        TimeSpan paso = TimeSpan.FromSeconds(30);
        DateTime actual = inicio;
        DateTime anterior = inicio;
        bool enPaso = false;
        DateTime aos = inicio;
        DateTime tMaxMuestreo = inicio;
        double elevacionMuestreo = -90.0;

        while (actual <= fin)
        {
            PosicionSatelite posicion = Posicionar(actual);

            if (posicion.Elevacion > 0.0)
            {
                if (!enPaso)
                {
                    enPaso = true;
                    aos = actual == inicio ? inicio : BuscarCruce(Posicionar, anterior, actual, true);
                    elevacionMuestreo = posicion.Elevacion;
                    tMaxMuestreo = actual;
                }
                else if (posicion.Elevacion > elevacionMuestreo)
                {
                    elevacionMuestreo = posicion.Elevacion;
                    tMaxMuestreo = actual;
                }
            }
            else if (enPaso)
            {
                enPaso = false;
                DateTime los = BuscarCruce(Posicionar, anterior, actual, false);
                AgregarPaso(pasos, satelite, Posicionar, aos, los, tMaxMuestreo, paso, elevacionMinima);
                elevacionMuestreo = -90.0;
            }

            anterior = actual;
            actual = actual.Add(paso);
        }

        if (enPaso)
        {
            AgregarPaso(pasos, satelite, Posicionar, aos, fin, tMaxMuestreo, paso, elevacionMinima);
        }

        return pasos.AsReadOnly();
    }

    private static void AgregarPaso(
        List<PasoSatelite> pasos,
        SateliteAmateur satelite,
        Func<DateTime, PosicionSatelite> posicionar,
        DateTime aos,
        DateTime los,
        DateTime tMaxMuestreo,
        TimeSpan paso,
        double elevacionMinima)
    {
        if (los <= aos)
        {
            return;
        }

        DateTime a = tMaxMuestreo - paso < aos ? aos : tMaxMuestreo - paso;
        DateTime b = tMaxMuestreo + paso > los ? los : tMaxMuestreo + paso;
        for (int i = 0; i < 40; i++)
        {
            TimeSpan tercio = (b - a) / 3.0;
            DateTime m1 = a + tercio;
            DateTime m2 = b - tercio;
            if (posicionar(m1).Elevacion < posicionar(m2).Elevacion)
            {
                a = m1;
            }
            else
            {
                b = m2;
            }
        }

        double elevacionMaxima = Math.Max(posicionar(a + (b - a) / 2.0).Elevacion, Math.Max(posicionar(aos).Elevacion, posicionar(los).Elevacion));
        if (elevacionMaxima < elevacionMinima)
        {
            return;
        }

        pasos.Add(new PasoSatelite(
            satelite,
            aos,
            los,
            Math.Min(90.0, elevacionMaxima),
            posicionar(aos).Azimut,
            posicionar(los).Azimut));
    }

    private static DateTime BuscarCruce(Func<DateTime, PosicionSatelite> posicionar, DateTime anterior, DateTime actual, bool subida)
    {
        // Biseccion del instante en que la elevacion cruza cero entre dos muestras consecutivas.
        DateTime bajoHorizonte = subida ? anterior : actual;
        DateTime sobreHorizonte = subida ? actual : anterior;
        for (int i = 0; i < 24; i++)
        {
            DateTime medio = bajoHorizonte + (sobreHorizonte - bajoHorizonte) / 2.0;
            if (posicionar(medio).Elevacion > 0.0)
            {
                sobreHorizonte = medio;
            }
            else
            {
                bajoHorizonte = medio;
            }
        }

        return subida ? sobreHorizonte : bajoHorizonte;
    }

    /// <summary>
    /// Resuelve la ecuación de Kepler por iteración de Newton-Raphson.
    /// M = E - e·sin(E)
    /// </summary>
    /// <param name="anomaliaMedia">Anomalía media en radianes.</param>
    /// <param name="excentricidad">Excentricidad orbital.</param>
    /// <returns>Anomalía excéntrica en radianes.</returns>
    private static double ResolverKepler(double anomaliaMedia, double excentricidad)
    {
        double e = anomaliaMedia;

        for (int i = 0; i < 50; i++)
        {
            double delta = (e - excentricidad * Math.Sin(e) - anomaliaMedia)
                         / (1.0 - excentricidad * Math.Cos(e));
            e -= delta;

            if (Math.Abs(delta) < 1e-12)
            {
                break;
            }
        }

        return e;
    }

    /// <summary>
    /// Calcula el GMST (Greenwich Mean Sidereal Time) en radianes para un momento dado.
    /// </summary>
    /// <param name="momento">Fecha y hora UTC.</param>
    /// <returns>GMST en radianes.</returns>
    private static double CalcularGmst(DateTime momento)
    {
        // Siglos julianos desde J2000.0
        double jd = CalcularDiaJuliano(momento);
        double t = (jd - 2451545.0) / 36525.0;

        // GMST en segundos
        double gmstSegundos = 67310.54841
                            + (876600.0 * 3600.0 + 8640184.812866) * t
                            + 0.093104 * t * t
                            - 6.2e-6 * t * t * t;

        // Convertir a radianes
        double gmstRad = gmstSegundos % 86400.0 / 86400.0 * DosPi;

        if (gmstRad < 0.0)
        {
            gmstRad += DosPi;
        }

        return gmstRad;
    }

    /// <summary>
    /// Calcula el día juliano para una fecha UTC.
    /// </summary>
    /// <param name="fecha">Fecha y hora UTC.</param>
    /// <returns>Día juliano.</returns>
    private static double CalcularDiaJuliano(DateTime fecha)
    {
        int anio = fecha.Year;
        int mes = fecha.Month;
        double dia = fecha.Day
                   + fecha.Hour / 24.0
                   + fecha.Minute / 1440.0
                   + fecha.Second / 86400.0
                   + fecha.Millisecond / 86400000.0;

        if (mes <= 2)
        {
            anio -= 1;
            mes += 12;
        }

        int a = anio / 100;
        int b = 2 - a + a / 4;

        return Math.Floor(365.25 * (anio + 4716))
             + Math.Floor(30.6001 * (mes + 1))
             + dia + b - 1524.5;
    }

    /// <summary>
    /// Normaliza un ángulo al rango [0, 2π).
    /// </summary>
    /// <param name="angulo">Ángulo en radianes.</param>
    /// <returns>Ángulo normalizado.</returns>
    private static double NormalizarAngulo(double angulo)
    {
        double resultado = angulo % DosPi;

        if (resultado < 0.0)
        {
            resultado += DosPi;
        }

        return resultado;
    }

    /// <summary>
    /// Parsea un número con exponente implícito del formato TLE (ej. "12345-6" → 0.12345e-6).
    /// </summary>
    /// <param name="texto">Texto con el formato de exponente implícito del TLE.</param>
    /// <returns>Valor numérico.</returns>
    private static double ParsearExponenteImplicito(string texto)
    {
        if (string.IsNullOrWhiteSpace(texto) || texto == "00000-0" || texto == "00000+0")
        {
            return 0.0;
        }

        // Formato: ±NNNNN±E donde el punto decimal va implícito antes de NNNNN
        // Ejemplo: "12345-6" → 0.12345 × 10^-6
        string limpio = texto.Trim();

        // Encontrar la posición del exponente (+ o - que no está al inicio)
        int posExp = -1;
        for (int i = 1; i < limpio.Length; i++)
        {
            if (limpio[i] == '+' || limpio[i] == '-')
            {
                posExp = i;
            }
        }

        if (posExp < 0)
        {
            // Sin exponente, tratar como número con punto decimal implícito
            return double.Parse("0." + limpio.TrimStart('+', '-', '0'), CultureInfo.InvariantCulture);
        }

        string mantisaTexto = limpio[..posExp];
        string exponenteTexto = limpio[posExp..];

        // Agregar punto decimal implícito
        bool negativo = mantisaTexto.StartsWith('-');
        string digitos = mantisaTexto.TrimStart('+', '-');
        string mantisaConPunto = (negativo ? "-" : "") + "0." + digitos;

        double mantisa = double.Parse(mantisaConPunto, CultureInfo.InvariantCulture);
        int exponente = int.Parse(exponenteTexto, CultureInfo.InvariantCulture);

        return mantisa * Math.Pow(10.0, exponente);
    }
}
