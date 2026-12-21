; Inno Setup script for Awam (Awa Task Manager).
; Build: ISCC.exe installer\Awam.iss /DAwamExe=artifacts\publish-win-x64\Awam.exe /DAwamVersion=0.23.6

#ifndef AwamVersion
#define AwamVersion "0.23.6"
#endif
#ifndef AwamExe
#define AwamExe "..\artifacts\publish-v0207-aot\Awam.exe"
#endif

[Setup]
AppId={{6F2D4C1A-8C5E-4E63-A21D-5A9B3C7E4F10}
AppName=Awam
AppVerName=Awam {#AwamVersion}
AppPublisher=Awam
AppPublisherURL=https://github.com/mrsealhh/awam
AppSupportURL=https://github.com/mrsealhh/awam/issues
AppUpdatesURL=https://github.com/mrsealhh/awam/releases
DefaultDirName={autopf}\Awam
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
AllowNoIcons=yes
OutputDir=..\artifacts
OutputBaseFilename=Awam-Setup
SetupIconFile=..\src\Awam.App\Assets\awam.ico
UninstallDisplayIcon={app}\Awam.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=no
VersionInfoVersion={#AwamVersion}.0
VersionInfoProductName=Awam
VersionInfoProductVersion={#AwamVersion}.0
VersionInfoCompany=Awam
VersionInfoDescription=Awam (Awa Task Manager) installer
VersionInfoCopyright=Awam

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#AwamExe}"; DestDir: "{app}"; DestName: "Awam.exe"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; DestName: "THIRD-PARTY-NOTICES.md"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Awam"; Filename: "{app}\Awam.exe"; WorkingDir: "{app}"; IconFilename: "{app}\Awam.exe"
Name: "{autodesktop}\Awam"; Filename: "{app}\Awam.exe"; WorkingDir: "{app}"; IconFilename: "{app}\Awam.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Awam.exe"; Description: "{cm:LaunchProgram,Awam}"; Flags: nowait postinstall skipifsilent
