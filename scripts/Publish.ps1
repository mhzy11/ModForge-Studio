# Run from the repository root on Windows with the .NET 10 SDK.
param([switch]$Offline)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/..").Path
$version=([xml](Get-Content "$root/ModForgeStudio.csproj" -Raw)).Project.PropertyGroup.Version
$release=Join-Path $root "artifacts/Release-$version"
$check=Join-Path $root ("artifacts/verify-"+[Guid]::NewGuid().ToString('N'))
New-Item -Path $release -ItemType Directory -Force | Out-Null
New-Item -Path $check -ItemType Directory | Out-Null
$extra=@()
if($Offline){$extra=@('--source',$check,'-p:NuGetAudit=false')}
dotnet publish "$root/ModForgeStudio.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:UseSharedCompilation=false -o "$check/publish" @extra
if($LASTEXITCODE){throw "Publish failed"}
$exe="$release/ModForgeStudio-$version-win-x64.exe"
Copy-Item -LiteralPath "$check/publish/ModForgeStudio.exe" -Destination $exe -Force
$process=Start-Process -FilePath $exe -WorkingDirectory $check -ArgumentList '--verify','generated' -PassThru -Wait -WindowStyle Hidden
if($process.ExitCode -ne 0 -or (Get-Content "$check/generated/result.txt" -Raw) -ne 'PASS'){throw "Self-test failed in $check"}
Copy-Item -LiteralPath "$check/generated/PocketOrder.mfs" -Destination $release -Force
Copy-Item -LiteralPath "$check/generated/OrganizeBag.mfn" -Destination $release -Force
Copy-Item -LiteralPath "$check/generated/sharp_shift.mfs","$check/generated/held_demo.mfs" -Destination $release -Force
Copy-Item -LiteralPath "$check/generated/method_demo.mfs","$check/generated/SlotCount.mfn" -Destination $release -Force
Write-Output "Verified $exe"
Write-Output "CheckRoot=$check/generated"
