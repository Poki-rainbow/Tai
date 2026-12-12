$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot/.."
nuget restore Tai.sln -NonInteractive -Verbosity quiet
if ($LASTEXITCODE) { throw 'Restore failed' }
foreach ($project in 'UI','TaiBug') {
    msbuild "$project/$project.csproj" /m /p:Configuration=Release /p:Platform=AnyCPU /v:minimal
    if ($LASTEXITCODE) { throw "Build failed for $project" }
}
& "$PSScriptRoot/package.ps1"
