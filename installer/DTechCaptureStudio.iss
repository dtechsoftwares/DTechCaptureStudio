; Per-user setup for DTECH CAPTURE STUDIO (Inno Setup 6).
; Built by build/package.ps1:  ISCC /DAppVersion=1.2.3 /DSourceDir=<publish folder> /DOutputDir=<folder> DTechCaptureStudio.iss
;
; Installs to %LocalAppData%\Programs\DTechCaptureStudio without administrator rights, so the in-app updater
; can replace the files later without a UAC prompt. Settings, the library database and recordings live
; elsewhere and are never removed by uninstall.

#ifndef AppVersion
  #error AppVersion must be defined (/DAppVersion=1.2.3)
#endif
#ifndef SourceDir
  #error SourceDir must be defined (/DSourceDir=path to the published app)
#endif
#ifndef FileVersion
  ; Windows file versions are numeric only, so "1.2.0-beta.1" is shown as 1.2.0 here.
  #define FileVersion AppVersion
#endif
#ifndef OutputDir
  #define OutputDir "..\artifacts"
#endif

#define AppName "DTECH CAPTURE STUDIO"
#define AppExe "DTechCaptureStudio.exe"

[Setup]
; Must match InstalledAppRegistration.SetupAppId in the app.
AppId={{B3013764-0E0C-44C5-A621-8622A3E6D8AD}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=DTech Softwares
AppCopyright=© 2026 DTech Softwares
VersionInfoVersion={#FileVersion}
VersionInfoCompany=DTech Softwares
VersionInfoProductName={#AppName}
DefaultDirName={userpf}\DTechCaptureStudio
DisableDirPage=yes
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Windows 10 22H2 (build 19045) or later.
MinVersion=10.0.19045
OutputDir={#OutputDir}
OutputBaseFilename=DTechCaptureStudio-{#AppVersion}-setup-win-x64
SetupIconFile=..\src\DTechCaptureStudio.App\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{userdesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; Folders left by the in-app updater (previous version kept for rollback). App files only, never user data.
Type: filesandordirs; Name: "{app}.previous"
Type: filesandordirs; Name: "{app}.staging"
Type: filesandordirs; Name: "{app}.failed"
