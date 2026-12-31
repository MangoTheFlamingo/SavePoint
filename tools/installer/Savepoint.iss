#ifndef AppRelease
  #error Build with tools\Build-Installer.ps1
#endif
#define Home "https://github.com/MangoTheFlamingo/SavePoint"

[Setup]
; Keep this ID and the install location stable across upgrades.
AppId={{C649BE59-6E33-447C-A0FD-151AE3C25794}
AppName=SAVEPOINT
AppVersion={#AppRelease}
AppVerName=SAVEPOINT {#AppRelease}
AppPublisher=SAVEPOINT
AppPublisherURL={#Home}
AppSupportURL={#Home}/issues
AppUpdatesURL={#Home}/releases/latest
VersionInfoVersion={#AppRelease}.0
VersionInfoDescription=SAVEPOINT for Windows x64
VersionInfoProductName=SAVEPOINT
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
MinVersion=10.0
DefaultDirName={localappdata}\Programs\SAVEPOINT
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableWelcomePage=no
DisableReadyPage=yes
UsePreviousAppDir=yes
RestartApplications=no
UninstallDisplayIcon={app}\Savepoint.exe
UninstallDisplayName=SAVEPOINT
SetupIconFile=..\..\ui\assets\savepoint.ico
WizardStyle=modern dynamic
WizardImageFile=day.png
WizardImageFileDynamicDark=night.png
WizardSmallImageFile=
OutputDir=..\..\dist\v{#AppRelease}
OutputBaseFilename=SAVEPOINT-Setup-Windows-x64
; The published executable already contains compressed .NET assemblies.
Compression=none
SetupLogging=no

[Messages]
WelcomeLabel1=Install SAVEPOINT
WelcomeLabel2=Version {#AppRelease}   /   Windows x64%n%nSetup adds SAVEPOINT to the Start menu for your Windows account.%n%nYou’ll need Git for Windows and Microsoft Edge WebView2. If either is missing, SAVEPOINT will offer a download link when you open it.
ClickNext=Click Install to continue.
ButtonNext=&Install
FinishedHeadingLabel=SAVEPOINT is ready
FinishedLabel=Open SAVEPOINT from the Start menu. Try the practice project or press Ctrl+O to open a local Git project.
FinishedLabelNoIcons=Try the practice project or press Ctrl+O to open a local Git project.

[Files]
Source: "..\..\dist\v{#AppRelease}\SAVEPOINT-Windows-x64.exe"; DestDir: "{app}"; DestName: "Savepoint.exe"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\SAVEPOINT"; Filename: "{app}\Savepoint.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\SAVEPOINT"; Filename: "{app}\Savepoint.exe"; WorkingDir: "{app}"; Check: CreateDesktopShortcut

[Run]
Filename: "{app}\Savepoint.exe"; WorkingDir: "{app}"; Description: "Open SAVEPOINT"; Flags: postinstall nowait skipifsilent

[Code]
var
  DesktopOption: TNewCheckBox;

procedure InitializeWizard;
begin
  DesktopOption := TNewCheckBox.Create(WizardForm);
  DesktopOption.Parent := WizardForm.WelcomePage;
  DesktopOption.Caption := 'Create a &desktop shortcut';
  DesktopOption.Left := WizardForm.WelcomeLabel2.Left;
  DesktopOption.Width := WizardForm.WelcomeLabel2.Width;
  DesktopOption.Height := ScaleY(24);
  DesktopOption.Top := WizardForm.WelcomePage.ClientHeight - ScaleY(78);
  DesktopOption.Checked := ExpandConstant('{param:desktop|0}') = '1';
end;

function CreateDesktopShortcut: Boolean;
begin
  Result := DesktopOption.Checked;
end;
