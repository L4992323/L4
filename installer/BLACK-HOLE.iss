; Instalador do launcher BLACK HOLE (site + HIDRA Optimizer + HIDRA CORE + HIDRA Ant Cheater).
; Instala só para o usuário, sem pedir administrador. Gerado por build.ps1.
#ifndef Version
  #define Version "1.0.0"
#endif
#ifndef DistDir
  #error "Passe /DDistDir=<pasta publicada>"
#endif
#ifndef OutDir
  #define OutDir "."
#endif

#define MyAppName "BLACK HOLE"
#define MyExe "BlackHole.exe"

[Setup]
; AppId fixo: é como o Windows reconhece o mesmo programa numa atualização. NÃO mudar.
AppId={{5B7E2C41-9A3D-4F6E-8C12-7D0B4E9A3F58}
AppName={#MyAppName}
AppVersion={#Version}
AppVerName={#MyAppName} {#Version}
AppPublisher=BLACK HOLE
AppPublisherURL=https://blackholecup.com.br
AppSupportURL=https://blackholecup.com.br
VersionInfoVersion={#Version}
VersionInfoCompany=BLACK HOLE
VersionInfoProductName={#MyAppName}
DefaultDirName={localappdata}\Programs\BLACK HOLE
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableWelcomePage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
OutputDir={#OutDir}
OutputBaseFilename=BLACK-HOLE-Setup-{#Version}
SetupIconFile=..\src\Assets\app.ico
UninstallDisplayIcon={app}\{#MyExe}
UninstallDisplayName={#MyAppName}
Compression=lzma2/max
SolidCompression=yes
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "Criar atalho na Área de Trabalho"; GroupDescription: "Atalhos:"

[Files]
Source: "{#DistDir}\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{userprograms}\{#MyAppName}"; Filename: "{app}\{#MyExe}"
Name: "{userdesktop}\{#MyAppName}"; Filename: "{app}\{#MyExe}"; Tasks: desktopicon

[Registry]
; Os apps HIDRA acham o launcher por aqui para abrir por ele (como o Riot Client).
Root: HKCU; Subkey: "Software\BLACK HOLE\Launcher"; ValueType: string; ValueName: "Path"; ValueData: "{app}\{#MyExe}"; Flags: uninsdeletekey

[Run]
Filename: "{app}\{#MyExe}"; Description: "Abrir o BLACK HOLE agora"; Flags: postinstall nowait skipifsilent

[UninstallDelete]
; Login do site e downloads temporários do launcher (os apps instalados ficam).
Type: filesandordirs; Name: "{localappdata}\BlackHoleLauncher"
; Atalhos "BLACK HOLE\<app>" que o launcher cria no Menu Iniciar.
Type: filesandordirs; Name: "{userprograms}\BLACK HOLE"
