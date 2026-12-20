param([Parameter(Mandatory)] [string]$CheckRoot, [string]$Jdk = $env:JAVA_HOME)
$ErrorActionPreference="Stop"
$project=Get-ChildItem -LiteralPath $CheckRoot -Directory -Filter "pocket_order-Fabric-*" | Sort-Object Name -Descending | Select-Object -First 1
$source=Get-Content -LiteralPath (Join-Path $project.FullName "src/main/java/studio/modforge/m_pocket_order/Flows.java")
$work=New-Item -ItemType Directory -Path (Join-Path $CheckRoot "inventory-test") -Force
$lines=$source | Where-Object {$_ -notmatch '^(package |import net\.minecraft\.)'}
$fixture=Get-Content -LiteralPath "$PSScriptRoot/InventoryHarness.java"
[IO.File]::WriteAllLines("$work/Flows.java",[string[]]($lines+$fixture),[Text.UTF8Encoding]::new($false))
& "$Jdk/bin/javac.exe" -encoding UTF-8 -d $work.FullName "$work/Flows.java"
if($LASTEXITCODE){throw "Inventory test compilation failed"}
& "$Jdk/bin/java.exe" -cp $work.FullName InventoryHarness
if($LASTEXITCODE){throw "Inventory test failed"}
$keySource=Get-Content -LiteralPath (Join-Path $project.FullName "src/main/java/studio/modforge/m_pocket_order/hooks/KeyHook.java")
$keyLogic=$keySource | Where-Object {$_ -notmatch '^\s*(package |import |@)'}
$keyFixture=Get-Content -LiteralPath "$PSScriptRoot/KeyHarness.java"
[IO.File]::WriteAllLines("$work/KeyHook.java",[string[]]($keyLogic+$keyFixture),[Text.UTF8Encoding]::new($false))
& "$Jdk/bin/javac.exe" -encoding UTF-8 -d $work.FullName "$work/KeyHook.java"
if($LASTEXITCODE){throw "Keyboard test compilation failed"}
& "$Jdk/bin/java.exe" -cp $work.FullName KeyHarness
if($LASTEXITCODE){throw "Keyboard test failed"}
