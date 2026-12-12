#define AppVersion GetFileVersion("..\artifacts\win-x64\Qaltiq.exe")

[Setup]
AppId={{39B1E4F6-35C5-4534-BEBF-4F29DCCA1672}
AppName=Qaltiq
AppVersion={#AppVersion}
AppPublisher=Qaltiq
DefaultDirName={localappdata}\Programs\Qaltiq
DefaultGroupName=Qaltiq
UninstallDisplayIcon={app}\Qaltiq.exe
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
DisableProgramGroupPage=yes
OutputDir=..\artifacts\installer
OutputBaseFilename=Qaltiq-Setup
SetupIconFile=..\assets\branding\qaltiq.ico
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"

[Files]
Source: "..\artifacts\win-x64\Qaltiq.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Qaltiq"; Filename: "{app}\Qaltiq.exe"
