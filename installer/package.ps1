$ErrorActionPreference = 'Stop'
$version = (Get-Item UI/bin/Release/Tai.exe).VersionInfo.ProductVersion
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Invalid version $version" }
if ($env:GITHUB_REF_TYPE -eq 'tag' -and $env:GITHUB_REF_NAME -cne "v$version") {
    throw "Expected tag v$version"
}
New-Item -ItemType Directory stage,dist | Out-Null
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /out:stage\TaiPortable.exe installer\Portable.cs
if ($LASTEXITCODE) { throw 'Portable helper compilation failed' }
Copy-Item UI/bin/Release stage/Tai -Recurse -Exclude *.pdb,*.xml
Copy-Item TaiBug/bin/Release/TaiBug.exe*,LICENSE,privacy.txt stage/Tai
foreach ($required in 'Tai.exe','TaiBug.exe','Core.dll','x86/SQLite.Interop.dll','x64/SQLite.Interop.dll') {
    if (!(Test-Path "stage/Tai/$required")) { throw "Missing $required" }
}
foreach ($excluded in 'Data','AppIcons','Updater.exe','TaiBackups') {
    if (Test-Path "stage/Tai/$excluded") { throw "Unexpected $excluded" }
}
Compress-Archive stage/Tai "dist/Tai-v$version-Windows.zip"
Invoke-WebRequest 'https://raw.githubusercontent.com/jrsoftware/issrc/c2913c993858a781fcb455bac8b8949c1c366cb8/Files/Languages/Unofficial/ChineseSimplified.isl' -OutFile stage/ChineseSimplified.isl
& 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe' "/DVersion=$version" installer/Tai.iss
if ($LASTEXITCODE) { throw 'Installer compilation failed' }
Get-FileHash dist/* | ForEach-Object { "$($_.Hash)  $(Split-Path $_.Path -Leaf)" } |
    Set-Content dist/SHA256SUMS.txt -Encoding ascii
