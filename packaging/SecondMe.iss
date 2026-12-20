#define Repo "https://github.com/gmll-star/SecondMe"
[Setup]
AppId={{E66221DB-87B1-4696-A39A-7B90CFFB910D}
AppName=Second Me
AppVersion={#Version}
AppPublisher=gmll-star
AppPublisherURL={#Repo}
AppSupportURL={#Repo}/issues
AppUpdatesURL={#Repo}/releases
DefaultDirName={localappdata}\Programs\SecondMe
DefaultGroupName=Second Me
DisableProgramGroupPage=yes
AllowNoIcons=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.16299
UninstallDisplayIcon={app}\SecondMe.exe
SetupIconFile=SecondMe.ico
OutputBaseFilename=SecondMe-{#Version}-windows-x64-setup
OutputDir=..\dist
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
VersionInfoVersion={#FileVersion}
VersionInfoProductVersion={#FileVersion}
VersionInfoProductTextVersion={#Version}
CloseApplications=no

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; Flags: unchecked

[Files]
Source: "..\dist\app\SecondMe.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\PRIVACY.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Second Me"; Filename: "{app}\SecondMe.exe"; Check: not WizardNoIcons
Name: "{userdesktop}\Second Me"; Filename: "{app}\SecondMe.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\SecondMe.exe"; Description: "启动 Second Me"; Flags: postinstall nowait skipifsilent

[Messages]
SetupWindowTitle=安装 %1
UninstallAppFullTitle=卸载 %1
ButtonBack=上一步(&B)
ButtonNext=下一步(&N)
ButtonInstall=安装(&I)
ButtonCancel=取消
ButtonFinish=完成(&F)
ButtonWizardBrowse=浏览(&B)…
WizardSelectDir=安装位置
SelectDirDesc=将 [name] 安装到哪里？
SelectDirLabel3=安装程序将把 [name] 安装到下列文件夹。
SelectDirBrowseLabel=点击“下一步”继续，或点击“浏览”选择其他文件夹。
WizardSelectTasks=快捷方式
SelectTasksDesc=选择安装选项
SelectTasksLabel2=安装后可从开始菜单打开 [name]。打开后点击“开始记录”才会开始采集前台活动。
WizardReady=准备安装
ReadyLabel1=现在可以安装 [name]。
ReadyLabel2a=点击“安装”继续，或点击“上一步”检查设置。
ReadyLabel2b=点击“安装”继续。
ReadyMemoDir=安装目录
ReadyMemoTasks=附加选项
WizardPreparing=正在准备安装
WizardInstalling=正在安装
InstallingLabel=正在安装 [name]，请稍候。
StatusCreateDirs=正在创建目录…
StatusExtractFiles=正在解压文件…
StatusCreateIcons=正在创建快捷方式…
StatusSavingUninstall=正在保存卸载信息…
StatusRunProgram=正在完成安装…
FinishedHeadingLabel=[name] 安装完成
FinishedLabel=可以从开始菜单打开 [name]。首次使用请先确认文件记录范围。
ConfirmUninstall=确定卸载 %1 吗？本机历史记录和设置将保留。
WizardUninstalling=正在卸载
UninstalledAll=已卸载 %1。历史记录和设置保留在本机。

[Code]
function InitializeSetup(): Boolean;
var
  Release: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release) and (Release >= 528040);
  if not Result then
    MsgBox('请先安装 .NET Framework 4.8 或更高版本。', mbError, MB_OK);
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Command: String;
  RunKey: String;
begin
  if Step <> usPostUninstall then exit;
  RunKey := 'Software\Microsoft\Windows\CurrentVersion\Run';
  if RegQueryStringValue(HKCU, RunKey, 'SecondMe', Command) and
     (CompareText(Command, ExpandConstant('"{app}\SecondMe.exe" --startup')) = 0) then
    RegDeleteValue(HKCU, RunKey, 'SecondMe');
end;
