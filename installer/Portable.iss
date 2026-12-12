var
  Sources: TInputOptionWizardPage;
  Modes: TInputOptionWizardPage;
  Candidates: TArrayOfString;
  DefaultPath, SourcePath: String;
  InstallMode: Integer;

function RunHelper(Args: String): Boolean;
var
  Code: Integer;
begin
  Result := Exec(ExpandConstant('{tmp}\TaiPortable.exe'), Args, '', SW_HIDE,
    ewWaitUntilTerminated, Code) and (Code = 0);
end;

procedure InitializeWizard;
var
  ListFile: String;
  I: Integer;
begin
  InstallMode := -1;
  if WizardSilent then exit;
  DefaultPath := ExpandConstant('{localappdata}\Programs\Tai');
  try
    ExtractTemporaryFile('TaiPortable.exe');
    ListFile := ExpandConstant('{tmp}\locations.txt');
    if not RunHelper('"' + ListFile + '"') then exit;
    if not LoadStringsFromFile(ListFile, Candidates) then exit;
    if GetArrayLength(Candidates) < 2 then exit;
    Sources := CreateInputOptionPage(wpWelcome, '检测到已有的 Tai',
      '请选择要使用的旧版目录', '请核对目录。升级前请从托盘彻底退出 Tai。', True, False);
    I := 0;
    while I + 1 < GetArrayLength(Candidates) do begin
      Sources.Add(Candidates[I]);
      I := I + 2;
    end;
    Sources.SelectedValueIndex := 0;
    Modes := CreateInputOptionPage(Sources.ID, '选择安装方式',
      '请选择如何处理原来的程序和历史数据', '版本和数据库大小', True, False);
    Modes.Add('原目录升级（先备份，再保留数据和图标）');
    Modes.Add('迁移到新目录（复制数据和图标，保留旧版）');
    Modes.Add('全新安装（使用空目录，不复制历史数据）');
    Modes.SelectedValueIndex := 0;
  except
    Log('Tai discovery unavailable: ' + GetExceptionMessage);
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  I: Integer;
begin
  Result := True;
  if WizardSilent then exit;
  if Modes = nil then exit;
  if CurPageID = Sources.ID then begin
    I := Sources.SelectedValueIndex * 2;
    SourcePath := Candidates[I];
    Modes.SubCaptionLabel.Caption := Candidates[I + 1];
  end;
  if CurPageID = Modes.ID then begin
    InstallMode := Modes.SelectedValueIndex;
    if InstallMode = 0 then begin
      if not FileExists(SourcePath + '\Tai.exe') then begin
        MsgBox('旧版程序已移动，请重新启动安装向导。', mbError, MB_OK);
        Result := False;
        exit;
      end;
      WizardForm.DirEdit.Text := SourcePath;
    end
    else begin
      if (InstallMode = 1) and not FileExists(SourcePath + '\Data\data.db') then begin
        MsgBox('旧目录没有数据库，请选择其他安装方式。', mbError, MB_OK);
        Result := False;
        exit;
      end;
      WizardForm.DirEdit.Text := DefaultPath;
      if DirExists(DefaultPath) then WizardForm.DirEdit.Text := DefaultPath + '-New';
    end;
  end;
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := (PageID = wpSelectDir) and (InstallMode = 0);
end;

function EmptyTarget(Path: String): Boolean;
var
  R: TFindRec;
begin
  Result := not DirExists(Path);
  if Result then exit;
  if not FindFirst(AddBackslash(Path) + '*', R) then exit;
  try
    repeat
      if (R.Name <> '.') and (R.Name <> '..') then exit;
    until not FindNext(R);
    Result := True;
  finally
    FindClose(R);
  end;
end;
