#define ProductName "电极帽缺陷检测"
#define BatchRoot SourcePath + "\.."
[Setup]
AppId={{E38CA144-9F6A-4980-BB09-AC7CB6FB3030}
AppName={#ProductName}
AppVersion=2026.10.23.6
AppVerName={#ProductName} RC06 完整软件
VersionInfoVersion=2026.10.23.6
DefaultDirName={autopf}\ElectrodeDet
DefaultGroupName={#ProductName}
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
SetupArchitecture=x64
MinVersion=10.0.17763
OutputDir={#BatchRoot}\Output
OutputBaseFilename=电极帽缺陷检测_Setup
Compression=lzma2/normal
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\App\电极帽缺陷检测.exe
AppMutex=Global\VisionBasedLaser_LaserRemoveGlue
CloseApplications=no
RestartApplications=no
SetupLogging=yes
UsePreviousAppDir=yes
DisableDirPage=no
Uninstallable=yes

[Languages]
Name: "chinesesimp"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; Flags: checkedonce

[Dirs]
Name: "{commonappdata}\ElectrodeDet"; Permissions: users-modify; Flags: uninsneveruninstall
Name: "{commonappdata}\ElectrodeDet\Logs\Launcher"; Permissions: users-modify; Flags: uninsneveruninstall
Name: "{commonappdata}\ElectrodeDet\Logs\Installer"; Permissions: users-modify; Flags: uninsneveruninstall

[Files]
Source: "{#BatchRoot}\Input\Prerequisites\Configure-Runtime.ps1"; Flags: dontcopy
Source: "{#BatchRoot}\Input\Prerequisites\RuntimeSupport.ps1"; Flags: dontcopy
Source: "{#BatchRoot}\Input\Prerequisites\RuntimeDetection.ps1"; Flags: dontcopy
Source: "{#BatchRoot}\Input\Prerequisites\GPU50-runtime-lock.json"; Flags: dontcopy
Source: "{#BatchRoot}\Input\Prerequisites\SdkProbe.exe"; Flags: dontcopy
Source: "{#BatchRoot}\Input\Prerequisites\Mvs-required-exports.txt"; Flags: dontcopy
Source: "{#BatchRoot}\Input\Maintenance\InstallLifecycle.ps1"; Flags: dontcopy
Source: "{#BatchRoot}\Input\Maintenance\ReleaseFunctions.ps1"; Flags: dontcopy
Source: "{#BatchRoot}\Input\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs solidbreak; Excludes: "RuntimePaths.json"

[Icons]
Name: "{group}\{#ProductName}"; Filename: "{app}\Launch.cmd"; WorkingDir: "{app}\App"; IconFilename: "{app}\App\电极帽缺陷检测.exe"
Name: "{commondesktop}\{#ProductName}"; Filename: "{app}\Launch.cmd"; WorkingDir: "{app}\App"; IconFilename: "{app}\App\电极帽缺陷检测.exe"; Tasks: desktopicon

[UninstallDelete]
Type: files; Name: "{app}\RuntimePaths.json"
Type: files; Name: "{app}\RuntimePaths.json.bak"
Type: files; Name: "{app}\RuntimePaths.json.new"
Type: files; Name: "{app}\update-in-progress.json"
Type: filesandordirs; Name: "{app}\.ElectrodeDetUpdate"

[Code]
var
  RuntimePage: TInputQueryWizardPage;
  CandidatePage: TInputOptionWizardPage;
  InstallValidated: Boolean;
  TransactionPrepared: Boolean;
  TransactionReport: String;

function Quote(Value: String): String;
begin
  if Pos('"', Value) > 0 then RaiseException('路径不得包含引号');
  // Avoid trailing backslash before a quoted argument's closing quote.
  if (Length(Value) > 3) and (Value[Length(Value)] = '\') then Delete(Value, Length(Value), 1);
  Result := '"' + Value + '"';
end;

procedure InitializeWizard;
var Previous: AnsiString; PreviousDir: String;
begin
  CandidatePage := CreateInputOptionPage(wpSelectDir, '工作VPP与已有设置', '完整安装软件，复用本机已经配置的厂商环境和授权。',
    '首次升级请应用本轮指定LD.vpp。旧工作文件保留并备份配置；修复安装可保留已经调过参数的RC06工作文件。没有配置的新机自动初始化本轮VPP与业务参数，设备需按实物绑定。', False, False);
  CandidatePage.Add('应用本轮指定LD.vpp基线，并切换实际工作路径（保留旧文件）');
  if not RegQueryStringValue(HKLM64, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{E38CA144-9F6A-4980-BB09-AC7CB6FB3030}_is1', 'InstallLocation', PreviousDir) then PreviousDir := ExpandConstant('{autopf}\ElectrodeDet');
  LoadStringFromFile(PreviousDir + '\Release.json', Previous);
  CandidatePage.Values[0] := Pos('20261023_50Series_RC06_Installer', Previous) = 0;
  if ExpandConstant('{param:APPLYBASELINE|}') = '1' then CandidatePage.Values[0] := True;
  if ExpandConstant('{param:APPLYBASELINE|}') = '0' then CandidatePage.Values[0] := False;
  RuntimePage := CreateInputQueryPage(CandidatePage.ID, '已配置的GPU / MVS运行库', '留空自动识别，或填写本机厂商运行库实际路径。无需重复安装prerequisites。',
    'CUDA12.8、cuDNN9.14 CUDA12按哈希检查；MVS x64 4.8.x按厂家签名、实际加载和封装导出接口检查。HALCON原生库不作为当前A/B流程必需项。');
  RuntimePage.Add('CUDA 根目录（可留空）：', False);
  RuntimePage.Add('cuDNN DLL 目录（可留空）：', False);
  RuntimePage.Add('MVS x64原生DLL目录（可留空）：', False);
  RuntimePage.Values[2] := ExpandConstant('{param:MVSBIN|}');
  RuntimePage.Values[0] := ExpandConstant('{param:CUDAROOT|}');
  RuntimePage.Values[1] := ExpandConstant('{param:CUDNNBIN|}');
end;

function RunConfiguration(Apply: Boolean; ReportDir: String; var ExitCode: Integer): Boolean;
var ScriptPath, Args: String;
begin
  if Apply then ScriptPath := ExpandConstant('{app}\Prerequisites\Configure-Runtime.ps1')
  else ScriptPath := ExpandConstant('{tmp}\Configure-Runtime.ps1');
  Args := '-NoLogo -NoProfile -ExecutionPolicy Bypass -File ' + Quote(ScriptPath) +
    ' -InstallRoot ' + Quote(ExpandConstant('{app}')) + ' -ReportDirectory ' + Quote(ReportDir);
  if RuntimePage.Values[0] <> '' then Args := Args + ' -CudaRoot ' + Quote(RuntimePage.Values[0]);
  if RuntimePage.Values[1] <> '' then Args := Args + ' -CudnnBin ' + Quote(RuntimePage.Values[1]);
  if RuntimePage.Values[2] <> '' then Args := Args + ' -MvsBin ' + Quote(RuntimePage.Values[2]);
  if Apply then Args := Args + ' -Apply';
  Result := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'), Args, '', SW_HIDE, ewWaitUntilTerminated, ExitCode);
end;

function RunLifecycle(Action: String; var ExitCode: Integer): Boolean;
var ScriptPath, Args, DataRoot: String;
begin
  if (Action = 'Begin') or (Action = 'Rollback') then ScriptPath := ExpandConstant('{tmp}\InstallLifecycle.ps1')
  else ScriptPath := ExpandConstant('{app}\Maintenance\InstallLifecycle.ps1');
  Args := '-NoLogo -NoProfile -ExecutionPolicy Bypass -File ' + Quote(ScriptPath) +
    ' -Action ' + Action + ' -InstallRoot ' + Quote(ExpandConstant('{app}')) +
    ' -ReportDirectory ' + Quote(TransactionReport);
  DataRoot := ExpandConstant('{param:AUDITDATAROOT|}');
  if DataRoot <> '' then Args := Args + ' -DataRoot ' + Quote(DataRoot);
  if CandidatePage.Values[0] then Args := Args + ' -ApplyBaseline';
  Result := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'), Args, '', SW_HIDE, ewWaitUntilTerminated, ExitCode);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var Code: Integer; Summary: AnsiString; PrecheckReport: String;
begin
  Result := '';
  PrecheckReport := ExpandConstant('{commonappdata}\ElectrodeDet\Logs\Installer\precheck_') + GetDateTimeString('yyyymmdd_hhnnss', '-', ':');
  if CheckForMutexes('Global\VisionBasedLaser_LaserRemoveGlue') then begin
    Result := '检测程序仍在运行。请正常退出后重试。'; Exit;
  end;
  ExtractTemporaryFile('Configure-Runtime.ps1');
  ExtractTemporaryFile('RuntimeSupport.ps1');
  ExtractTemporaryFile('RuntimeDetection.ps1');
  ExtractTemporaryFile('SdkProbe.exe');
  ExtractTemporaryFile('Mvs-required-exports.txt');
  ExtractTemporaryFile('GPU50-runtime-lock.json');
  ExtractTemporaryFile('InstallLifecycle.ps1');
  ExtractTemporaryFile('ReleaseFunctions.ps1');
  WizardForm.StatusLabel.Caption := '正在检测环境并校验 GPU 组件，请稍候…';
  if not RunConfiguration(False, PrecheckReport, Code) then
    Result := '无法启动 Windows PowerShell 环境检查。'
  else if Code <> 0 then begin
    LoadStringFromFile(PrecheckReport + '\dependency-summary.txt', Summary);
    Result := '环境检查未通过。请补齐匹配的厂商组件后重试。报告：' + PrecheckReport + #13#10 + Summary;
    if Code = 1 then Result := Result + #13#10 + '检查脚本执行失败，查看安装日志和 configure-error.txt。';
  end;
  if Result = '' then begin
    TransactionReport := PrecheckReport + '_transaction';
    if not RunLifecycle('Begin', Code) then Result := '无法备份旧软件和参数。'
    else if Code <> 0 then Result := '安装前备份或旧文件检查失败，请查看：' + TransactionReport
    else TransactionPrepared := True;
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var Code, RestoreCode: Integer; ReportDir: String;
begin
  if CurStep = ssPostInstall then begin
    InstallValidated := False;
    ReportDir := ExpandConstant('{commonappdata}\ElectrodeDet\Logs\Installer\') + GetDateTimeString('yyyymmdd_hhnnss', '-', ':');
    Code := 1;
    if not RunConfiguration(True, ReportDir, Code) then Code := 1;
    if Code = 0 then begin
      if not RunLifecycle('Finish', Code) then Code := 1;
    end;
    if Code <> 0 then begin
      if not RunLifecycle('Rollback', RestoreCode) then RaiseException('验证失败，自动恢复未能启动。请保留备份和报告：' + TransactionReport);
      if RestoreCode <> 0 then RaiseException('验证失败，自动恢复受阻。请保留备份和报告：' + TransactionReport);
      TransactionPrepared := False;
      RaiseException('安装后验证失败，本次软件和参数变更已恢复。报告：' + TransactionReport);
    end;
    TransactionPrepared := False;
    InstallValidated := True;
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var I: Integer; Path: String;
begin
  Result := True;
  if CurPageID = wpSelectDir then begin
    Path := ExpandConstant('{app}');
    for I := 1 to Length(Path) do if Ord(Path[I]) > 127 then begin
      MsgBox('本批次请使用默认Program Files或英文安装目录。', mbError, MB_OK);
      Result := False; Exit;
    end;
  end;
end;

function GetCustomSetupExitCode: Integer;
begin
  if InstallValidated then Result := 0 else Result := 10;
end;

procedure DeinitializeSetup;
var Code: Integer;
begin
  if TransactionPrepared and not InstallValidated then begin
    if RunLifecycle('Rollback', Code) then begin
      if Code <> 0 then Log('Unfinished install recovery failed. Preserve transaction: ' + TransactionReport)
      else Log('Unfinished install recovered. Transaction: ' + TransactionReport);
    end else Log('Unable to start unfinished install recovery: ' + TransactionReport);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var Code: Integer; Args: String;
begin
  if CurUninstallStep = usUninstall then begin
    if CheckForMutexes('Global\VisionBasedLaser_LaserRemoveGlue') then RaiseException('请正常退出检测程序/更新工具后再卸载。');
    Args := '-NoProfile -ExecutionPolicy Bypass -File ' + Quote(ExpandConstant('{app}\Maintenance\Remove-ManagedFiles.ps1')) + ' -InstallRoot ' + Quote(ExpandConstant('{app}'));
    if not Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'), Args, '', SW_HIDE, ewWaitUntilTerminated, Code) then RaiseException('无法清理安装器管理的更新文件');
    if Code <> 0 then RaiseException('文件清单校验失败，请先修复安装或恢复更新后再卸载。');
  end;
end;
