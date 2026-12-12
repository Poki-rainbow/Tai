$ErrorActionPreference = 'Stop'
$target = Join-Path $env:RUNNER_TEMP 'Tai 升级测试'
$setup = (Get-Item dist/*-Setup.exe).FullName
function Invoke-Setup($file, $arguments) {
    $proc = Start-Process $file -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART $arguments" -Wait -PassThru -WindowStyle Hidden
    if ($proc.ExitCode) { throw "Exit $($proc.ExitCode) from $file" }
}
$dirArg = '/DIR="' + $target + '"'
Invoke-Setup $setup $dirArg
if (!(Test-Path "$target/Tai.exe")) { throw 'Missing executable' }
New-Item -ItemType Directory "$target/Data","$target/AppIcons" | Out-Null
$files = 'Data/data.db','Data/AppConfig.json','AppIcons/test.png'
foreach ($f in $files) { Set-Content "$target/$f" $f }
Invoke-Setup $setup $dirArg
$backup = (Get-Item "$target/TaiBackups/*").FullName
if (!$backup) { throw 'Missing backup' }
Invoke-Setup "$target/unins000.exe" ''
if (Test-Path "$target/Tai.exe") { throw 'Uninstall failed' }
foreach ($f in $files) {
    foreach ($root in $target,$backup) {
        if ((Get-Content "$root/$f") -ne $f) { throw "Changed $f" }
    }
}
