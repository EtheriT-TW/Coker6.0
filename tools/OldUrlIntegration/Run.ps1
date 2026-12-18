#requires -Version 7.0
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path "$PSScriptRoot/../..").Path
$run = 'CokerUrl_' + [guid]::NewGuid().ToString('N')
$root = Join-Path ([IO.Path]::GetTempPath()) $run
$bin = Join-Path $root 'mvc'
$public = Join-Path $root 'public'
$created = $false
function Invoke-Checked([string]$program, [string[]]$arguments) {
    & $program @arguments | Where-Object { $_ -notmatch '^xpath:' }
    if ($LASTEXITCODE -ne 0) { throw "$program failed ($LASTEXITCODE)" }
}
Get-Command SqlLocalDB -ErrorAction Stop | Out-Null
$dotnet = (Get-Command dotnet).Source
$homeDir = Split-Path $dotnet
$compiler = Join-Path $homeDir "sdk/$(dotnet --version)/Roslyn/bincore/csc.dll"
New-Item -ItemType Directory -Path $root -ErrorAction Stop | Out-Null
try {
    foreach ($web in 'MVC','Public') {
        $output = if ($web -eq 'MVC') { $bin } else { $public }
        Invoke-Checked $dotnet @('build', "$repo/src/EtheriT.Coker.Web.$web", '--no-restore', '-o', $output, '-clp:ErrorsOnly')
    }
    $refs = @{}
    foreach ($pack in 'Microsoft.NETCore.App.Ref','Microsoft.AspNetCore.App.Ref') {
        $version = Get-ChildItem "$homeDir/packs/$pack" -Directory -Filter '10.0.*' | Sort-Object { [version]$_.Name } | Select-Object -Last 1
        foreach ($dll in Get-ChildItem "$version/ref/net10.0/*.dll") { $refs[$dll.Name] = $dll.FullName }
    }
    foreach ($dll in Get-ChildItem "$bin/*.dll") {
        if (!$refs.ContainsKey($dll.Name) -and $dll.Name -match '^(EtheriT|AutoMapper|Hangfire|Microsoft\.EntityFrameworkCore|Microsoft\.Data\.SqlClient|Microsoft\.Extensions\.DependencyInjection|Microsoft\.Extensions\.Options|Microsoft\.Extensions\.Configuration|Microsoft\.Extensions\.Logging|Microsoft\.Extensions\.Primitives|Microsoft\.Extensions\.Caching|Microsoft\.Extensions\.Hosting)') {
            $refs[$dll.Name] = $dll.FullName
        }
    }
    $rsp = Join-Path $root 'compile.rsp'
    $refs.Values | ForEach-Object { '/r:"' + $_ + '"' } | Set-Content -LiteralPath $rsp
    Invoke-Checked $dotnet @($compiler,'/nologo','/nostdlib','/nullable:enable','/target:exe',"/out:$bin/Scenario.dll","@$rsp","$PSScriptRoot/Scenario.cs")
    Invoke-Checked SqlLocalDB @('create',$run)
    $created = $true
    Invoke-Checked SqlLocalDB @('start',$run)
    Push-Location $root
    try {
        Invoke-Checked $dotnet @('exec','--runtimeconfig',"$bin/EtheriT.Coker.Web.MVC.runtimeconfig.json",'--depsfile',"$bin/EtheriT.Coker.Web.MVC.deps.json","$bin/Scenario.dll")
    } finally { Pop-Location }
} finally {
    if ($created) {
        Invoke-Checked SqlLocalDB @('stop',$run,'-k')
        Invoke-Checked SqlLocalDB @('delete',$run)
    }
    $resolved = (Resolve-Path -LiteralPath $root).Path
    if ($resolved -eq [IO.Path]::GetFullPath($root) -and (Split-Path $resolved -Leaf) -eq $run) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
