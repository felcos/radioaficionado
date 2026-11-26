# Informe de licencias de dependencias directas

> Generado el 2026-11-24 (PRP `saneamiento-tecnico`, Fase 1, ronda R2.3) leyendo el `.nuspec` de cada paquete directo de `src/*.csproj` en la cache local de NuGet. Es el punto de partida de una revision de licencias, no un dictamen legal. Las dependencias transitivas se listan en el inventario que genera la integracion continua (`inventario-paquetes.json`).

> **Aviso de licencia (ADR-009):** Hamlib (`rigctld`) es GPL-2.0 y se usa como proceso aparte, no enlazado; FFTW3 (opcional) tambien tiene licencia propia (GPL). Ver `NOTICES.md`.

| Paquete | Version(es) | Licencia declarada |
|---|---|---|
| Avalonia | 11.2.7, 12.0.0 | MIT |
| Avalonia.Android | 12.0.0 | MIT |
| Avalonia.Controls.DataGrid | 11.2.7 | MIT |
| Avalonia.Desktop | 11.2.7 | MIT |
| Avalonia.Fonts.Inter | 11.2.7 | MIT |
| Avalonia.iOS | 12.0.0 | MIT |
| Avalonia.Themes.Fluent | 11.2.7, 12.0.0 | MIT |
| CommunityToolkit.Mvvm | 8.4.0 | MIT |
| Dapper | 2.1.35 | Apache-2.0 |
| EFCore.NamingConventions | 10.0.1 | Apache-2.0 |
| FluentValidation | 11.11.0 | Apache-2.0 |
| FluentValidation.DependencyInjectionExtensions | 11.11.0 | Apache-2.0 |
| MediatR | 12.4.1 | Apache-2.0 |
| Microsoft.AspNetCore.DataProtection | 10.0.15 | MIT |
| Microsoft.AspNetCore.Identity.EntityFrameworkCore | 10.0.0 | MIT |
| Microsoft.AspNetCore.SignalR.Client | 10.0.15 | MIT |
| Microsoft.EntityFrameworkCore | 10.0.0 | MIT |
| Microsoft.EntityFrameworkCore.Design | 10.0.0, 10.0.8 | MIT |
| HidSharp | 2.6.4 | Apache-2.0 (LICENSE.txt dentro del paquete; verificado el 2026-11-25) |
| Microsoft.EntityFrameworkCore.Relational | 10.0.0 | MIT |
| Microsoft.EntityFrameworkCore.Sqlite | 10.0.0 | MIT |
| Microsoft.Extensions.DependencyInjection | 10.0.0, 10.0.15 | MIT |
| Microsoft.Extensions.DependencyInjection.Abstractions | 10.0.0 | MIT |
| Microsoft.Extensions.Diagnostics.HealthChecks.Abstractions | 10.0.15 | MIT |
| Microsoft.Extensions.Http | 10.0.0 | MIT |
| Microsoft.Extensions.Identity.Stores | 10.0.0 | MIT |
| Microsoft.Extensions.Logging.Abstractions | 10.0.0 | MIT |
| Microsoft.ML | 5.0.0 | MIT |
| Microsoft.ML.FastTree | 5.0.0 | MIT |
| Microsoft.ML.OnnxConverter | 0.23.0 | MIT |
| Microsoft.ML.OnnxRuntime | 1.21.0 | URL: https://aka.ms/deprecateLicenseUrl |
| Microsoft.ML.OnnxTransformer | 5.0.0 | MIT |
| Microsoft.Win32.SystemEvents | 10.0.0 | MIT |
| Microsoft.Web.WebView2 | 1.0.3240.44 | URL: https://aka.ms/deprecateLicenseUrl |
| NAudio | 2.2.1 | URL: https://aka.ms/deprecateLicenseUrl |
| Npgsql.EntityFrameworkCore.PostgreSQL | 10.0.0 | PostgreSQL |
| Serilog | 4.2.0 | Apache-2.0 |
| Serilog.AspNetCore | 9.0.0 | Apache-2.0 |
| Serilog.Extensions.Logging | 9.0.0 | Apache-2.0 |
| Serilog.Sinks.Console | 6.0.0 | Apache-2.0 |
| Serilog.Sinks.File | 6.0.0 | Apache-2.0 |
| SIPSorcery | 10.0.17 | URL: https://aka.ms/deprecateLicenseUrl |
| SkiaSharp | 3.116.1 | MIT |
| SQLitePCLRaw.lib.e_sqlite3 | 2.1.14 | Apache-2.0 |
| SQLitePCLRaw.lib.e_sqlite3.android | 2.1.14 | Apache-2.0 |
| SQLitePCLRaw.lib.e_sqlite3.ios | 2.1.14 | Apache-2.0 |
| System.Device.Gpio | 4.2.0 | MIT |
| System.IO.Ports | 10.0.0 | MIT |
| Tmds.DBus.Protocol | 0.21.3 | MIT |

> Las entradas con `aka.ms/deprecateLicenseUrl` declaran la licencia en un fichero dentro del paquete (no como expresion SPDX): revisarlas a mano. SIPSorcery cambio de numeracion (de 6.x a 10.x) y conviene releer su licencia antes de distribuir.
