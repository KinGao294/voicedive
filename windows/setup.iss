; The installer: for one user, without administrator rights. Built by windows/ci.sh package with the finished app in the folder Files.
#ifndef Files
  #define Files "..\app"
#endif
#ifndef Version
  #define Version "0.0.0"
#endif
[Setup]
AppId={{7B0C0E5B-3C0E-4C0B-9E0A-56449D1F2A71}
AppName=VoiceDive
AppVersion={#Version}
AppPublisher=VoiceDive
AppPublisherURL=https://github.com/KinGao294/voicedive
DefaultDirName={localappdata}\Programs\VoiceDive
DisableProgramGroupPage=yes
DisableDirPage=yes
DisableReadyPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir=..\out
OutputBaseFilename=VoiceDive-{#Version}-Windows-Setup
SetupIconFile=App\VoiceDive.ico
UninstallDisplayIcon={app}\VoiceDive.exe
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
CloseApplications=force
RestartApplications=no
ShowLanguageDialog=no
[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
; Not part of Inno Setup itself; ci.sh fetches it from the same project.
#if FileExists(AddBackslash(SourcePath) + "ChineseSimplified.isl")
Name: "zh"; MessagesFile: "ChineseSimplified.isl"
#endif
[InstallDelete]
Type: files; Name: "{app}\*.dll"
Type: filesandordirs; Name: "{app}\model"
[Files]
Source: "{#Files}\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion
[Icons]
Name: "{userprograms}\VoiceDive"; Filename: "{app}\VoiceDive.exe"; AppUserModelID: "VoiceDive.App"
Name: "{userdesktop}\VoiceDive"; Filename: "{app}\VoiceDive.exe"; AppUserModelID: "VoiceDive.App"
[Run]
Filename: "{app}\VoiceDive.exe"; Flags: nowait postinstall skipifsilent; Description: "{cm:LaunchProgram,VoiceDive}"
