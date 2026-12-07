# Compila "Mafiia Farever Helper.exe" con el compilador de C# que trae Windows (.NET Framework 4.8)
$ErrorActionPreference = 'Stop'
$aqui = Split-Path -Parent $MyInvocation.MyCommand.Path
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs = @(
  "$fw\WPF\PresentationFramework.dll", "$fw\WPF\PresentationCore.dll", "$fw\WPF\WindowsBase.dll",
  "$fw\System.Xaml.dll", "$fw\System.Web.Extensions.dll", "$fw\System.Windows.Forms.dll",
  "$fw\System.Drawing.dll", "$fw\System.Core.dll"
) | ForEach-Object { "/r:$_" }
$salida = Join-Path (Split-Path -Parent $aqui) 'Mafiia Farever Helper.exe'
& "$fw\csc.exe" /nologo /target:winexe /optimize+ /platform:anycpu /codepage:65001 "/win32icon:$aqui\icono.ico" "/win32manifest:$aqui\app.manifest" "/out:$salida" @refs "$aqui\FareverReroll.cs"
if ($LASTEXITCODE -ne 0) { throw "csc ha fallado" }
"Compilado: $salida"
