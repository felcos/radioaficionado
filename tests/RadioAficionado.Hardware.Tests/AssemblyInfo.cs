// Las pruebas con reloj virtual dependen del planificador: en paralelo compiten por la CPU y los tiempos virtuales se desvian.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
