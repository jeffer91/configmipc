#define AppName "ConfigMiPC"
#ifndef BuildId
  #define BuildId "local"
#endif
[Setup]
AppId=ConfigMiPC.Jeff
AppName={#AppName}
AppVersion=1.0.0-rc
AppVerName=ConfigMiPC
AppPublisher=ConfigMiPC
DefaultDirName={code:DefaultDestination}
DefaultGroupName=ConfigMiPC
DisableProgramGroupPage=yes
DisableDirPage=no
UsePreviousAppDir=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
MinVersion=10.0.22000
OutputDir=..\installer-output
OutputBaseFilename=ConfigMiPC-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\src\ConfigMiPC\icono.ico
UninstallDisplayIcon={app}\ConfigMiPC.exe
CloseApplications=no
RestartApplications=no
AppMutex=Local\ConfigMiPC.ApplicationRunning
SetupMutex=Local\ConfigMiPC.Setup

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Files]
Source: "..\artifacts\ConfigMiPC.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\artifacts\SHA256.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\artifacts\PRIMER-USO.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\artifacts\Abrir-ConfigMiPC.cmd"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\ConfigMiPC"; Filename: "{app}\Abrir-ConfigMiPC.cmd"; WorkingDir: "{app}"; IconFilename: "{app}\ConfigMiPC.exe"; Flags: runminimized
Name: "{userdesktop}\ConfigMiPC"; Filename: "{app}\Abrir-ConfigMiPC.cmd"; WorkingDir: "{app}"; IconFilename: "{app}\ConfigMiPC.exe"; Flags: runminimized

[Run]
Filename: "{app}\ConfigMiPC.exe"; Parameters: "--after-install"; WorkingDir: "{app}"; Description: "Abrir ConfigMiPC"; Flags: postinstall nowait skipifsilent

[Code]
function DriveType(Root: String): Cardinal;
  external 'GetDriveTypeW@kernel32.dll stdcall';
function FileAttributes(Path: String): Cardinal;
  external 'GetFileAttributesW@kernel32.dll stdcall';
function FixedNTFS(Root: String): Boolean;
var
  FS, Drive: Variant;
begin
  Result := False;
  try
    if DriveType(Root) <> 3 then Exit;
    FS := CreateOleObject('Scripting.FileSystemObject');
    Drive := FS.GetDrive(Copy(Root, 1, 2));
    Result := CompareText(Drive.FileSystem, 'NTFS') = 0;
  except
    Result := False;
  end;
end;

function DefaultDestination(Param: String): String;
var
  FreeBytes, TotalBytes: Int64;
begin
  Result := ExpandConstant('{localappdata}\Programs\ConfigMiPC');
  if FixedNTFS('D:\') and GetSpaceOnDisk64('D:\', FreeBytes, TotalBytes) then
    if FreeBytes >= 1073741824 then Result := 'D:\Programas\ConfigMiPC';
end;

// Carpeta donde ya está instalada: ahí sí se puede actualizar encima.
function Installed(Path: String): Boolean;
var
  Previous: String;
begin
  Result := RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\ConfigMiPC.Jeff_is1', 'Inno Setup: App Path', Previous)
    and (CompareText(RemoveBackslashUnlessRoot(Previous), RemoveBackslashUnlessRoot(Path)) = 0) and FileExists(AddBackslash(Path) + 'ConfigMiPC.exe');
end;

function DestinationProblem(Path: String): String;
var
  Root, P, Parent: String;
  A: Cardinal;
  R: TFindRec;
  FreeBytes, TotalBytes: Int64;
begin
  Result := 'Elige una carpeta nueva o vacía en una unidad local fija NTFS.';
  if Length(Path) < 4 then Exit;
  Root := Copy(Path, 1, 3);
  if (Root[2] <> ':') or (Root[3] <> '\') or not FixedNTFS(Root) then Exit;
  if not GetSpaceOnDisk64(Root, FreeBytes, TotalBytes) then Exit;
  if FreeBytes < 1073741824 then begin Result := 'Se requiere al menos 1 GiB libre.'; Exit; end;
  P := Path;
  while Length(P) > 3 do begin
    A := FileAttributes(P);
    if A <> $FFFFFFFF then begin
      if (A and $400) <> 0 then begin Result := 'No se admiten carpetas enlazadas.'; Exit; end;
      if (A and $10) = 0 then Exit;
    end;
    Parent := ExtractFileDir(P);
    if (Parent = '') or (Parent = P) then Exit;
    P := Parent;
  end;
  if DirExists(Path) and not Installed(Path) then begin
    if FindFirst(AddBackslash(Path) + '*', R) then begin
      try
        repeat
          if (R.Name <> '.') and (R.Name <> '..') then begin
            Result := 'La carpeta contiene archivos. No se sobrescriben instalaciones ni datos. Usa el actualizador integrado o selecciona una carpeta nueva.';
            Exit;
          end;
        until not FindNext(R);
      finally
        FindClose(R);
      end;
    end;
  end;
  Result := '';
end;

function AppNotRunning(): Boolean;
var
  Locator, Service, Processes: Variant;
begin
  Result := False;
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Service := Locator.ConnectServer('.', 'root\cimv2');
    Processes := Service.ExecQuery('SELECT ProcessId FROM Win32_Process WHERE Name = ''ConfigMiPC.exe''');
    Result := Processes.Count = 0;
  except
    Result := False;
  end;
end;

function InitializeSetup(): Boolean;
begin
  Result := AppNotRunning();
  if not Result then MsgBox('Cierra ConfigMiPC y desactiva Guardian antes de instalar. No se cerrará ningún proceso automáticamente.', mbError, MB_OK);
end;

// Si la carpeta propuesta sirve, no se pregunta: solo queda pulsar «Instalar».
function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := (PageID = wpSelectDir) and (DestinationProblem(WizardDirValue) = '');
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Problem: String;
begin
  Result := True;
  if CurPageID = wpSelectDir then begin
    Problem := DestinationProblem(WizardDirValue);
    if Problem <> '' then begin MsgBox(Problem, mbError, MB_OK); Result := False; end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := DestinationProblem(WizardDirValue);
  if (Result = '') and not AppNotRunning() then
    Result := 'Cierra ConfigMiPC y Guardian antes de continuar.';
end;

function InitializeUninstall(): Boolean;
var
  ExitCode: Integer;
begin
  Result := False;
  if not AppNotRunning() then begin
    MsgBox('Cierra ConfigMiPC y desactiva Guardian antes de desinstalar.', mbError, MB_OK); Exit;
  end;
  if not FileExists(ExpandConstant('{app}\ConfigMiPC.exe')) then begin
    MsgBox('Falta el ejecutable principal. Revisa manualmente Guardian y los ajustes Gaming antes de retirar la instalación.', mbError, MB_OK); Exit;
  end;
  if not Exec(ExpandConstant('{app}\ConfigMiPC.exe'), '--verify-uninstall', ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, ExitCode) then Exit;
  Result := ExitCode = 0;
  if not Result then MsgBox('Abre ConfigMiPC, desactiva Guardian y restaura los ajustes Gaming y de CPU pendientes antes de desinstalar.', mbError, MB_OK);
end;
