// Esta suite tiene mas de 2.600 pruebas y varias dependen de tiempos reales, de procesos del sistema o de medir rendimiento
// (por ejemplo MotorReceptoresTests.Rendimiento_*, MotorExternoTests y los relojes de sesion). En paralelo se disputan la CPU y
// fallan de forma intermitente (una distinta en cada ejecucion), asi que se ejecutan en serie.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
