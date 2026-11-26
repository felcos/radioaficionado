using RadioAficionado.Nativo.Rig.Empaquetado;

// Uso:
//   VerificarHamlib --directorio <binarios oficiales> --manifiesto <hamlib-manifiesto.json> [--destino <publish\hamlib\bin>]
//                   [--licencias <publish\hamlib\licencias>] [--exigir-rotctld]
//   VerificarHamlib --directorio <binarios oficiales> --mostrar-hashes
// Codigos de salida: 0 correcto; 1 huella, version u otro error de contenido; 2 manifiesto sin rellenar o invalido; 3 faltan archivos o directorio;
// 64 uso incorrecto.
string? directorio = null;
string? manifiesto = null;
string? destino = null;
string? licencias = null;
bool exigirRotctld = false;
bool mostrarHashes = false;

for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--directorio" when i + 1 < args.Length:
            directorio = args[++i];
            break;
        case "--manifiesto" when i + 1 < args.Length:
            manifiesto = args[++i];
            break;
        case "--destino" when i + 1 < args.Length:
            destino = args[++i];
            break;
        case "--licencias" when i + 1 < args.Length:
            licencias = args[++i];
            break;
        case "--exigir-rotctld":
            exigirRotctld = true;
            break;
        case "--mostrar-hashes":
            mostrarHashes = true;
            break;
        default:
            Console.Error.WriteLine($"Argumento no reconocido: {args[i]}");
            return 64;
    }
}

if (string.IsNullOrWhiteSpace(directorio) || (!mostrarHashes && string.IsNullOrWhiteSpace(manifiesto)))
{
    Console.Error.WriteLine("Uso: VerificarHamlib --directorio <dir> --manifiesto <json> [--destino <dir>] [--licencias <dir>] [--exigir-rotctld] | --directorio <dir> --mostrar-hashes");
    return 64;
}

EmpaquetadorHamlib empaquetador = new(new ProbadorVersionRigctld());
return await empaquetador.EjecutarAsync(
    new OpcionesEmpaquetadoHamlib(directorio, manifiesto ?? string.Empty, destino, licencias, exigirRotctld, mostrarHashes),
    Console.Out);
