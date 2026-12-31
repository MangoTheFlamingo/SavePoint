param([switch]$NoRestore)

$ErrorActionPreference = 'Stop'
Push-Location (Join-Path $PSScriptRoot '..')
try {
    if (!$NoRestore) {
        dotnet restore Savepoint.csproj -r win-x64 -p:Standalone=true
        if ($LASTEXITCODE) { throw 'Could not restore the Windows runtime packs.' }
    }

    # Assemble redistribution notices from the packages selected by this SDK.
    $assets = Get-Content -Raw -LiteralPath obj/project.assets.json | ConvertFrom-Json
    $roots = $assets.packageFolders.PSObject.Properties.Name
    $runtimePacks = $assets.project.frameworks.'net10.0-windows'.downloadDependencies
    function Read-PackageNotice($package, $file) {
        foreach ($root in $roots) {
            $path = Join-Path $root "$package/$file"
            if (Test-Path -LiteralPath $path -PathType Leaf) {
                return [IO.File]::ReadAllText($path)
            }
        }
        throw "Missing notice for $package/$file"
    }

    $sections = foreach ($name in 'Microsoft.NETCore.App.Runtime.win-x64','Microsoft.WindowsDesktop.App.Runtime.win-x64') {
        $pack = $runtimePacks | Where-Object { $_.name -eq $name }
        if (!$pack) { throw "Restore with -p:Standalone=true to get $name" }
        $version = $pack.version.Split(',')[0].TrimStart('[')
        "$name $version"
        if ($name -like 'Microsoft.NETCore.*') {
            Read-PackageNotice "$name/$version" 'LICENSE.TXT'
            Read-PackageNotice "$name/$version" 'THIRD-PARTY-NOTICES.TXT'
        } else {
            Read-PackageNotice "$name/$version" 'LICENSE'
        }
    }
    $web = $assets.libraries.PSObject.Properties.Name | Where-Object { $_ -like 'Microsoft.Web.WebView2/*' }
    $sections += $web
    $sections += Read-PackageNotice $web 'LICENSE.txt'
    $sections += Read-PackageNotice $web 'NOTICE.txt'
    # Bundle only the official executable, never the developer's local GH config.
    $ghVersion = '2.108.0'
    $ghDigest = 'fbf16c540c4c167fd0b55da15e52cd62ee47a36bdb54e3092583699eff301ef7'
    $archive = "gh_$($ghVersion)_windows_amd64.zip"
    $cache = Join-Path (Resolve-Path obj).Path $archive
    if (!(Test-Path -LiteralPath $cache)) {
        Invoke-WebRequest -UseBasicParsing -Uri "https://github.com/cli/cli/releases/download/v$ghVersion/$archive" -OutFile $cache
    }
    if ((Get-FileHash -Algorithm SHA256 -LiteralPath $cache).Hash -ne $ghDigest) {
        throw "GitHub CLI checksum mismatch. Check $cache before retrying."
    }
    Expand-Archive -LiteralPath $cache -DestinationPath obj/github-cli -Force
    $sections += "GitHub CLI $ghVersion (https://github.com/cli/cli)"
    $sections += Get-Content -LiteralPath obj/github-cli/LICENSE -Raw -Encoding UTF8
    $sections | Set-Content -LiteralPath obj/THIRD-PARTY-NOTICES.txt -Encoding UTF8

    $version = ([xml](Get-Content Savepoint.csproj -Raw)).Project.PropertyGroup[0].Version
    $folder = "dist/v$version"
    $stage = "obj/standalone-$([guid]::NewGuid().ToString('N'))"
    dotnet publish Savepoint.csproj -c Release -r win-x64 -p:Standalone=true --no-restore -o $stage
    if ($LASTEXITCODE) { throw 'Publish failed.' }
    if (@(Get-ChildItem -LiteralPath $stage -Force).Count -ne 1) {
        throw 'Expected one executable. Check for loose dependencies before uploading.'
    }
    New-Item -ItemType Directory -Path $folder -Force | Out-Null
    $file = 'SAVEPOINT-Windows-x64.exe'
    Copy-Item -LiteralPath "$stage/Savepoint.exe" -Destination "$folder/$file" -Force
    $hash = (Get-FileHash -LiteralPath "$folder/$file" -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $file" | Set-Content -Encoding ASCII -LiteralPath "$folder/SHA256SUMS.txt"
    Get-ChildItem -LiteralPath "$folder/$file","$folder/SHA256SUMS.txt" | Select-Object Name,Length
} finally {
    Pop-Location
}
