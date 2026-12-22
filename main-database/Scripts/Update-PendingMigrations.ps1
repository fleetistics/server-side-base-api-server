<#
.SYNOPSIS
    Checks the EF Core model for db-model/main-database against the last migration,
    and scaffolds a new migration (named after the current timestamp) if they differ.

.DESCRIPTION
    Runs `dotnet ef migrations has-pending-model-changes`. If it reports drift,
    runs `dotnet ef migrations add <yyyyMMddHHmmss>`. Never touches the database
    itself - `dotnet ef migrations add` only writes files under Migrations/.

    Intended to run automatically before building/running api-server (see the
    EnsureMigrations target in api-server.csproj). Auto-generated migrations are
    a dev-time convenience, not a substitute for reviewing the diff - check the
    generated file before committing it.
#>

[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$projectDir = Join-Path $PSScriptRoot '..'

Push-Location $projectDir
try {
    # dotnet-ef is a local tool (.config/dotnet-tools.json); without a restore
    # `dotnet ef` fails and the check below would never run.
    $restoreOutput = & dotnet tool restore 2>&1
    if ($LASTEXITCODE -ne 0) {
        Write-Host ($restoreOutput | Out-String)
        throw "dotnet tool restore failed - cannot run dotnet ef."
    }

    Write-Host "Checking for pending EF Core model changes (main-database)..."

    # Build first and run `dotnet ef` with --no-build: when `dotnet ef` builds itself, a failure is
    # reported only as "Build failed" and the compiler or file-lock error is lost.
    $buildOutput = & dotnet build main-database.csproj --nologo 2>&1
    if ($LASTEXITCODE -ne 0) {
        $errorLines = @($buildOutput | ForEach-Object { "$_" } | Where-Object { $_ -match '(?i)\berror\b' } | Select-Object -Unique)
        if ($errorLines.Count -eq 0) { $errorLines = @($buildOutput | ForEach-Object { "$_" }) }
        $errorLines | ForEach-Object { Write-Host $_ }
        throw "dotnet build of main-database failed - cannot check for pending model changes. See the errors above."
    }

    $output = & dotnet ef migrations has-pending-model-changes --project . --startup-project . --no-build 2>&1
    $exitCode = $LASTEXITCODE
    $outputText = ($output | Out-String)

    if ($exitCode -eq 0) {
        Write-Host "No pending model changes."
        exit 0
    }

    if ($outputText -notmatch 'Changes have been made to the model since the last migration') {
        Write-Host $outputText
        throw "dotnet ef migrations has-pending-model-changes failed unexpectedly - not a plain pending-changes result. See output above."
    }

    $migrationName = Get-Date -Format 'yyyyMMddHHmmss'
    Write-Host "Pending model changes detected. Creating migration '$migrationName'..."

    & dotnet ef migrations add $migrationName --project . --startup-project . --no-build
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet ef migrations add failed for '$migrationName'."
    }

    Write-Host "Migration '$migrationName' created under Migrations/. Review it before committing."
}
finally {
    Pop-Location
}
