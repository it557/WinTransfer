Unicode true
Icon "WinTrans.ico"
Name "WinTrans"
OutFile "WinTrans.exe"
RequestExecutionLevel user
SilentInstall silent
AutoCloseWindow true
!include "FileFunc.nsh"
!include "LogicLib.nsh"

Function CheckRuntime
  StrCpy $1 0
  ReadRegDWORD $1 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Release"
FunctionEnd

Section
  SetErrorLevel 1
  InitPluginsDir
  SetOutPath "$PLUGINSDIR"
  ${GetParameters} $0
  Call CheckRuntime
  ${If} $1 < 528040
    ${If} $0 == "--selftest"
      Quit
    ${EndIf}
    MessageBox MB_YESNO|MB_ICONQUESTION "WinTrans necesita .NET Framework 4.8. ¿Descargar e instalar desde Microsoft (unos 110 MB)? Se necesitan Internet y permisos de administrador. La descarga puede tardar varios minutos." IDYES download
    Quit
    download:
    nsExec::Exec '"$SYSDIR\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -Command "try { [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12; (New-Object Net.WebClient).DownloadFile($\'https://download.microsoft.com/download/f/3/a/f3a6af84-da23-40a5-8d1c-49cc10c8e76f/NDP48-x86-x64-AllOS-ENU.exe$\', (Join-Path (Get-Location) $\'net48.exe$\')); if ((Get-FileHash .\net48.exe -Algorithm SHA256).Hash -ne $\'0A3A390C47E639D0F7FC65B21195FEE6B7F65B066F80F70C60FAB191D14B7E40$\' -or (Get-AuthenticodeSignature .\net48.exe).Status -ne $\'Valid$\') { exit 1 } } catch { exit 1 }"'
    Pop $2
    ${If} $2 != 0
      Goto failed
    ${EndIf}
    ClearErrors
    ExecShellWait "runas" "$PLUGINSDIR\net48.exe" "/passive /norestart" SW_SHOWNORMAL $2
    IfErrors failed
    ${If} $2 == 3010
    ${OrIf} $2 == 1641
      MessageBox MB_OK "Reinicia Windows y vuelve a abrir WinTrans para completar la instalación."
      SetErrorLevel 3010
      Quit
    ${EndIf}
    Call CheckRuntime
    ${If} $1 < 528040
      failed:
      MessageBox MB_OK|MB_ICONEXCLAMATION "No se pudo descargar, verificar o instalar .NET Framework 4.8. Instala el Runtime desde https://dotnet.microsoft.com/download/dotnet-framework/net48 y vuelve a abrir WinTrans."
      Quit
    ${EndIf}
  ${EndIf}
  ClearErrors
  File "WinTransApp.exe"
  IfErrors launchError
  ${If} $0 == "--selftest"
    ExecWait '"$PLUGINSDIR\WinTransApp.exe" --selftest' $2
  ${Else}
    ExecWait '"$PLUGINSDIR\WinTransApp.exe"' $2
  ${EndIf}
  IfErrors launchError
  SetErrorLevel $2
  Quit
  launchError:
  ${If} $0 != "--selftest"
    MessageBox MB_OK|MB_ICONEXCLAMATION "No se pudo abrir WinTrans. Comprueba los permisos de la carpeta temporal y la instalación de .NET Framework."
  ${EndIf}
SectionEnd
