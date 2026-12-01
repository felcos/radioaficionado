; Instalador de RadioAficionado (ETER) para Windows. Inno Setup 6.7+
; Se compila con scripts/empaquetar-windows.ps1 (publica y llama a ISCC con las defines).
#ifndef Version
  #define Version "1.0.0"
#endif
#ifndef CarpetaEscritorio
  #define CarpetaEscritorio "..\..\publish-escritorio"
#endif
#ifndef CarpetaServicio
  #define CarpetaServicio "..\..\publish-servicio-win"
#endif
#ifndef WsjtxUrl
  #define WsjtxUrl "https://downloads.sourceforge.net/project/wsjt/wsjtx-2.7.0/wsjtx-2.7.0-win64.exe"
#endif
#ifndef WsjtxSha256
  #define WsjtxSha256 "a79c062926f2898891cd40365071ade31243fa0ff59c60bb4b2b4f1c317bd517"
#endif
#define NombreApp "RadioAficionado"
#define ExeApp "RadioAficionado.Escritorio.exe"

[Setup]
AppId={{6F1B7C52-3A0E-4C57-9D2E-0E7E5A1D0001}
AppName={#NombreApp}
AppVersion={#Version}
AppPublisher=ETER
AppPublisherURL=https://ham.felcos.es
AppSupportURL=https://ham.felcos.es
DefaultDirName={autopf}\{#NombreApp}
DefaultGroupName={#NombreApp}
UninstallDisplayIcon={app}\{#ExeApp}
OutputDir=..\salida
OutputBaseFilename=RadioAficionado-Setup-{#Version}-win-x64
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern dynamic
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
DisableProgramGroupPage=auto
CloseApplications=yes
LicenseFile=..\..\NOTICES.md
ShowLanguageDialog=auto
UsePreviousLanguage=no

[Languages]
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
es.CompEscritorio=Aplicacion de escritorio (obligatorio)
es.CompServicio=Servicio local (panel web, SDR, radio)
es.CompHamlib=Control de radio Hamlib
es.TareaIcono=Crear un acceso directo en el escritorio
es.TareaAdif=Asociar ficheros ADIF (.adi, .adif) y sesiones (.rasesion)
es.PaginaTemaTitulo=Tema visual
es.PaginaTemaSub=Elige el aspecto de la aplicacion. Podras cambiarlo despues en Ajustes.
es.TemaAzul=Azul claro (recomendado)
es.TemaOscuro=Oscuro
es.TemaSuave=Suave para los ojos
es.TemaContraste=Alto contraste
es.TemaDalto=Apto para daltonismo
es.PaginaWsjtxTitulo=Modos digitales avanzados (WSJT-X)
es.WsjtxEncontrado=Se ha encontrado WSJT-X en:%n%1%nSe usara para FT4, JT65, JT9, Q65 y WSPR. No hace falta instalar nada mas.
es.WsjtxFalta=WSJT-X no esta instalado. FT8 y PSK funcionan sin el, pero FT4, JT65, JT9, Q65 y WSPR necesitan WSJT-X, un programa libre aparte (GPL-3.0) que no incluimos en nuestro paquete.
es.WsjtxDescargar=Descargar e instalar WSJT-X 2.7.0 ahora (34 MB, se verifica la huella SHA-256)
es.WsjtxDescargando=Descargando WSJT-X
es.WsjtxDescargandoSub=Del sitio oficial; se comprueba la integridad antes de ejecutarlo.
es.WsjtxFallo=No se pudo descargar o verificar WSJT-X. La instalacion de RadioAficionado continua; puedes instalarlo luego desde https://wsjt.sourceforge.io
es.EjecutarApp=Abrir RadioAficionado
en.CompEscritorio=Desktop application (required)
en.CompServicio=Local service (web panel, SDR, radio)
en.CompHamlib=Hamlib radio control
en.TareaIcono=Create a desktop shortcut
en.TareaAdif=Associate ADIF files (.adi, .adif) and sessions (.rasesion)
en.PaginaTemaTitulo=Visual theme
en.PaginaTemaSub=Choose how the application looks. You can change it later in Settings.
en.TemaAzul=Light blue (recommended)
en.TemaOscuro=Dark
en.TemaSuave=Easy on the eyes
en.TemaContraste=High contrast
en.TemaDalto=Colour-blind friendly
en.PaginaWsjtxTitulo=Advanced digital modes (WSJT-X)
en.WsjtxEncontrado=WSJT-X was found at:%n%1%nIt will be used for FT4, JT65, JT9, Q65 and WSPR. Nothing else to install.
en.WsjtxFalta=WSJT-X is not installed. FT8 and PSK work without it, but FT4, JT65, JT9, Q65 and WSPR need WSJT-X, a separate free program (GPL-3.0) that we do not bundle.
en.WsjtxDescargar=Download and install WSJT-X 2.7.0 now (34 MB, SHA-256 is verified)
en.WsjtxDescargando=Downloading WSJT-X
en.WsjtxDescargandoSub=From the official site; integrity is checked before running it.
en.WsjtxFallo=WSJT-X could not be downloaded or verified. RadioAficionado setup continues; you can install it later from https://wsjt.sourceforge.io
en.EjecutarApp=Open RadioAficionado

[Types]
Name: "completa"; Description: "{cm:CompEscritorio} + {cm:CompServicio}"
Name: "minima"; Description: "{cm:CompEscritorio}"
Name: "personalizada"; Description: "Custom"; Flags: iscustom

[Components]
Name: "escritorio"; Description: "{cm:CompEscritorio}"; Types: completa minima personalizada; Flags: fixed
Name: "servicio"; Description: "{cm:CompServicio}"; Types: completa
#ifexist "..\..\empaquetado\hamlib\rigctld.exe"
Name: "hamlib"; Description: "{cm:CompHamlib}"; Types: completa
#endif

[Tasks]
Name: "icono"; Description: "{cm:TareaIcono}"; Flags: unchecked
Name: "adif"; Description: "{cm:TareaAdif}"; Flags: unchecked

[Files]
Source: "{#CarpetaEscritorio}\*"; DestDir: "{app}"; Excludes: "*.pdb,*.db,*.db-shm,*.db-wal,logs\*"; Flags: recursesubdirs ignoreversion; Components: escritorio
Source: "{#CarpetaServicio}\*"; DestDir: "{app}\servicio"; Excludes: "*.pdb,*.db,*.db-shm,*.db-wal,logs\*,appsettings.Production.json"; Flags: recursesubdirs ignoreversion; Components: servicio
#ifexist "..\..\empaquetado\hamlib\rigctld.exe"
Source: "..\..\empaquetado\hamlib\*"; DestDir: "{app}\hamlib"; Flags: recursesubdirs ignoreversion; Components: hamlib
#endif
Source: "..\..\NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#NombreApp}"; Filename: "{app}\{#ExeApp}"
Name: "{group}\{cm:UninstallProgram,{#NombreApp}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#NombreApp}"; Filename: "{app}\{#ExeApp}"; Tasks: icono

[Registry]
Root: HKA; Subkey: "Software\Classes\.adi"; ValueType: string; ValueData: "RadioAficionado.Adif"; Flags: uninsdeletevalue; Tasks: adif
Root: HKA; Subkey: "Software\Classes\.adif"; ValueType: string; ValueData: "RadioAficionado.Adif"; Flags: uninsdeletevalue; Tasks: adif
Root: HKA; Subkey: "Software\Classes\.rasesion"; ValueType: string; ValueData: "RadioAficionado.Sesion"; Flags: uninsdeletevalue; Tasks: adif
Root: HKA; Subkey: "Software\Classes\RadioAficionado.Adif\shell\open\command"; ValueType: string; ValueData: """{app}\{#ExeApp}"" ""%1"""; Flags: uninsdeletekey; Tasks: adif
Root: HKA; Subkey: "Software\Classes\RadioAficionado.Sesion\shell\open\command"; ValueType: string; ValueData: """{app}\{#ExeApp}"" ""%1"""; Flags: uninsdeletekey; Tasks: adif

[Run]
Filename: "{app}\{#ExeApp}"; Description: "{cm:EjecutarApp}"; Flags: nowait postinstall skipifsilent

[Code]
var
  PaginaTema: TInputOptionWizardPage;
  PaginaWsjtx: TWizardPage;
  TextoWsjtx: TNewStaticText;
  CasillaWsjtx: TNewCheckBox;
  PaginaDescarga: TDownloadWizardPage;
  RutaWsjtx: String;

{ Busca jt9.exe en las carpetas habituales y en la clave de desinstalacion. }
function BuscarWsjtx(): String;
var
  Candidatos: array of String;
  I: Integer;
  Clave, Valor: String;
begin
  Result := '';
  SetArrayLength(Candidatos, 4);
  Candidatos[0] := 'C:\WSJT\wsjtx\bin';
  Candidatos[1] := ExpandConstant('{commonpf64}') + '\wsjtx\bin';
  Candidatos[2] := ExpandConstant('{commonpf32}') + '\wsjtx\bin';
  Candidatos[3] := ExpandConstant('{localappdata}') + '\Programs\wsjtx\bin';
  for I := 0 to GetArrayLength(Candidatos) - 1 do
    if FileExists(Candidatos[I] + '\jt9.exe') then
    begin
      Result := Candidatos[I];
      Exit;
    end;
  Clave := 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\WSJT-X_is1';
  if RegQueryStringValue(HKLM64, Clave, 'InstallLocation', Valor) or
     RegQueryStringValue(HKCU, Clave, 'InstallLocation', Valor) then
    if FileExists(RemoveBackslash(Valor) + '\bin\jt9.exe') then
      Result := RemoveBackslash(Valor) + '\bin';
end;

procedure InitializeWizard();
begin
  PaginaTema := CreateInputOptionPage(wpSelectTasks, CustomMessage('PaginaTemaTitulo'),
    CustomMessage('PaginaTemaSub'), '', True, False);
  PaginaTema.Add(CustomMessage('TemaAzul'));
  PaginaTema.Add(CustomMessage('TemaOscuro'));
  PaginaTema.Add(CustomMessage('TemaSuave'));
  PaginaTema.Add(CustomMessage('TemaContraste'));
  PaginaTema.Add(CustomMessage('TemaDalto'));
  PaginaTema.SelectedValueIndex := 0;

  RutaWsjtx := BuscarWsjtx();
  PaginaWsjtx := CreateCustomPage(PaginaTema.ID, CustomMessage('PaginaWsjtxTitulo'), '');
  TextoWsjtx := TNewStaticText.Create(PaginaWsjtx);
  TextoWsjtx.Parent := PaginaWsjtx.Surface;
  TextoWsjtx.WordWrap := True;
  TextoWsjtx.Width := PaginaWsjtx.SurfaceWidth;
  TextoWsjtx.AutoSize := True;
  if RutaWsjtx <> '' then
    TextoWsjtx.Caption := FmtMessage(CustomMessage('WsjtxEncontrado'), [RutaWsjtx])
  else
  begin
    TextoWsjtx.Caption := CustomMessage('WsjtxFalta');
    CasillaWsjtx := TNewCheckBox.Create(PaginaWsjtx);
    CasillaWsjtx.Parent := PaginaWsjtx.Surface;
    CasillaWsjtx.Top := TextoWsjtx.Top + TextoWsjtx.Height + ScaleY(16);
    CasillaWsjtx.Width := PaginaWsjtx.SurfaceWidth;
    CasillaWsjtx.Caption := CustomMessage('WsjtxDescargar');
    CasillaWsjtx.Checked := False; { consentimiento explicito: nunca marcada por defecto }
  end;
  PaginaDescarga := CreateDownloadPage(CustomMessage('WsjtxDescargando'),
    CustomMessage('WsjtxDescargandoSub'), nil);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Codigo: Integer;
begin
  Result := True;
  if (CurPageID = PaginaWsjtx.ID) and (RutaWsjtx = '') and Assigned(CasillaWsjtx) and CasillaWsjtx.Checked then
  begin
    PaginaDescarga.Clear;
    PaginaDescarga.Add('{#WsjtxUrl}', 'wsjtx-win64.exe', '{#WsjtxSha256}');
    PaginaDescarga.Show;
    try
      try
        PaginaDescarga.Download;
        { Se ejecuta el instalador OFICIAL de WSJT-X, con su propio asistente y licencia. }
        if Exec(ExpandConstant('{tmp}\wsjtx-win64.exe'), '', '', SW_SHOWNORMAL, ewWaitUntilTerminated, Codigo) then
          RutaWsjtx := BuscarWsjtx();
      except
        { Degradacion elegante (Art. 19): la instalacion de nuestra app continua. }
        MsgBox(CustomMessage('WsjtxFallo') + #13#10#13#10 + GetExceptionMessage, mbInformation, MB_OK);
      end;
    finally
      PaginaDescarga.Hide;
    end;
  end;
end;

{ Escribe la configuracion inicial (tema, idioma y ruta de WSJT-X) que la app lee en el primer arranque. }
procedure CurStepChanged(CurStep: TSetupStep);
var
  Temas: array[0..4] of String;
  Json, Ruta: String;
begin
  if CurStep = ssPostInstall then
  begin
    Temas[0] := 'azul-claro'; Temas[1] := 'oscuro'; Temas[2] := 'suave-calido';
    Temas[3] := 'contraste-oscuro'; Temas[4] := 'daltonismo-claro';
    Ruta := RutaWsjtx;
    StringChangeEx(Ruta, '\', '\\', True);
    Json := '{"tema":"' + Temas[PaginaTema.SelectedValueIndex] + '","idioma":"' + ActiveLanguage +
            '","wsjtxCarpetaBin":"' + Ruta + '"}';
    SaveStringToFile(ExpandConstant('{app}\instalacion.json'), Json, False);
  end;
end;
