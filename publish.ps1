param(
    [ValidateSet('Release', 'Debug')]
    [string]$Configuration = 'Release'
)

$project = Join-Path $PSScriptRoot 'src/ScrollX.csproj'
$output = Join-Path $PSScriptRoot "artifacts/$Configuration"

if ($Configuration -eq 'Release') {
    dotnet publish $project -c Release -r win-x64 --self-contained `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:IncludeAllContentForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:DebugSymbols=false -p:DebugType=None -o $output
} else {
    dotnet publish $project -c Debug -r win-x64 --self-contained -o $output
}
$publishExitCode = $LASTEXITCODE
if ($Configuration -eq 'Release' -and $publishExitCode -eq 0) {
    Get-ChildItem $output -Filter '*.pdb' -File | Remove-Item -Force
}
exit $publishExitCode
