#define AppVersion GetFileVersion("..\artifacts\win-x64\Qaltiq.exe")

[Setup]
AppId={{39B1E4F6-35C5-4534-BEBF-4F29DCCA1672}
AppName=Qaltiq
AppVersion={#AppVersion}
AppPublisher=Qaltiq
DefaultDirName={localappdata}\Programs\Qaltiq
UsePreviousAppDir=yes
UsePreviousTasks=no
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

[CustomMessages]
english.KeepPreferences=Keep my current Qaltiq settings
french.KeepPreferences=Conserver mes paramètres Qaltiq
english.PreferenceChoiceFailed=Qaltiq was installed, but Setup could not save your choice about the settings.
french.PreferenceChoiceFailed=Qaltiq a été installé, mais votre choix concernant les paramètres n'a pas pu être enregistré.

[Tasks]
Name: "keeppreferences"; Description: "{cm:KeepPreferences}"

[Files]
Source: "..\artifacts\win-x64\Qaltiq.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Qaltiq"; Filename: "{app}\Qaltiq.exe"

[Code]
procedure CurStepChanged(CurStep: TSetupStep);
var
  Workspace, PendingReset: String;
  Saved: Boolean;
begin
  if CurStep <> ssPostInstall then
    Exit;

  Workspace := ExpandConstant('{localappdata}\Qaltiq\workspace.json');
  PendingReset := ExpandConstant('{localappdata}\Qaltiq\reset-preferences');
  Saved := True;
  if WizardIsTaskSelected('keeppreferences') then
  begin
    if FileExists(PendingReset) then
      Saved := DeleteFile(PendingReset);
  end
  else if FileExists(Workspace) or FileExists(Workspace + '.bak') then
    Saved := SaveStringToFile(PendingReset, 'reset', False);

  if not Saved then
  begin
    Log('Could not save the Qaltiq preference choice.');
    SuppressibleMsgBox(CustomMessage('PreferenceChoiceFailed'), mbError, MB_OK, IDOK);
  end;
end;
