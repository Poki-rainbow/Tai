[Setup]
AppId=Tai.Poki.Windows
AppName=Tai
AppVersion={#Version}
VersionInfoVersion={#Version}.0
VersionInfoProductTextVersion={#Version}
DefaultDirName={localappdata}\Programs\Tai
DisableDirPage=no
PrivilegesRequired=lowest
WizardStyle=modern
OutputDir=..\dist
OutputBaseFilename=Tai-v{#Version}-Setup
SetupIconFile=..\UI\Resources\Icons\tai.ico
UninstallDisplayIcon={app}\Tai.exe
AppendDefaultDirName=no
CloseApplications=no
Compression=lzma2
SolidCompression=yes

[Languages]
Name: "zh"; MessagesFile: "..\stage\ChineseSimplified.isl"

[Tasks]
Name: desktopicon; Description: "创建桌面快捷方式"; Flags: unchecked

[Files]
Source: "..\stage\TaiPortable.exe"; Flags: dontcopy
Source: "..\stage\Tai\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{userprograms}\Tai"; Filename: "{app}\Tai.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\Tai"; Filename: "{app}\Tai.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\Tai.exe"; WorkingDir: "{app}"; Description: "启动 Tai"; Flags: postinstall nowait skipifsilent

[Code]
#include "Portable.iss"

function InitializeUninstall(): Boolean;
begin
  Result := not CheckForMutexes('Tai.exe');
  if not Result then SuppressibleMsgBox('请先从系统托盘彻底退出 Tai。', mbError, MB_OK, IDOK);
end;

function InitializeSetup(): Boolean;
var
  Release: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release)
    and (Release >= 528040);
  if not Result then
    MsgBox('请先安装 .NET Framework 4.8 或更高版本。', mbError, MB_OK);
end;

function CopyTree(Source, Dest: String): Boolean;
var
  R: TFindRec;
  A, B: String;
begin
  Result := False;
  if not ForceDirectories(Dest) then exit;
  if not FindFirst(Source + '\*', R) then exit;
  try
    repeat
      if (R.Name <> '.') and (R.Name <> '..') then begin
        if (R.Attributes and $400) <> 0 then exit;
        A := Source + '\' + R.Name;
        B := Dest + '\' + R.Name;
        if (R.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then begin
          if not CopyTree(A, B) then exit;
        end else if not CopyFile(A, B, True) then exit;
      end;
    until not FindNext(R);
    Result := True;
  finally
    FindClose(R);
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Base, Backup: String;
begin
  Result := '请先从系统托盘彻底退出 Tai。';
  if CheckForMutexes('Tai.exe') then exit;
  Base := ExpandConstant('{app}\');
  Result := '';
  if InstallMode > 0 then begin
    if not EmptyTarget(Base) then begin
      Result := '请选择新的空目录，避免覆盖已有数据。';
      exit;
    end;
    if InstallMode = 1 then
      if not RunHelper('"' + SourcePath + '" "' + RemoveBackslashUnlessRoot(Base) + '"') then
        Result := '迁移失败，原目录未改动。请检查权限、磁盘空间并选择独立的空目录。';
    exit;
  end;
  if not (DirExists(Base + 'Data') or DirExists(Base + 'AppIcons')) then exit;
  Backup := Base + 'TaiBackups\' + GetDateTimeString('yyyymmdd-hhnnss-zzz', '-', '-');
  Result := '备份失败，请检查目录权限和剩余空间。安装已停止。';
  if DirExists(Backup) then exit;
  if DirExists(Base + 'Data') then
    if not CopyTree(Base + 'Data', Backup + '\Data') then exit;
  if DirExists(Base + 'AppIcons') then
    if not CopyTree(Base + 'AppIcons', Backup + '\AppIcons') then exit;
  Result := '';
end;
