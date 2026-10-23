param(
    [Parameter(Mandatory = $true)][ValidatePattern('^[a-z][a-z0-9_]*$')][string]$TargetDatabase,
    [Parameter(Mandatory = $true)][string]$Archive,
    [string]$PgBin = ''
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $Archive -PathType Leaf)) { throw 'Backup archive not found.' }
$psql = if ($PgBin) { Join-Path $PgBin 'psql.exe' } else { 'psql' }
$restore = if ($PgBin) { Join-Path $PgBin 'pg_restore.exe' } else { 'pg_restore' }
$exists = & $psql --dbname=postgres --no-psqlrc --tuples-only --no-align --command="SELECT 1 FROM pg_database WHERE datname = '$TargetDatabase'"
if ($LASTEXITCODE -ne 0) { throw 'Could not verify target database.' }
if ($exists -match '1') { throw 'Target database already exists. Restore requires a new database.' }
& $psql --dbname=postgres --no-psqlrc --set=ON_ERROR_STOP=1 --command="CREATE DATABASE $TargetDatabase"
if ($LASTEXITCODE -ne 0) { throw 'Could not create target database.' }
& $restore --no-owner --no-privileges --exit-on-error --dbname=$TargetDatabase $Archive
if ($LASTEXITCODE -ne 0) { throw "pg_restore failed with exit code $LASTEXITCODE; inspect the new target database before retrying." }
Write-Output "Archive restored into new database: $TargetDatabase"
