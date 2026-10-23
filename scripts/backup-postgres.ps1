param(
    [Parameter(Mandatory = $true)][ValidatePattern('^[a-z][a-z0-9_]*$')][string]$Database,
    [Parameter(Mandatory = $true)][string]$Output,
    [string]$PgBin = ''
)
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $Output) { throw 'Backup target already exists.' }
$dump = if ($PgBin) { Join-Path $PgBin 'pg_dump.exe' } else { 'pg_dump' }
& $dump --format=custom --no-owner --no-privileges --file=$Output --dbname=$Database
if ($LASTEXITCODE -ne 0) { throw "pg_dump failed with exit code $LASTEXITCODE" }
$file = Get-Item -LiteralPath $Output
if ($file.Length -eq 0) { throw 'Backup archive is empty.' }
Write-Output "Backup created: $($file.FullName) ($($file.Length) bytes)"
