# Guia: simulador y compilacion de iOS (HW-MOV)

> Esta guia **no se ha podido ejecutar**: no hay acceso a iOS desde Windows sin un Mac. Esta como pendiente en `PENDIENTES.md`. El equipo de desarrollo tiene los workloads `ios` y `maccatalyst` de .NET, pero **el simulador de iOS solo existe en macOS**.

## Si tienes un Mac

1. Instala Xcode desde la App Store y abrelo una vez para aceptar la licencia. Instala las herramientas: `xcode-select --install`.
2. Instala el SDK de .NET 10 y el workload: `dotnet workload install ios`.
3. Compila para el simulador, sin firma: `dotnet build src/RadioAficionado.Mobile.iOS -f net10.0-ios -c Debug -p:RuntimeIdentifier=iossimulator-arm64` (en un Mac con procesador Intel, `iossimulator-x64`).
4. Lista los simuladores: `xcrun simctl list devices available`. Arranca uno: `xcrun simctl boot "iPhone 15"`.
5. Instala y abre la app: `xcrun simctl install booted ruta/a/la.app` y `xcrun simctl launch booted <identificador-de-la-app>`.
6. Recorre las comprobaciones de la guia del [emulador Android](emulador-android.md) (`HW-MOV-01` a `HW-MOV-08`) y anota las diferencias. El simulador usa la red del Mac: `localhost` llega a la web local sin `adb reverse`.

## Si no tienes un Mac

1. La guia lo indica y la prueba queda **pendiente**: anota "sin Mac" en `PENDIENTES.md`.
2. Comprobacion minima en la nube: un servicio de integracion continua con maquinas macOS puede **compilar** `Mobile.iOS` para el simulador (sin firma) y asi comprobar que construye. Esta preparada como un job opcional en `.github/workflows/ci.yml` (`ios-simulador`, solo manual, **no ejecutado**). No despliega nada.
3. Dejar iOS como pendiente de un PRP propio si la compilacion falla.

## Si no sale

| Sintoma | Que hacer |
|---|---|
| "El workload ios no esta instalado" | `dotnet workload install ios` en el Mac. |
| Error de version de Xcode | La version de Xcode debe coincidir con la que pide el workload; mira el mensaje de error. |
| No arranca el simulador | `xcrun simctl shutdown all` y vuelve a arrancarlo. |
