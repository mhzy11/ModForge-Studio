param([Parameter(Mandatory)] [string]$CheckRoot, [string]$Jdk = $env:JAVA_HOME)
$ErrorActionPreference="Stop"
$project=Get-ChildItem -LiteralPath $CheckRoot -Directory -Filter "vein_harvest-Fabric-*" | Sort-Object Name -Descending | Select-Object -First 1
$source=Get-Content -LiteralPath (Join-Path $project.FullName "src/main/java/studio/modforge/m_vein_harvest/Flows.java")
$work=New-Item -ItemType Directory -Path (Join-Path $CheckRoot "simulation") -Force
# Only substitute Minecraft types. The generated dispatcher and mining code are compiled unchanged.
$lines=$source | Where-Object {$_ -notmatch '^(package |import net\.minecraft\.)'}
$fixture=Get-Content -LiteralPath "$PSScriptRoot/MiningHarness.java"
[IO.File]::WriteAllLines("$work/Flows.java",[string[]]($lines+$fixture),[Text.UTF8Encoding]::new($false))
& "$Jdk/bin/javac.exe" -encoding UTF-8 -d $work.FullName "$work/Flows.java"
if($LASTEXITCODE){throw "Unable to compile the generated mining logic"}
& "$Jdk/bin/java.exe" -cp $work.FullName MiningHarness
if($LASTEXITCODE){throw "Mining simulation failed"}
