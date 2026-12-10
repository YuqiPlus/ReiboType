#define AppName "ReiboType"
#define AppExe "ReiboType.exe"
#define AppVersion GetStringFileInfo(AddBackslash(SourcePath) + AppExe, "ProductVersion")

[Setup]
AppId={{A781BE05-A9B8-491E-9CB7-9F2E70863EF7}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=YuqiPlus
AppPublisherURL=https://github.com/YuqiPlus/ReiboType
AppSupportURL=https://github.com/YuqiPlus/ReiboType/issues
AppUpdatesURL=https://github.com/YuqiPlus/ReiboType/releases/latest
DefaultDirName={localappdata}\Programs\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
UninstallDisplayIcon={app}\{#AppExe}
SetupIconFile=..\assets\ReiboType.ico
OutputDir=releases
OutputBaseFilename={#AppName}-v{#AppVersion}-windows-setup
VersionInfoVersion={#AppVersion}
VersionInfoProductName={#AppName}
WizardStyle=modern
Compression=lzma2
SolidCompression=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\assets\Pinyin.LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\assets\JapaneseReadings.LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\material-template.json"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"
Name: "{userdesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
