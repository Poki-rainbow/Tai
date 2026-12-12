$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot/.."
nuget restore Tai.sln -NonInteractive -Verbosity quiet
if ($LASTEXITCODE) { throw 'Restore failed' }
foreach ($project in 'UI','TaiBug') {
    msbuild "$project/$project.csproj" /m /p:Configuration=Release /p:Platform=AnyCPU /v:minimal
    if ($LASTEXITCODE) { throw "Build failed for $project" }
}
Get-ChildItem 'UI/bin/Release','Core/bin/Release' -Recurse -Name
Get-ChildItem 'C:\Program Files (x86)\Inno Setup 6\Languages' -Name
& "$PSScriptRoot/package.ps1"
