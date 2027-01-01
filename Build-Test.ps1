param(
    [Parameter(Mandatory=$true)][string]$MeitouDir,
    [Parameter(Mandatory=$true)][string]$MeitouSource
)
$ErrorActionPreference = 'Stop'
$refs = (Resolve-Path -LiteralPath $MeitouDir).Path
$repo = (Resolve-Path -LiteralPath $MeitouSource).Path
Push-Location $PSScriptRoot
try {
    foreach ($proj in 'tests/Check.csproj','src/RangedWeaponExpansion_Meitou.csproj') {
        dotnet build $proj -c Release --disable-build-servers "-p:MeitouDir=$refs" "-p:MeitouSource=$repo" "-p:RestoreSources=$refs" -p:NuGetAudit=false -p:UseSharedCompilation=false
        if ($LASTEXITCODE) { throw "Build failed: $proj" }
        if ($proj -like 'tests*') {
            dotnet tests/bin/Release/net11.0/Check.dll init
            if ($LASTEXITCODE) { throw "FCS init failed" }
        }
    }
    dotnet tests/bin/Release/net11.0/Check.dll check
    if ($LASTEXITCODE) { throw "Checks failed" }
} finally { Pop-Location }
