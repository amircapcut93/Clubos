; ClubOS (ALPHA FITNESS GYM) — Modular Windows Installer Script (Inno Setup 6)

#define MyAppName "ALPHA FITNESS GYM - ClubOS"
#define MyAppShortName "ALPHA FITNESS GYM"
#define MyAppVersion "4.0.0"
#define MyAppPublisher "ALPHA FITNESS GYM (@alpha_gymmmm)"
#define MyAppURL "https://github.com/amircapcut93/Clubos"
#define MyAppExeName "ClubOS.Desktop.exe"

[Setup]
AppId={{A7F2E91C-4B8D-4C6E-9A12-ALPHA84CLUBOS}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
DefaultDirName=C:\ALPHA-ClubOS
DefaultGroupName={#MyAppShortName}
AllowNoIcons=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=Output
OutputBaseFilename=ClubOS_AlphaFitness_Setup
SetupIconFile=..\src\ClubOS.Desktop\Assets\alpha-icon.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2/normal
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create Desktop shortcut (ALPHA FITNESS GYM)"; GroupDescription: "Shortcuts:"
Name: "demoicon"; Description: "Create Demo Mode Desktop shortcut (--demo-inmemory)"; GroupDescription: "Shortcuts:"; Flags: unchecked

[Files]
; Modular application binaries (excluding user-customizable config files handled below)
Source: "..\publish\ClubOS-App\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Excludes: "appsettings.json,appsettings.Local.json,wwwroot-react\custom\modules.json,wwwroot-react\custom\custom.css"

; Preserve user-editable configuration and UI customization files across upgrades
Source: "..\publish\ClubOS-App\appsettings.json"; DestDir: "{app}"; Flags: onlyifdoesntexist
Source: "..\publish\ClubOS-App\wwwroot-react\custom\modules.json"; DestDir: "{app}\wwwroot-react\custom"; Flags: onlyifdoesntexist
Source: "..\publish\ClubOS-App\wwwroot-react\custom\custom.css"; DestDir: "{app}\wwwroot-react\custom"; Flags: onlyifdoesntexist

; Persian customization guide included right inside the installed folder
Source: "HOW_TO_CUSTOMIZE_FA.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppShortName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"
Name: "{group}\{#MyAppShortName} (Demo Mode)"; Filename: "{app}\{#MyAppExeName}"; Parameters: "--demo-inmemory"; IconFilename: "{app}\{#MyAppExeName}"
Name: "{group}\Customization Guide (FA)"; Filename: "{app}\HOW_TO_CUSTOMIZE_FA.md"
Name: "{group}\Uninstall {#MyAppShortName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppShortName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"; Tasks: desktopicon
Name: "{autodesktop}\{#MyAppShortName} (Demo)"; Filename: "{app}\{#MyAppExeName}"; Parameters: "--demo-inmemory"; IconFilename: "{app}\{#MyAppExeName}"; Tasks: demoicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Parameters: "--demo-inmemory"; Description: "Launch ALPHA FITNESS GYM (Demo Mode)"; Flags: nowait postinstall skipifsilent unchecked
