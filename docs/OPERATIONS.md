# PostgreSQL backup and restore

Use PostgreSQL client tools from the same major version as the server. Both scripts accept an optional PgBin path; otherwise pg_dump, pg_restore and psql must be on PATH. Set PGHOST, PGPORT, PGUSER and PGPASSWORD in the current shell or use a private pgpass file. Do not put credentials in arguments, committed files or transcript logs.

PowerShell example:

    $env:PGHOST = '127.0.0.1'
    $env:PGPORT = '5432'
    $env:PGUSER = 'uretimerp'
    $env:PGPASSWORD = '<your private password>'
    ./scripts/backup-postgres.ps1 -Database uretimerp -Output 'C:\private-backups\uretimerp-2026-10-23.dump'
    ./scripts/restore-postgres.ps1 -TargetDatabase uretimerp_restore_check -Archive 'C:\private-backups\uretimerp-2026-10-23.dump'

The backup script refuses to overwrite an existing archive. The restore script refuses to write into an existing database and creates a new target. pg_restore uses --exit-on-error; if it fails, inspect that new target before retrying. Restrict access to the archive, which contains business and identity data. A successful command is insufficient by itself: compare row counts, migration history, constraints and a representative business workflow in the restored database before considering a recovery complete.

M8 verification used a new isolated source database with all 11 migration rows and one synthetic Catalog item. pg_dump 17.11 created a 137,777-byte custom archive, pg_restore 17.11 loaded a separate new database, and source/target both had the item and 11 migration rows. A second restore to the existing target was rejected. Both temporary databases were removed after verification. The development database was not used.
