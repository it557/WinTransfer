param([string]$Compiler = "${env:ProgramFiles(x86)}\NSIS\makensis.exe")
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    & C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /win32icon:WinTrans.ico /resource:Logo.png,Logo.png /platform:anycpu /out:WinTransApp.exe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Management.dll /reference:System.Web.Extensions.dll WinTrans.cs Migration.cs
    if ($LASTEXITCODE) { throw 'Error de C#' }
    & $Compiler /V2 /INPUTCHARSET UTF8 Launcher.nsi
    if ($LASTEXITCODE) { throw 'Error de NSIS' }
    $test = Start-Process .\WinTrans.exe -ArgumentList '--selftest' -WindowStyle Hidden -Wait -PassThru
    if ($test.ExitCode) { throw "Error de prueba: $($test.ExitCode)" }
    Write-Output 'WinTrans.exe OK'
} finally {
    Pop-Location
}
