using Microsoft.AspNetCore.Mvc;

namespace RadioAficionado.Servicio.Controllers;

/// <summary>
/// Controlador para la vista principal de operacion y las paginas secundarias.
/// </summary>
public sealed class OperacionController : Controller
{
    /// <summary>
    /// Vista principal de operacion con waterfall, decodificaciones y panel TX.
    /// </summary>
    public IActionResult Index()
    {
        ViewData["Seccion"] = "Operacion";
        return View();
    }

    /// <summary>
    /// Pagina del logbook con historial de QSOs.
    /// </summary>
    public IActionResult Logbook()
    {
        ViewData["Seccion"] = "Logbook";
        return View();
    }

    /// <summary>
    /// Pagina del DX Cluster con spots en tiempo real.
    /// </summary>
    public IActionResult DxCluster()
    {
        ViewData["Seccion"] = "DxCluster";
        return View();
    }

    /// <summary>
    /// Pagina de seguimiento DXCC.
    /// </summary>
    public IActionResult Dxcc()
    {
        ViewData["Seccion"] = "Dxcc";
        return View();
    }

    /// <summary>
    /// Pagina de propagacion solar y condiciones de banda.
    /// </summary>
    public IActionResult Propagacion()
    {
        ViewData["Seccion"] = "Propagacion";
        return View();
    }

    /// <summary>
    /// Pagina de activaciones POTA/SOTA.
    /// </summary>
    public IActionResult Activaciones()
    {
        ViewData["Seccion"] = "Activaciones";
        return View();
    }

    /// <summary>
    /// Pagina de operacion en contest.
    /// </summary>
    public IActionResult Contest()
    {
        ViewData["Seccion"] = "Contest";
        return View();
    }

    /// <summary>
    /// Pantalla de configuracion de radio estilo WSJT-X: catalogo, perfiles, pruebas de CAT y PTT, aprobacion local y radio compartido.
    /// </summary>
    public IActionResult Radio()
    {
        ViewData["Seccion"] = "Radio";
        return View();
    }

    /// <summary>
    /// Pagina del panel de confirmaciones (LoTW, eQSL, Club Log y QSL en papel).
    /// </summary>
    public IActionResult Confirmaciones()
    {
        ViewData["Seccion"] = "Confirmaciones";
        return View();
    }

    /// <summary>
    /// Pagina de seguimiento de satelites.
    /// </summary>
    public IActionResult Satelites()
    {
        ViewData["Seccion"] = "Satelites";
        return View();
    }

    /// <summary>
    /// Seguimiento de satelites: pasos, Doppler automatico, rotor, alertas y ajustes.
    /// </summary>
    public IActionResult SeguimientoSatelites()
    {
        ViewData["Seccion"] = "SeguimientoSatelites";
        return View();
    }

    /// <summary>
    /// Calidad de decodificadores: banco de pruebas, informes, motor externo opcional, historial de WSJT-X y WAV sueltos.
    /// </summary>
    public IActionResult Calidad()
    {
        ViewData["Seccion"] = "Calidad";
        return View();
    }

    /// <summary>
    /// Packet y APRS por radio: conexion con el TNC, estaciones, monitor, mensajes, transmision, baliza, digipeater, iGate y Direwolf.
    /// </summary>
    public IActionResult Packet()
    {
        ViewData["Seccion"] = "Packet";
        return View();
    }

    /// <summary>
    /// SDR: fuente de senal, espectro, receptores virtuales, grabacion, exploracion, memorias y comparticion con invitados.
    /// </summary>
    public IActionResult Sdr()
    {
        ViewData["Seccion"] = "Sdr";
        return View();
    }

    /// <summary>
    /// Mapa mundial de QSOs con great circle lines.
    /// </summary>
    public IActionResult MapaQsos()
    {
        ViewData["Seccion"] = "MapaQsos";
        return View();
    }

    /// <summary>
    /// Tabla del espectro radioelectrico con todas las bandas desde 0 Hz hasta THz.
    /// </summary>
    public IActionResult Espectro()
    {
        ViewData["Seccion"] = "Espectro";
        return View();
    }

    /// <summary>
    /// Herramientas utiles para radioaficionados: conversor potencia, distancia grids, RST, fonetico NATO.
    /// </summary>
    public IActionResult Herramientas()
    {
        ViewData["Seccion"] = "Herramientas";
        return View();
    }

    /// <summary>
    /// Libreta de memorias de radio: crear, agrupar, buscar, importar y exportar (CHIRP y formato propio) y aplicar a la radio.
    /// </summary>
    public IActionResult Memorias()
    {
        ViewData["Seccion"] = "Memorias";
        return View();
    }

    /// <summary>
    /// Hoja imprimible de memorias (una tabla legible para llevar en la mochila).
    /// </summary>
    public IActionResult MemoriasImprimir()
    {
        ViewData["Seccion"] = "Memorias";
        return View();
    }

    /// <summary>
    /// Calculadoras de antena y de linea de transmision (dipolo, vertical, yagi, balun, perdidas, ROE y complementarias).
    /// </summary>
    public IActionResult Calculadoras()
    {
        ViewData["Seccion"] = "Calculadoras";
        return View();
    }

    /// <summary>
    /// Herramientas externas opcionales: recepcion de satelites con SatDump y simulador de antenas NEC, y ayuda sobre EchoLink.
    /// </summary>
    public IActionResult HerramientasExternas()
    {
        ViewData["Seccion"] = "HerramientasExternas";
        return View();
    }

    /// <summary>
    /// Servicios en linea: estado y transparencia, indicativos, concursos, spots POTA y SOTA, premios, alertas y paquete sin conexion.
    /// </summary>
    public IActionResult ServiciosLinea()
    {
        ViewData["Seccion"] = "ServiciosLinea";
        return View();
    }

    /// <summary>
    /// Modo demo y sesiones: radio simulada, banda sintetica, grabacion, biblioteca, reproductor y kiosco.
    /// </summary>
    public IActionResult Demo()
    {
        ViewData["Seccion"] = "Demo";
        return View();
    }

    /// <summary>
    /// Lista de llamadas (roster) en vivo con las necesidades de cada estacion.
    /// </summary>
    public IActionResult Roster()
    {
        ViewData["Seccion"] = "Roster";
        return View();
    }

    /// <summary>
    /// Mapa en vivo de las decodificaciones por cuadricula.
    /// </summary>
    public IActionResult MapaVivo()
    {
        ViewData["Seccion"] = "MapaVivo";
        return View();
    }

    /// <summary>
    /// Interoperabilidad del log: UDP de WSJT-X, N1MM+, Wavelog, ADIF y prefijos.
    /// </summary>
    public IActionResult Interoperabilidad()
    {
        ViewData["Seccion"] = "Interop";
        return View();
    }
}
