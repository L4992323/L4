# Gera o instalador do launcher: dist\BLACK-HOLE-Setup-<versao>.exe
# Versão nova: subir <Version> em src\BlackHoleLauncher.csproj e rodar de novo.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
[xml]$proj = Get-Content "$root\src\BlackHoleLauncher.csproj"
$version = $proj.Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$publish = "$root\dist\app"
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }

# Compila numa pasta própria: funciona mesmo com o launcher de teste (src\bin) aberto.
dotnet publish "$root\src\BlackHoleLauncher.csproj" -c Release -o $publish -p:DebugType=none "-p:BaseOutputPath=$root\dist\bin\"
if ($LASTEXITCODE -ne 0) { throw "dotnet publish falhou" }

$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 não encontrado (winget install JRSoftware.InnoSetup)" }

& $iscc "/DVersion=$version" "/DDistDir=$publish" "/DOutDir=$root\dist" "$root\installer\BLACK-HOLE.iss"
if ($LASTEXITCODE -ne 0) { throw "ISCC falhou" }
Get-Item "$root\dist\BLACK-HOLE-Setup-$version.exe" | Select-Object Name, @{n='MB';e={[math]::Round($_.Length/1MB,1)}}
