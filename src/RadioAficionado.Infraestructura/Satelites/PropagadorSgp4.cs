namespace RadioAficionado.Infraestructura.Satelites;

/// <summary>
/// Error de propagacion orbital (elementos degenerados, satelite decaido o modelo no soportado).
/// </summary>
public sealed class PropagacionOrbitalException : InvalidOperationException
{
    /// <summary>Crea la excepcion con un mensaje.</summary>
    /// <param name="mensaje">Descripcion del fallo.</param>
    public PropagacionOrbitalException(string mensaje)
        : base(mensaje)
    {
    }
}

/// <summary>
/// Vector de estado en el marco TEME (True Equator, Mean Equinox) calculado por SGP4.
/// </summary>
/// <param name="X">Posicion X en km.</param>
/// <param name="Y">Posicion Y en km.</param>
/// <param name="Z">Posicion Z en km.</param>
/// <param name="Vx">Velocidad X en km/s.</param>
/// <param name="Vy">Velocidad Y en km/s.</param>
/// <param name="Vz">Velocidad Z en km/s.</param>
public readonly record struct VectorEstadoTeme(double X, double Y, double Z, double Vx, double Vy, double Vz);

/// <summary>
/// Propagador SGP4 completo para orbitas cercanas a la Tierra (periodo menor de 225 minutos), con las constantes
/// WGS-72 de la referencia publica (Spacetrack Report 3 y Vallado et al., Revisiting Spacetrack Report 3). Implementacion
/// propia, sin dependencias. No cubre el modelo de espacio profundo (SDP4): para periodos de 225 minutos o mas
/// <see cref="Crear"/> lanza <see cref="PropagacionOrbitalException"/> (ver DEUDA.md).
/// </summary>
public sealed class PropagadorSgp4
{
    private const double Mu = 398600.8;
    private const double RadioTierraKm = 6378.135;
    private const double J2 = 0.001082616;
    private const double J3 = -0.00000253881;
    private const double J4 = -0.00000165597;
    private const double DosPi = 2.0 * Math.PI;
    private const double DosTercios = 2.0 / 3.0;

    private static readonly double _xke = 60.0 / Math.Sqrt(RadioTierraKm * RadioTierraKm * RadioTierraKm / Mu);
    private static readonly double _j3SobreJ2 = J3 / J2;

    private readonly Tle _tle;
    private readonly bool _simple;
    private readonly double _bstar;
    private readonly double _ecco;
    private readonly double _inclo;
    private readonly double _nodeo;
    private readonly double _argpo;
    private readonly double _mo;
    private readonly double _no;
    private readonly double _aycof;
    private readonly double _con41;
    private readonly double _cc1;
    private readonly double _cc4;
    private readonly double _cc5;
    private readonly double _d2;
    private readonly double _d3;
    private readonly double _d4;
    private readonly double _delmo;
    private readonly double _eta;
    private readonly double _argpdot;
    private readonly double _omgcof;
    private readonly double _sinmao;
    private readonly double _t2cof;
    private readonly double _t3cof;
    private readonly double _t4cof;
    private readonly double _t5cof;
    private readonly double _x1mth2;
    private readonly double _x7thm1;
    private readonly double _mdot;
    private readonly double _nodedot;
    private readonly double _xlcof;
    private readonly double _xmcof;
    private readonly double _nodecf;

    private PropagadorSgp4(Tle tle)
    {
        _tle = tle;
        const double grados = Math.PI / 180.0;
        double noKozai = tle.MovimientoMedioRevDia * DosPi / 1440.0;

        _bstar = tle.CoeficienteArrastre;
        _ecco = tle.Excentricidad;
        _inclo = tle.InclinacionGrados * grados;
        _nodeo = tle.AscensionRectaGrados * grados;
        _argpo = tle.ArgumentoPerigeoGrados * grados;
        _mo = tle.AnomaliaMediaGrados * grados;

        if (noKozai <= 0.0 || _ecco < 0.0 || _ecco >= 1.0)
        {
            throw new PropagacionOrbitalException("Elementos orbitales degenerados (movimiento medio o excentricidad invalidos).");
        }

        // Inicializacion de constantes (initl)
        double eccsq = _ecco * _ecco;
        double omeosq = 1.0 - eccsq;
        double rteosq = Math.Sqrt(omeosq);
        double cosio = Math.Cos(_inclo);
        double cosio2 = cosio * cosio;

        double ak = Math.Pow(_xke / noKozai, DosTercios);
        double d1 = 0.75 * J2 * (3.0 * cosio2 - 1.0) / (rteosq * omeosq);
        double del = d1 / (ak * ak);
        double adel = ak * (1.0 - del * del - del * (1.0 / 3.0 + 134.0 * del * del / 81.0));
        del = d1 / (adel * adel);
        _no = noKozai / (1.0 + del);

        double ao = Math.Pow(_xke / _no, DosTercios);
        double sinio = Math.Sin(_inclo);
        double po = ao * omeosq;
        double con42 = 1.0 - 5.0 * cosio2;
        _con41 = -con42 - cosio2 - cosio2;
        double posq = po * po;
        double rp = ao * (1.0 - _ecco);

        if (DosPi / _no >= 225.0)
        {
            throw new PropagacionOrbitalException("Orbita de espacio profundo (periodo de 225 minutos o mas): modelo SDP4 no implementado.");
        }

        _simple = rp < 220.0 / RadioTierraKm + 1.0;

        double ss = 78.0 / RadioTierraKm + 1.0;
        double qzms2t = Math.Pow((120.0 - 78.0) / RadioTierraKm, 4.0);
        double sfour = ss;
        double qzms24 = qzms2t;
        double perigeo = (rp - 1.0) * RadioTierraKm;
        if (perigeo < 156.0)
        {
            sfour = perigeo - 78.0;
            if (perigeo < 98.0)
            {
                sfour = 20.0;
            }

            qzms24 = Math.Pow((120.0 - sfour) / RadioTierraKm, 4.0);
            sfour = sfour / RadioTierraKm + 1.0;
        }

        double pinvsq = 1.0 / posq;
        double tsi = 1.0 / (ao - sfour);
        _eta = ao * _ecco * tsi;
        double etasq = _eta * _eta;
        double eeta = _ecco * _eta;
        double psisq = Math.Abs(1.0 - etasq);
        double coef = qzms24 * Math.Pow(tsi, 4.0);
        double coef1 = coef / Math.Pow(psisq, 3.5);
        double cc2 = coef1 * _no * (ao * (1.0 + 1.5 * etasq + eeta * (4.0 + etasq))
            + 0.375 * J2 * tsi / psisq * _con41 * (8.0 + 3.0 * etasq * (8.0 + etasq)));
        _cc1 = _bstar * cc2;
        double cc3 = 0.0;
        if (_ecco > 1.0e-4)
        {
            cc3 = -2.0 * coef * tsi * _j3SobreJ2 * _no * sinio / _ecco;
        }

        _x1mth2 = 1.0 - cosio2;
        _cc4 = 2.0 * _no * coef1 * ao * omeosq
            * (_eta * (2.0 + 0.5 * etasq) + _ecco * (0.5 + 2.0 * etasq)
               - J2 * tsi / (ao * psisq)
               * (-3.0 * _con41 * (1.0 - 2.0 * eeta + etasq * (1.5 - 0.5 * eeta))
                  + 0.75 * _x1mth2 * (2.0 * etasq - eeta * (1.0 + etasq)) * Math.Cos(2.0 * _argpo)));
        _cc5 = 2.0 * coef1 * ao * omeosq * (1.0 + 2.75 * (etasq + eeta) + eeta * etasq);

        double cosio4 = cosio2 * cosio2;
        double temp1 = 1.5 * J2 * pinvsq * _no;
        double temp2 = 0.5 * temp1 * J2 * pinvsq;
        double temp3 = -0.46875 * J4 * pinvsq * pinvsq * _no;
        _mdot = _no + 0.5 * temp1 * rteosq * _con41 + 0.0625 * temp2 * rteosq * (13.0 - 78.0 * cosio2 + 137.0 * cosio4);
        _argpdot = -0.5 * temp1 * con42 + 0.0625 * temp2 * (7.0 - 114.0 * cosio2 + 395.0 * cosio4)
            + temp3 * (3.0 - 36.0 * cosio2 + 49.0 * cosio4);
        double xhdot1 = -temp1 * cosio;
        _nodedot = xhdot1 + (0.5 * temp2 * (4.0 - 19.0 * cosio2) + 2.0 * temp3 * (3.0 - 7.0 * cosio2)) * cosio;
        _omgcof = _bstar * cc3 * Math.Cos(_argpo);
        _xmcof = 0.0;
        if (_ecco > 1.0e-4)
        {
            _xmcof = -DosTercios * coef * _bstar / eeta;
        }

        _nodecf = 3.5 * omeosq * xhdot1 * _cc1;
        _t2cof = 1.5 * _cc1;
        const double temp4 = 1.5e-12;
        if (Math.Abs(cosio + 1.0) > 1.5e-12)
        {
            _xlcof = -0.25 * _j3SobreJ2 * sinio * (3.0 + 5.0 * cosio) / (1.0 + cosio);
        }
        else
        {
            _xlcof = -0.25 * _j3SobreJ2 * sinio * (3.0 + 5.0 * cosio) / temp4;
        }

        _aycof = -0.5 * _j3SobreJ2 * sinio;
        double delmotemp = 1.0 + _eta * Math.Cos(_mo);
        _delmo = delmotemp * delmotemp * delmotemp;
        _sinmao = Math.Sin(_mo);
        _x7thm1 = 7.0 * cosio2 - 1.0;

        if (!_simple)
        {
            double cc1sq = _cc1 * _cc1;
            _d2 = 4.0 * ao * tsi * cc1sq;
            double temp = _d2 * tsi * _cc1 / 3.0;
            _d3 = (17.0 * ao + sfour) * temp;
            _d4 = 0.5 * temp * ao * tsi * (221.0 * ao + 31.0 * sfour) * _cc1;
            _t3cof = _d2 + 2.0 * cc1sq;
            _t4cof = 0.25 * (3.0 * _d3 + _cc1 * (12.0 * _d2 + 10.0 * cc1sq));
            _t5cof = 0.2 * (3.0 * _d4 + 12.0 * _cc1 * _d3 + 6.0 * _d2 * _d2 + 15.0 * cc1sq * (2.0 * _d2 + cc1sq));
        }
    }

    /// <summary>Elementos con los que se creo el propagador.</summary>
    public Tle Elementos => _tle;

    /// <summary>
    /// Crea un propagador para los elementos dados.
    /// </summary>
    /// <param name="tle">Elementos orbitales.</param>
    /// <returns>Propagador inicializado.</returns>
    /// <exception cref="PropagacionOrbitalException">Si los elementos son degenerados o la orbita es de espacio profundo.</exception>
    public static PropagadorSgp4 Crear(Tle tle)
    {
        ArgumentNullException.ThrowIfNull(tle);
        return new PropagadorSgp4(tle);
    }

    /// <summary>
    /// Indica si los elementos corresponden a una orbita de espacio profundo (periodo de 225 minutos o mas), no soportada.
    /// </summary>
    /// <param name="tle">Elementos orbitales.</param>
    /// <returns>True si el periodo es de 225 minutos o mas.</returns>
    public static bool EsEspacioProfundo(Tle tle)
    {
        ArgumentNullException.ThrowIfNull(tle);
        double noKozai = tle.MovimientoMedioRevDia * DosPi / 1440.0;
        if (noKozai <= 0.0)
        {
            return false;
        }

        double cosio = Math.Cos(tle.InclinacionGrados * Math.PI / 180.0);
        double omeosq = 1.0 - tle.Excentricidad * tle.Excentricidad;
        double ak = Math.Pow(_xke / noKozai, DosTercios);
        double d1 = 0.75 * J2 * (3.0 * cosio * cosio - 1.0) / (Math.Sqrt(omeosq) * omeosq);
        double del = d1 / (ak * ak);
        double adel = ak * (1.0 - del * del - del * (1.0 / 3.0 + 134.0 * del * del / 81.0));
        del = d1 / (adel * adel);
        double no = noKozai / (1.0 + del);
        return DosPi / no >= 225.0;
    }

    /// <summary>
    /// Propaga el satelite a un instante.
    /// </summary>
    /// <param name="momento">Instante UTC.</param>
    /// <returns>Vector de estado TEME en km y km/s.</returns>
    /// <exception cref="PropagacionOrbitalException">Si el satelite ha decaido o el modelo diverge.</exception>
    public VectorEstadoTeme Propagar(DateTime momento)
    {
        double tMin = (GeometriaObservador.AUtc(momento) - _tle.Epoca).TotalMinutes;
        return PropagarMinutos(tMin);
    }

    /// <summary>
    /// Propaga el satelite a los minutos indicados desde la epoca.
    /// </summary>
    /// <param name="t">Minutos desde la epoca.</param>
    /// <returns>Vector de estado TEME en km y km/s.</returns>
    /// <exception cref="PropagacionOrbitalException">Si el satelite ha decaido o el modelo diverge.</exception>
    public VectorEstadoTeme PropagarMinutos(double t)
    {
        double vkmpersec = RadioTierraKm * _xke / 60.0;

        double xmdf = _mo + _mdot * t;
        double argpdf = _argpo + _argpdot * t;
        double nodedf = _nodeo + _nodedot * t;
        double argpm = argpdf;
        double mm = xmdf;
        double t2 = t * t;
        double nodem = nodedf + _nodecf * t2;
        double tempa = 1.0 - _cc1 * t;
        double tempe = _bstar * _cc4 * t;
        double templ = _t2cof * t2;

        if (!_simple)
        {
            double delomg = _omgcof * t;
            double delmtemp = 1.0 + _eta * Math.Cos(xmdf);
            double delm = _xmcof * (delmtemp * delmtemp * delmtemp - _delmo);
            double correccion = delomg + delm;
            mm = xmdf + correccion;
            argpm = argpdf - correccion;
            double t3 = t2 * t;
            double t4 = t3 * t;
            tempa = tempa - _d2 * t2 - _d3 * t3 - _d4 * t4;
            tempe = tempe + _bstar * _cc5 * (Math.Sin(mm) - _sinmao);
            templ = templ + _t3cof * t3 + t4 * (_t4cof + t * _t5cof);
        }

        double nm = _no;
        double em = _ecco;
        if (nm <= 0.0)
        {
            throw new PropagacionOrbitalException("Movimiento medio no positivo.");
        }

        double am = Math.Pow(_xke / nm, DosTercios) * tempa * tempa;
        nm = _xke / Math.Pow(am, 1.5);
        em -= tempe;
        if (em >= 1.0 || em < -0.001)
        {
            throw new PropagacionOrbitalException("Excentricidad fuera de rango durante la propagacion.");
        }

        if (em < 1.0e-6)
        {
            em = 1.0e-6;
        }

        mm += _no * templ;
        double xlm = mm + argpm + nodem;
        nodem %= DosPi;
        argpm %= DosPi;
        xlm %= DosPi;
        mm = (xlm - argpm - nodem) % DosPi;

        double sinim = Math.Sin(_inclo);
        double cosim = Math.Cos(_inclo);
        double ep = em;
        double xincp = _inclo;
        double argpp = argpm;
        double nodep = nodem;
        double mp = mm;

        double axnl = ep * Math.Cos(argpp);
        double temp5 = 1.0 / (am * (1.0 - ep * ep));
        double aynl = ep * Math.Sin(argpp) + temp5 * _aycof;
        double xl = mp + argpp + nodep + temp5 * _xlcof * axnl;

        double u = (xl - nodep) % DosPi;
        double eo1 = u;
        double tem5 = 9999.9;
        int ktr = 1;
        double sineo1 = 0.0;
        double coseo1 = 0.0;
        while (Math.Abs(tem5) >= 1.0e-12 && ktr <= 10)
        {
            sineo1 = Math.Sin(eo1);
            coseo1 = Math.Cos(eo1);
            tem5 = 1.0 - coseo1 * axnl - sineo1 * aynl;
            tem5 = (u - aynl * coseo1 + axnl * sineo1 - eo1) / tem5;
            if (Math.Abs(tem5) >= 0.95)
            {
                tem5 = tem5 > 0.0 ? 0.95 : -0.95;
            }

            eo1 += tem5;
            ktr++;
        }

        double ecose = axnl * coseo1 + aynl * sineo1;
        double esine = axnl * sineo1 - aynl * coseo1;
        double el2 = axnl * axnl + aynl * aynl;
        double pl = am * (1.0 - el2);
        if (pl < 0.0)
        {
            throw new PropagacionOrbitalException("Semilado recto negativo durante la propagacion.");
        }

        double rl = am * (1.0 - ecose);
        double rdotl = Math.Sqrt(am) * esine / rl;
        double rvdotl = Math.Sqrt(pl) / rl;
        double betal = Math.Sqrt(1.0 - el2);
        double temp = esine / (1.0 + betal);
        double sinu = am / rl * (sineo1 - aynl - axnl * temp);
        double cosu = am / rl * (coseo1 - axnl + aynl * temp);
        double su = Math.Atan2(sinu, cosu);
        double sin2u = (cosu + cosu) * sinu;
        double cos2u = 1.0 - 2.0 * sinu * sinu;
        temp = 1.0 / pl;
        double temp1 = 0.5 * J2 * temp;
        double temp2 = temp1 * temp;

        double mrt = rl * (1.0 - 1.5 * temp2 * betal * _con41) + 0.5 * temp1 * _x1mth2 * cos2u;
        su -= 0.25 * temp2 * _x7thm1 * sin2u;
        double xnode = nodep + 1.5 * temp2 * cosim * sin2u;
        double xinc = xincp + 1.5 * temp2 * cosim * sinim * cos2u;
        double mvt = rdotl - nm * temp1 * _x1mth2 * sin2u / _xke;
        double rvdot = rvdotl + nm * temp1 * (_x1mth2 * cos2u + 1.5 * _con41) / _xke;

        double sinsu = Math.Sin(su);
        double cossu = Math.Cos(su);
        double snod = Math.Sin(xnode);
        double cnod = Math.Cos(xnode);
        double sini = Math.Sin(xinc);
        double cosi = Math.Cos(xinc);
        double xmx = -snod * cosi;
        double xmy = cnod * cosi;
        double ux = xmx * sinsu + cnod * cossu;
        double uy = xmy * sinsu + snod * cossu;
        double uz = sini * sinsu;
        double vx = xmx * cossu - cnod * sinsu;
        double vy = xmy * cossu - snod * sinsu;
        double vz = sini * cossu;

        if (mrt < 1.0)
        {
            throw new PropagacionOrbitalException("El satelite ha decaido (radio menor que el de la Tierra).");
        }

        return new VectorEstadoTeme(
            mrt * RadioTierraKm * ux,
            mrt * RadioTierraKm * uy,
            mrt * RadioTierraKm * uz,
            (mvt * ux + rvdot * vx) * vkmpersec,
            (mvt * uy + rvdot * vy) * vkmpersec,
            (mvt * uz + rvdot * vz) * vkmpersec);
    }
}
