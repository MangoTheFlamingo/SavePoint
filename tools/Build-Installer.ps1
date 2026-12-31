param([string]$Compiler = 'ISCC.exe')

$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '..')
try {
    $version = ([xml](Get-Content Savepoint.csproj -Raw)).Project.PropertyGroup[0].Version
    $dir = "dist/v$version"
    $portable = "$dir/SAVEPOINT-Windows-x64.exe"
    $setup = "$dir/SAVEPOINT-Setup-Windows-x64.exe"
    if (!(Test-Path -LiteralPath $portable -PathType Leaf)) {
        throw 'Run tools\Publish.ps1 first to build the Windows app.'
    }
    if ((Get-Item -LiteralPath $portable).VersionInfo.FileVersion -ne "$version.0") {
        throw 'The executable version must match Savepoint.csproj.'
    }
    $expected = (Get-Content -LiteralPath "$dir/SHA256SUMS.txt" | Where-Object { $_ -match '  SAVEPOINT-Windows-x64\.exe$' })
    $actual = (Get-FileHash -Algorithm SHA256 -LiteralPath $portable).Hash.ToLowerInvariant()
    if ($expected -ne "$actual  SAVEPOINT-Windows-x64.exe") {
        throw 'The published executable does not match SHA256SUMS.txt.'
    }

    & $Compiler '--quiet-progress' '--no-ide-signtools' "--define=AppRelease=$version" 'tools\installer\Savepoint.iss'
    if ($LASTEXITCODE) { throw "Inno Setup failed with exit code $LASTEXITCODE" }
    $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $setup).Hash.ToLowerInvariant()
    "$hash  SAVEPOINT-Setup-Windows-x64.exe" | Set-Content -Encoding ASCII -LiteralPath "$setup.sha256"
    Get-Item -LiteralPath $setup,"$setup.sha256" | Select-Object Name,Length
} finally {
    Pop-Location
}
