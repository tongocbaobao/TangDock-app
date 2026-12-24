# Builds TangDock.exe with the C# compiler that ships with Windows (.NET Framework 4.x).
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
# A running exe cannot be overwritten but can be renamed.
Get-ChildItem "$PSScriptRoot\TangDock.old*.exe" | Remove-Item -ErrorAction SilentlyContinue
if (Test-Path "$PSScriptRoot\TangDock.exe") {
    Move-Item "$PSScriptRoot\TangDock.exe" "$PSScriptRoot\TangDock.old-$(Get-Date -Format HHmmss).exe"
}
& "$fw\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 "/win32icon:$PSScriptRoot\app.ico" `
    "/out:$PSScriptRoot\TangDock.exe" `
    "/lib:$fw\WPF" `
    /r:PresentationFramework.dll /r:PresentationCore.dll /r:WindowsBase.dll `
    /r:System.Xaml.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll `
    "$PSScriptRoot\src\*.cs"
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
Write-Output "Built $PSScriptRoot\TangDock.exe"
