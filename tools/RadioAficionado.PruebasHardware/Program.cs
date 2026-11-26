using RadioAficionado.PruebasHardware.Cli;

Console.OutputEncoding = System.Text.Encoding.UTF8;
return await AplicacionPruebas.EjecutarAsync(args, Console.In, Console.Out).ConfigureAwait(false);
