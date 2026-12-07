# Crea dist\Mafiia-Farever-Helper.zip para repartir: SOLO lo que la app necesita (lista blanca),
# sin datos personales (historial, objetivos, logs, estado, carpeta del juego elegida...).
$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $MyInvocation.MyCommand.Path
$dist = Join-Path $raiz 'dist'
$nombre = 'Mafiia Farever Helper'
$tmp = Join-Path $dist $nombre

$archivos = @(
  'Mafiia Farever Helper.exe',
  'LEEME.txt',
  'app\icono.png',
  'bot\bucle.py', 'bot\cw.py', 'bot\juego.py', 'bot\catalogo.json', 'bot\ruta.json',
  'mod\pkg\hlx\mods\mod-utils\mod-utils.hl', 'mod\pkg\hlx\mods\mod-utils\README.txt'
)
$carpetas = @('app\iconos')

if (Test-Path $tmp) { Remove-Item $tmp -Recurse -Force }
New-Item -ItemType Directory -Force $tmp | Out-Null
foreach ($a in $archivos) {
  $o = Join-Path $raiz $a
  if (-not (Test-Path $o)) { throw "Falta $a" }
  $d = Join-Path $tmp $a
  New-Item -ItemType Directory -Force (Split-Path $d) | Out-Null
  Copy-Item $o $d
}
foreach ($c in $carpetas) {
  $d = Join-Path $tmp $c
  New-Item -ItemType Directory -Force $d | Out-Null
  Copy-Item (Join-Path $raiz "$c\*.png") $d
}

$zip = Join-Path $dist 'Mafiia-Farever-Helper.zip'
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path $tmp -DestinationPath $zip
Remove-Item $tmp -Recurse -Force
"Creado: $zip  ($([math]::Round((Get-Item $zip).Length / 1MB, 2)) MB)"
