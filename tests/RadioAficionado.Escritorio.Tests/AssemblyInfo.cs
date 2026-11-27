using Xunit;

// Los textos de Escritorio son instancias estaticas con idioma global mutable. Para que ningun test lea un idioma
// que otro este cambiando, no se paralelizan las clases de test de este ensamblado (son pocas y rapidas).
[assembly: CollectionBehavior(DisableTestParallelization = true)]
