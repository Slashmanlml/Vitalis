# Copias de seguridad de Vitalis desde Windows.
#   .\respaldo.ps1                                   hace una copia
#   .\respaldo.ps1 probar                            hace una copia y prueba que se pueda restaurar
#   .\respaldo.ps1 restaurar vitalis_FECHA.dump      vuelve a una copia (pide confirmacion)
param(
  [ValidateSet('ahora', 'probar', 'restaurar')][string]$Accion = 'ahora',
  [string]$Archivo = ''
)
[Console]::OutputEncoding = [Text.Encoding]::UTF8
$c = 'vitalis-mesa-respaldo'
$carpeta = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..\respaldos\automaticos'))

if ($Accion -eq 'restaurar') {
  if ($Archivo -notmatch '^vitalis_[\w-]+\.dump$' -or -not (Test-Path (Join-Path $carpeta $Archivo))) {
    Write-Host 'Indica una de estas copias:' -ForegroundColor Yellow
    Get-ChildItem $carpeta -Filter 'vitalis_*.dump' | Sort-Object Name -Descending | Select-Object Name, LastWriteTime | Format-Table
    exit 1
  }
  Write-Host "Los datos de Vitalis van a volver a como estaban en $Archivo." -ForegroundColor Yellow
  if ((Read-Host 'Escribi RESTAURAR para seguir') -cne 'RESTAURAR') { Write-Host 'Cancelado.'; exit 1 }
  docker stop vitalis-mesa-api | Out-Null
  docker exec $c sh /respaldo.sh restaurar $Archivo
  $codigo = $LASTEXITCODE
  docker start vitalis-mesa-api | Out-Null
  exit $codigo
}

docker exec $c sh /respaldo.sh $Accion
$codigo = $LASTEXITCODE
if ($codigo -eq 0) { Write-Host "Carpeta: $carpeta" } else { Write-Host 'La copia fallo. Docker Desktop esta abierto?' -ForegroundColor Red }
exit $codigo
