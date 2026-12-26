; ═══════════════════════════════════════════════════════════════════════════
;  Editable On-Screen Keyboard  —  Inno Setup script
;
;  Prerequisites:
;    • Inno Setup 6.x  (https://jrsoftware.org/isinfo.php)
;    • Release build must be run first:
;        dotnet build -c Release
;      This produces bin\Release\net10.0-windows\ with all required files.
;
;  To build the installer:
;    Open this file in the Inno Setup IDE and press F9  (or Compile),
;    or run from the command line:
;        iscc installer\setup.iss
;  Output: installer\Output\EditableOSK-<AppVersion>-Setup.exe
; ═══════════════════════════════════════════════════════════════════════════

#define AppName      "Editable On-Screen Keyboard"
#define AppShortName "EditableOSK"
#define AppPublisher "Wim De Backer"
#define AppURL       "https://github.com/WimDeBacker/EditableOSK"
#define AppExeName   "OnScreenKeyboard.exe"
#define BuildDir     "..\bin\Release\net10.0-windows"

; The version is read from the Release exe: it is set in one place, <Version> in OnScreenKeyboard.csproj
#define AppVersion   GetStringFileInfo(AddBackslash(SourcePath) + BuildDir + "\" + AppExeName, "ProductVersion")
#if AppVersion == ""
  #error The version could not be read from the exe: run "dotnet build -c Release" first
#endif

; ── [Setup] ─────────────────────────────────────────────────────────────────

[Setup]
AppId                    = {{A3B8C2D4-E5F6-47A8-B9C0-D1E2F3A4B5C6}
AppName                  = {#AppName}
AppVersion               = {#AppVersion}
AppVerName               = {#AppName} {#AppVersion}
AppPublisher             = {#AppPublisher}
AppPublisherURL          = {#AppURL}
AppSupportURL            = {#AppURL}
AppUpdatesURL            = {#AppURL}

; Install into "C:\Program Files\EditableOSK" by default
DefaultDirName           = {autopf}\{#AppShortName}
DefaultGroupName         = {#AppName}

; The program is 64-bit (AnyCPU on a 64-bit Windows): install it in "C:\Program Files", not in "Program Files (x86)", and write the
; registry keys of the 64-bit view
ArchitecturesAllowed            = x64compatible
ArchitecturesInstallIn64BitMode = x64compatible

; One installer per machine, not per user (requires elevation)
PrivilegesRequired       = admin

; The .kbl file type is registered (task "kblassoc"): tell Explorer to refresh its associations afterwards
ChangesAssociations      = yes

; Output
OutputDir                = Output
OutputBaseFilename       = {#AppShortName}-{#AppVersion}-Setup
SetupIconFile            = {#BuildDir}\icons\onscreenkeyboard.ico

; The uninstaller (unins000.exe, made by Inno Setup) is listed in Settings > Apps with the program's icon
UninstallDisplayIcon     = {app}\icons\onscreenkeyboard.ico

; Compression
Compression              = lzma2/ultra64
SolidCompression         = yes

; Appearance
WizardStyle              = modern


; Minimum Windows version: Windows 10
MinVersion               = 10.0

; After install: offer to launch the app
DisableFinishedPage      = no

; ── [Languages] ─────────────────────────────────────────────────────────────

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "dutch";   MessagesFile: "compiler:Languages\Dutch.isl"
Name: "french";  MessagesFile: "compiler:Languages\French.isl"
Name: "italian"; MessagesFile: "compiler:Languages\Italian.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

; ── [Tasks] ─────────────────────────────────────────────────────────────────

[Tasks]
; Desktop shortcut — checked by default
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; \
    GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

; Run at Windows startup — unchecked by default
Name: "startup"; Description: "{cm:StartupTask}"; \
    GroupDescription: "{cm:StartupGroup}"; Flags: unchecked

; Open .kbl layout files with this program (double-click) — checked by default
Name: "kblassoc"; Description: "{cm:KblAssocTask,{#AppName}}"; \
    GroupDescription: "{cm:KblAssocGroup}"

; ── [Registry] ──────────────────────────────────────────────────────────────
; The file type .kbl → program id EditableOSK.Layout → "OnScreenKeyboard.exe" "<file>". HKA is the machine (HKLM) classes here, since
; the installer runs as administrator. uninsdeletekey removes the keys again when the program is uninstalled.

[Registry]
Root: HKA; Subkey: "Software\Classes\.kbl"; ValueType: string; ValueName: ""; ValueData: "EditableOSK.Layout"; \
    Flags: uninsdeletevalue; Tasks: kblassoc
Root: HKA; Subkey: "Software\Classes\EditableOSK.Layout"; ValueType: string; ValueName: ""; ValueData: "{cm:KblTypeName}"; \
    Flags: uninsdeletekey; Tasks: kblassoc
Root: HKA; Subkey: "Software\Classes\EditableOSK.Layout\DefaultIcon"; ValueType: string; ValueName: ""; \
    ValueData: "{app}\icons\onscreenkeyboard.ico"; Tasks: kblassoc
Root: HKA; Subkey: "Software\Classes\EditableOSK.Layout\shell\open\command"; ValueType: string; ValueName: ""; \
    ValueData: """{app}\{#AppExeName}"" ""%1"""; Tasks: kblassoc

; ── [Files] ─────────────────────────────────────────────────────────────────

[Files]
; ── Core application ─────────────────────────────────────────────────────
Source: "{#BuildDir}\OnScreenKeyboard.exe";           DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\OnScreenKeyboard.dll";           DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\OnScreenKeyboard.deps.json";     DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\OnScreenKeyboard.runtimeconfig.json"; DestDir: "{app}"; Flags: ignoreversion

; ── Third-party DLLs ─────────────────────────────────────────────────────
Source: "{#BuildDir}\Svg.dll";                        DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\ExCSS.dll";                      DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\runtime.osx.10.10-x64.CoreCompat.System.Drawing.dll"; \
                                                      DestDir: "{app}"; Flags: ignoreversion

; ── Icons ────────────────────────────────────────────────────────────────
Source: "{#BuildDir}\icons\*"; DestDir: "{app}\icons"; Flags: ignoreversion recursesubdirs

; ── Keyboard layouts ─────────────────────────────────────────────────────
Source: "{#BuildDir}\azerty.kbl";                     DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\azertycolor.kbl";                DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\azerty_fr.kbl";                  DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\qwerty_it.kbl";                  DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\qwerty_es.kbl";                  DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\qwerty.kbl";                     DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\math.kbl";                       DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\Scanning.kbl";                   DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\ScanningCijfers.kbl";            DestDir: "{app}"; Flags: ignoreversion

; ── Word prediction databases ────────────────────────────────────────────
; Dutch — always included
Source: "{#BuildDir}\worddb_NL.wfq";                  DestDir: "{app}"; Flags: ignoreversion

; English
Source: "{#BuildDir}\worddb_EN.wfq";                  DestDir: "{app}"; Flags: ignoreversion

; French, Italian, Spanish — made from Tatoeba and Europarl (tools\WordDbBuilder); the sources and their terms are in NOTICE_worddb.md
Source: "{#BuildDir}\worddb_FR.wfq";                  DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\worddb_IT.wfq";                  DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\worddb_ES.wfq";                  DestDir: "{app}"; Flags: ignoreversion
Source: "..\NOTICE_worddb.md";                       DestDir: "{app}"; Flags: ignoreversion

; ── Translation ──────────────────────────────────────────────────────────
Source: "{#BuildDir}\lang_nl.xml";                    DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\lang_fr.xml";                    DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\lang_it.xml";                    DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\lang_es.xml";                    DestDir: "{app}"; Flags: ignoreversion

; ── Fonts ────────────────────────────────────────────────────────────────
; SchoolKX_New — used by azertycolor.kbl. Installed into the system Fonts folder so
; the bundled colourful theme renders correctly out of the box on a fresh machine.
; onlyifdoesntexist: don't reinstall/overwrite if the user already has it.
; uninsneveruninstall: a shared system font may be in use by other apps by the time
; this app is uninstalled — never remove it automatically.
Source: "fonts\SchoolKX_new.ttf"; DestDir: "{autofonts}"; FontInstall: "SchoolKX_New"; \
    Flags: onlyifdoesntexist uninsneveruninstall

; ── [Icons] ─────────────────────────────────────────────────────────────────

[Icons]
; Start Menu
Name: "{group}\{#AppName}";         Filename: "{app}\{#AppExeName}"; \
    IconFilename: "{app}\icons\onscreenkeyboard.ico"
Name: "{group}\{cm:UninstallProgram,{#AppName}}"; Filename: "{uninstallexe}"

; Desktop (optional task)
Name: "{autodesktop}\{#AppName}";   Filename: "{app}\{#AppExeName}"; \
    IconFilename: "{app}\icons\onscreenkeyboard.ico"; \
    Tasks: desktopicon

; ── [InstallDelete] ──────────────────────────────────────────────────────────

[InstallDelete]
; Earlier versions started the program with a shortcut in the Startup folder of all users. It would start a second keyboard next to
; the entry the program writes now, and the program itself could not switch it off.
Type: files; Name: "{commonstartup}\{#AppName}.lnk"

; ── [Run] ────────────────────────────────────────────────────────────────────

[Run]
; Start with Windows (optional task): the program writes the entry itself, the same one as the check box under Personal settings ›
; General, for the user who started the installation (not for the account that gave the administrator rights).
Filename: "{app}\{#AppExeName}"; Parameters: "--start-with-windows"; \
    Flags: runasoriginaluser; Tasks: startup

; Offer to launch the app after installation
Filename: "{app}\{#AppExeName}"; \
    Description: "{cm:LaunchProgram,{#AppName}}"; \
    Flags: nowait postinstall skipifsilent runasoriginaluser

; ── [UninstallDelete] ────────────────────────────────────────────────────────

[UninstallDelete]
; Settings, learned words and the error log are kept per user in %AppData%\EditableOSK (a folder of each user, not removed here:
; learned words survive a reinstall). These two are only left behind by versions before that change.
Type: files; Name: "{app}\settings.xml"
Type: files; Name: "{app}\settings.xml.bak"
; Remove any personal word databases the user created
Type: files; Name: "{app}\*_personal.wfq"

; ── [CustomMessages] ────────────────────────────────────────────────────────

[CustomMessages]
english.StartupTask=Start automatically with Windows
dutch.StartupTask=Automatisch starten met Windows
english.StartupGroup=Startup:
dutch.StartupGroup=Opstarten:
english.KblAssocTask=Open keyboard layout files (.kbl) with %1
dutch.KblAssocTask=Toetsenbordbestanden (.kbl) openen met %1
english.KblAssocGroup=File type:
dutch.KblAssocGroup=Bestandstype:
english.KblTypeName=Keyboard layout
dutch.KblTypeName=Toetsenbordindeling
english.RuntimeDownloadDesc=Downloading the .NET 10 Desktop Runtime from Microsoft
english.RuntimeInstalling=Installing the .NET 10 Desktop Runtime. This can take a minute...
english.RuntimeReadyInfo=The .NET 10 Desktop Runtime was not found on this computer. Setup will first download it from Microsoft (about 57 MB) and install it.
english.RuntimeFailed=The .NET 10 Desktop Runtime could not be installed, and {#AppName} needs it.%n%n%1%n%nTry again later, or install the runtime yourself (it is free) from:%nhttps://dotnet.microsoft.com/download/dotnet/10.0%nand then run this setup again.
english.RuntimeUnsigned=The downloaded file is not signed by Microsoft, so it was not run.
english.RuntimeCancelled=The download was cancelled.
english.RuntimeExitCode=The .NET installer ended with error code %1.
dutch.RuntimeDownloadDesc=De .NET 10 Desktop Runtime wordt van Microsoft gedownload
dutch.RuntimeInstalling=De .NET 10 Desktop Runtime wordt geïnstalleerd. Dit kan een minuutje duren...
dutch.RuntimeReadyInfo=De .NET 10 Desktop Runtime werd op deze computer niet gevonden. Setup downloadt ze eerst van Microsoft (ongeveer 57 MB) en installeert ze.
dutch.RuntimeFailed=De .NET 10 Desktop Runtime kon niet worden geïnstalleerd en {#AppName} heeft ze nodig.%n%n%1%n%nProbeer het later opnieuw, of installeer de runtime zelf (ze is gratis) via:%nhttps://dotnet.microsoft.com/download/dotnet/10.0%nen start daarna deze setup opnieuw.
dutch.RuntimeUnsigned=Het gedownloade bestand is niet door Microsoft ondertekend en werd daarom niet uitgevoerd.
dutch.RuntimeCancelled=Het downloaden werd geannuleerd.
dutch.RuntimeExitCode=Het .NET-installatieprogramma eindigde met foutcode %1.
english.RemoveUserDataPrompt=Also remove all your data of {#AppName}?%n%nThis deletes your settings, the layout that was open and all learned words (the folder %1), and cannot be undone. Choose No to keep them for a later installation.
dutch.RemoveUserDataPrompt=Ook al uw gegevens van {#AppName} verwijderen?%n%nDit verwijdert uw instellingen, het geopende toetsenbord en alle geleerde woorden (de map %1) en kan niet ongedaan worden gemaakt. Kies Nee om ze te bewaren voor een latere installatie.
french.StartupTask=Démarrer automatiquement avec Windows
french.StartupGroup=Démarrage :
french.KblAssocTask=Ouvrir les fichiers de disposition de clavier (.kbl) avec %1
french.KblAssocGroup=Type de fichier :
french.KblTypeName=Disposition de clavier
french.RuntimeDownloadDesc=Téléchargement du runtime .NET 10 Desktop depuis Microsoft
french.RuntimeInstalling=Installation du runtime .NET 10 Desktop. Cela peut prendre une minute...
french.RuntimeReadyInfo=Le runtime .NET 10 Desktop n’a pas été trouvé sur cet ordinateur. L’installation va d’abord le télécharger depuis Microsoft (environ 57 Mo) et l’installer.
french.RuntimeFailed=Le runtime .NET 10 Desktop n’a pas pu être installé, et {#AppName} en a besoin.%n%n%1%n%nRéessayez plus tard, ou installez vous-même le runtime (il est gratuit) depuis :%nhttps://dotnet.microsoft.com/download/dotnet/10.0%npuis relancez cette installation.
french.RuntimeUnsigned=Le fichier téléchargé n’est pas signé par Microsoft ; il n’a donc pas été exécuté.
french.RuntimeCancelled=Le téléchargement a été annulé.
french.RuntimeExitCode=Le programme d’installation de .NET s’est terminé avec le code d’erreur %1.
french.RemoveUserDataPrompt=Supprimer aussi toutes vos données de {#AppName} ?%n%nCela supprime vos paramètres, la disposition qui était ouverte et tous les mots appris (le dossier %1), et ne peut pas être annulé. Choisissez Non pour les conserver en vue d’une installation ultérieure.
italian.StartupTask=Avvia automaticamente con Windows
italian.StartupGroup=Avvio:
italian.KblAssocTask=Apri i file di layout della tastiera (.kbl) con %1
italian.KblAssocGroup=Tipo di file:
italian.KblTypeName=Layout di tastiera
italian.RuntimeDownloadDesc=Download di .NET 10 Desktop Runtime da Microsoft
italian.RuntimeInstalling=Installazione di .NET 10 Desktop Runtime. Potrebbe richiedere un minuto...
italian.RuntimeReadyInfo=.NET 10 Desktop Runtime non è stato trovato su questo computer. Il programma di installazione lo scaricherà prima da Microsoft (circa 57 MB) e lo installerà.
italian.RuntimeFailed=Non è stato possibile installare .NET 10 Desktop Runtime, necessario a {#AppName}.%n%n%1%n%nRiprovare più tardi, oppure installare il runtime manualmente (è gratuito) da:%nhttps://dotnet.microsoft.com/download/dotnet/10.0%ne poi eseguire di nuovo questo programma di installazione.
italian.RuntimeUnsigned=Il file scaricato non è firmato da Microsoft e quindi non è stato eseguito.
italian.RuntimeCancelled=Il download è stato annullato.
italian.RuntimeExitCode=Il programma di installazione di .NET è terminato con il codice di errore %1.
italian.RemoveUserDataPrompt=Rimuovere anche tutti i dati di {#AppName}?%n%nVerranno eliminate le impostazioni, il layout che era aperto e tutte le parole apprese (la cartella %1); l’operazione non può essere annullata. Scegliere No per conservarli per un’installazione successiva.
spanish.StartupTask=Iniciar automáticamente con Windows
spanish.StartupGroup=Inicio:
spanish.KblAssocTask=Abrir los archivos de distribución de teclado (.kbl) con %1
spanish.KblAssocGroup=Tipo de archivo:
spanish.KblTypeName=Distribución de teclado
spanish.RuntimeDownloadDesc=Descargando el runtime .NET 10 Desktop de Microsoft
spanish.RuntimeInstalling=Instalando el runtime .NET 10 Desktop. Puede tardar un minuto...
spanish.RuntimeReadyInfo=No se encontró el runtime .NET 10 Desktop en este equipo. La instalación lo descargará primero de Microsoft (unos 57 MB) y lo instalará.
spanish.RuntimeFailed=No se pudo instalar el runtime .NET 10 Desktop, que {#AppName} necesita.%n%n%1%n%nInténtelo de nuevo más tarde, o instale usted mismo el runtime (es gratuito) desde:%nhttps://dotnet.microsoft.com/download/dotnet/10.0%ny después vuelva a ejecutar esta instalación.
spanish.RuntimeUnsigned=El archivo descargado no está firmado por Microsoft, por lo que no se ejecutó.
spanish.RuntimeCancelled=La descarga se canceló.
spanish.RuntimeExitCode=El instalador de .NET terminó con el código de error %1.
spanish.RemoveUserDataPrompt=¿Eliminar también todos sus datos de {#AppName}?%n%nSe eliminarán su configuración, la distribución que estaba abierta y todas las palabras aprendidas (la carpeta %1), y no se puede deshacer. Elija No para conservarlos para una instalación posterior.

; ── [Code] ─────────────────────────────────────────────────────────────────
; The program needs the .NET 10 Desktop Runtime. When "dotnet --list-runtimes" does not list it, Setup downloads Microsoft's own
; installer (the link always points to the latest 10.0 patch release) at the start of the installation, checks that Microsoft signed
; it, and runs it silently before the program files are copied. Windows Update keeps the runtime patched afterwards. This also works
; for a silent installation (/SILENT, /VERYSILENT). Nothing is downloaded when the runtime is already there.
; Test without a PC that lacks the runtime: compile with "iscc /DTESTRUNTIME installer\setup.iss". That installer behaves as if the
; runtime was missing (it downloads and checks the file) but does not run Microsoft's installer.

[Code]

const
  RuntimeUrl  = 'https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe';
  RuntimeFile = 'windowsdesktop-runtime-win-x64.exe';

var
  RuntimeNeeded:  Boolean;
  RuntimeRestart: Boolean;
  DownloadPage:   TDownloadWizardPage;

function IsDotNet10DesktopInstalled(): Boolean;
{ Ask dotnet itself — works whether .NET was installed via SDK or Runtime.
  Runs: dotnet --list-runtimes, looks for "Microsoft.WindowsDesktop.App 10." }
var
  TempFile:   String;
  Lines:      TArrayOfString;
  ResultCode: Integer;
  i:          Integer;
begin
  Result   := False;
  TempFile := ExpandConstant('{tmp}\dotnet_runtimes.txt');
  Exec('cmd.exe',
       '/c dotnet --list-runtimes > "' + TempFile + '" 2>&1',
       '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  if LoadStringsFromFile(TempFile, Lines) then
  begin
    for i := 0 to GetArrayLength(Lines) - 1 do
    begin
      if Pos('Microsoft.WindowsDesktop.App 10.', Lines[i]) > 0 then
      begin
        Result := True;
        Break;
      end;
    end;
  end;
  DeleteFile(TempFile);
end;

function InitializeSetup(): Boolean;
begin
  Result        := True;
  RuntimeNeeded := not IsDotNet10DesktopInstalled();
#ifdef TESTRUNTIME
  RuntimeNeeded := True;
#endif
end;

procedure InitializeWizard();
begin
  DownloadPage := CreateDownloadPage(SetupMessage(msgWizardPreparing), CustomMessage('RuntimeDownloadDesc'), nil);
  DownloadPage.ShowBaseNameInsteadOfUrl := True;
end;

function Message1(const Key, Value: String): String;
{ a custom message with its %1 replaced }
begin
  Result := CustomMessage(Key);
  StringChangeEx(Result, '%1', Value, True);
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo, MemoComponentsInfo,
                         MemoGroupInfo, MemoTasksInfo: String): String;
{ the list on the "Ready to Install" page: the usual lines, and a line about the runtime when it will be downloaded }
begin
  Result := '';
  if MemoUserInfoInfo <> '' then Result := Result + MemoUserInfoInfo + NewLine + NewLine;
  if MemoDirInfo <> ''      then Result := Result + MemoDirInfo + NewLine + NewLine;
  if MemoTypeInfo <> ''     then Result := Result + MemoTypeInfo + NewLine + NewLine;
  if MemoComponentsInfo <> '' then Result := Result + MemoComponentsInfo + NewLine + NewLine;
  if MemoGroupInfo <> ''    then Result := Result + MemoGroupInfo + NewLine + NewLine;
  if MemoTasksInfo <> ''    then Result := Result + MemoTasksInfo + NewLine + NewLine;
  if RuntimeNeeded then
    Result := Result + CustomMessage('RuntimeReadyInfo');
end;

function RuntimeSignedByMicrosoft(const FileName: String): Boolean;
{ Authenticode check of the downloaded installer: a valid signature of Microsoft Corporation, else it is never run (it would run
  with administrator rights). }
var
  Params:     String;
  Quoted:     String;
  ResultCode: Integer;
begin
  Quoted := FileName;
  StringChangeEx(Quoted, '''', '''''', True);
  Params := '-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command "$s = Get-AuthenticodeSignature -LiteralPath ''' + Quoted +
            '''; if ($s.Status -eq ''Valid'' -and $s.SignerCertificate.Subject -match ''O=Microsoft Corporation'') { exit 0 } else { exit 1 }"';
  Result := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'), Params, '', SW_HIDE,
                 ewWaitUntilTerminated, ResultCode) and (ResultCode = 0);
end;

function InstallRuntime(): String;
{ Downloads, checks and runs the runtime installer. Returns '' when the runtime is installed, else the reason it is not. }
var
  Installer:  String;
  ResultCode: Integer;
begin
  Result    := '';
  Installer := ExpandConstant('{tmp}\' + RuntimeFile);

  DownloadPage.Clear;
  DownloadPage.Add(RuntimeUrl, RuntimeFile, '');
  DownloadPage.Show;
  try
    try
      DownloadPage.Download;
      if not RuntimeSignedByMicrosoft(Installer) then
        Result := CustomMessage('RuntimeUnsigned')
      else
      begin
        DownloadPage.SetText(CustomMessage('RuntimeInstalling'), '');
        DownloadPage.ProgressBar.Style := npbstMarquee;
#ifdef TESTRUNTIME
        Log('TESTRUNTIME: downloaded and checked ' + Installer + '; Microsoft''s installer is not run.');
        ResultCode := 0;
        if False then
#endif
        if not Exec(Installer, '/install /quiet /norestart', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
          Result := SysErrorMessage(ResultCode)
        else if (ResultCode = 0) or (ResultCode = 1638) then
          { 1638: a newer 10.0 is already installed, which is fine }
          RuntimeNeeded := False
        else if ResultCode = 3010 then
        begin
          { installed; Windows wants a restart }
          RuntimeNeeded  := False;
          RuntimeRestart := True;
        end
        else
          Result := Message1('RuntimeExitCode', IntToStr(ResultCode));
      end;
    except
      if DownloadPage.AbortedByUser then
        Result := CustomMessage('RuntimeCancelled')
      else
        Result := GetExceptionMessage;
    end;
  finally
    DownloadPage.ProgressBar.Style := npbstNormal;
    DownloadPage.Hide;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
{ Runs before any file is copied, also in a silent installation. A text returned here stops Setup and is shown to the user. }
var
  Reason: String;
begin
  Result := '';
  if not RuntimeNeeded then Exit;

  Reason := InstallRuntime();
  if Reason <> '' then
  begin
    Log('.NET runtime not installed: ' + Reason);
    Result := Message1('RuntimeFailed', Reason);
  end;
end;

function NeedRestart(): Boolean;
begin
  Result := RuntimeRestart;
end;

{ ── Uninstall: the choice to remove all user data ─────────────────────────
  The program keeps its settings, learned words and error log per user in %AppData%\EditableOSK. By default an uninstall leaves
  them (a reinstall then continues where the user stopped). The uninstaller asks whether to remove them too, so that the next
  installation is a completely new one. A silent uninstall keeps them unless it is started with /DELETEUSERDATA=1.
  Only the data of the user who runs the uninstaller can be removed; other Windows users on the PC keep theirs. }

procedure RemoveUserData();
var
  UserDir: String;
begin
  UserDir := ExpandConstant('{userappdata}\{#AppShortName}');
  DelTree(UserDir, True, True, True);
  { files an earlier version wrote next to the exe }
  DelTree(ExpandConstant('{app}\*.learned.wfq'), False, True, False);
  DelTree(ExpandConstant('{app}\OnScreenKeyboard_error.log*'), False, True, False);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Remove: Boolean;
  Msg:    String;
begin
  if CurUninstallStep <> usPostUninstall then Exit;

  { "start with Windows" of the user who runs the uninstaller: nothing is left to start. }
  RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', '{#AppShortName}');
  RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run', '{#AppShortName}');

  { (a line of this section must not start with a square bracket: Inno Setup would read it as a section tag) }
  if UninstallSilent() then
    Remove := ExpandConstant('{param:DELETEUSERDATA|0}') = '1'
  else
  begin
    Msg := CustomMessage('RemoveUserDataPrompt');
    StringChangeEx(Msg, '%1', ExpandConstant('{userappdata}\{#AppShortName}'), True);
    Remove := MsgBox(Msg, mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES;
  end;

  if Remove then RemoveUserData();
end;
