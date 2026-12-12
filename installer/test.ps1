$ErrorActionPreference = 'Stop'
$target = Join-Path $env:LOCALAPPDATA 'Programs\Tai 升级测试'
$setup = (Get-Item dist/*-Setup.exe).FullName
function Invoke-Setup($file, $arguments) {
    $log = Join-Path $env:RUNNER_TEMP 'setup.log'
    Write-Host "Testing $file $arguments"
    $proc = Start-Process $file -ArgumentList "/LOG=`"$log`" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART $arguments" -Wait -PassThru -WindowStyle Hidden
    if ($proc.ExitCode) {
        Get-Content $log -Tail 30
        throw "Exit $($proc.ExitCode) from $file"
    }
}
$dirArg = '/DIR="' + $target + '"'
Invoke-Setup $setup $dirArg
if (!(Test-Path "$target/Tai.exe")) { throw 'Missing executable' }
New-Item -ItemType Directory "$target/Data","$target/AppIcons" | Out-Null
$files = 'Data/data.db','Data/AppConfig.json','AppIcons/test.png'
foreach ($f in $files) { Set-Content "$target/$f" $f }
$locations = Join-Path $env:RUNNER_TEMP 'locations.txt'
& ./stage/TaiPortable.exe $locations
if ($LASTEXITCODE -or (Get-Content $locations)[0] -ne $target) { throw 'Registered path not preferred' }
Invoke-Setup $setup $dirArg
$backup = (Get-Item "$target/TaiBackups/*").FullName
if (!$backup) { throw 'Missing backup' }
Invoke-Setup "$target/unins000.exe" ''
if (Test-Path "$target/Tai.exe") { throw 'Uninstall failed' }

# Recreate an unregistered portable installation, including a nested backup.
Copy-Item stage/Tai/Tai.exe,stage/Tai/Core.dll $target
New-Item -ItemType Directory "$target/Data/Backups" | Out-Null
Set-Content "$target/Data/Backups/old.db" 'old'
& ./stage/TaiPortable.exe $locations
if ($LASTEXITCODE -or (Get-Content $locations) -notcontains $target) { throw 'Portable install not detected' }
$dest = Join-Path $env:LOCALAPPDATA 'Programs\Tai 迁移测试'
& ./stage/TaiPortable.exe $target $dest
if ($LASTEXITCODE -or (Get-Content "$dest/Data/Backups/old.db") -ne 'old') { throw 'Migration failed' }
foreach ($invalid in $dest, "$target/Data/recursive") {
    & ./stage/TaiPortable.exe $target $invalid
    if (!$LASTEXITCODE) { throw "Unsafe migration accepted: $invalid" }
}
$global:LASTEXITCODE = 0
foreach ($f in $files) {
    foreach ($root in $target,$backup,$dest) {
        if ((Get-Content "$root/$f") -ne $f) { throw "Changed $f" }
    }
}
