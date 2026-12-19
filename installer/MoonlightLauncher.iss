; Instalador do Moonlight Launcher (Inno Setup 6) - o assistente branco: idioma, pasta, atalho e "Abrir o launcher".
; O GitHub Actions compila este arquivo sozinho (veja .github/workflows/build-windows.yml) e gera MoonlightLauncher-Setup.exe.
; Para compilar na mão: instale o Inno Setup e rode  ISCC.exe /DExePath=...\MoonlightLauncher.exe /DIconPath=...\icon.ico MoonlightLauncher.iss

#ifndef AppVersion
  #define AppVersion "1.10.2"
#endif
#ifndef ExePath
  #define ExePath "..\publish\MoonlightLauncher.exe"
#endif
#ifndef IconPath
  #define IconPath "..\Assets\icon.ico"
#endif
#ifndef OutDir
  #define OutDir "..\installer-out"
#endif

[Setup]
AppId={{6F1B3E52-7C41-4B8A-9D2E-5A0C8B14E7A3}
AppName=Moonlight Launcher
AppVersion={#AppVersion}
AppVerName=Moonlight Launcher {#AppVersion}
AppPublisher=Moonlight
; Instala só para a sua conta, numa pasta normal e visível (sem pedir senha de administrador).
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\Moonlight Launcher
DefaultGroupName=Moonlight Launcher
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\MoonlightLauncher.exe
UninstallDisplayName=Moonlight Launcher
SetupIconFile={#IconPath}
OutputDir={#OutDir}
OutputBaseFilename=MoonlightLauncher-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
; Pergunta o idioma logo na abertura.
ShowLanguageDialog=yes
UsePreviousLanguage=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[CustomMessages]
brazilianportuguese.DesktopIcon=Criar um atalho na área de trabalho
brazilianportuguese.LaunchApp=Abrir o Moonlight Launcher
english.DesktopIcon=Create a desktop shortcut
english.LaunchApp=Open Moonlight Launcher
spanish.DesktopIcon=Crear un acceso directo en el escritorio
spanish.LaunchApp=Abrir Moonlight Launcher

[Tasks]
; Já vem marcado: quem não quiser desmarca na hora.
Name: "desktopicon"; Description: "{cm:DesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#ExePath}"; DestDir: "{app}"; DestName: "MoonlightLauncher.exe"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Moonlight Launcher"; Filename: "{app}\MoonlightLauncher.exe"
Name: "{autodesktop}\Moonlight Launcher"; Filename: "{app}\MoonlightLauncher.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\MoonlightLauncher.exe"; Description: "{cm:LaunchApp}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; Só apaga os arquivos do programa (inclusive restos de atualização). Seus mundos e seu .minecraft NÃO são mexidos.
Type: filesandordirs; Name: "{app}"

[Code]
// Deixa um bilhetinho para o launcher saber se a pessoa quis o atalho (assim ele não cria outro por conta própria).
procedure CurStepChanged(CurStep: TSetupStep);
var
  Dir, Valor: String;
begin
  if CurStep = ssPostInstall then
  begin
    Dir := ExpandConstant('{userappdata}\MoonlightLauncher');
    ForceDirectories(Dir);
    if WizardIsTaskSelected('desktopicon') then Valor := 'atalho=1' else Valor := 'atalho=0';
    SaveStringToFile(Dir + '\install-choice.txt', Valor + #13#10, False);
  end;
end;
