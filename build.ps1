$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
$build = Join-Path $PSScriptRoot 'build'
New-Item -ItemType Directory -Force -Path $build | Out-Null
$source = Join-Path $PSScriptRoot 'src\War3Ime.cs'
$tests = Join-Path $PSScriptRoot 'tests\War3ImeTests.cs'
$testExe = Join-Path $build 'War3ImeTests.exe'
$output = Join-Path $PSScriptRoot 'War3微软拼音.exe'
$flags = @('/nologo', '/codepage:65001', '/platform:anycpu', '/warnaserror+', '/optimize+')
& $compiler @flags /target:exe /main:War3ImeTests "/out:$testExe" $source $tests
if ($LASTEXITCODE -ne 0) { throw 'Failed to compile tests.' }
& $testExe
if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
& $compiler @flags /target:winexe "/out:$output" $source
if ($LASTEXITCODE -ne 0) { throw 'Failed to build launcher.' }
Get-FileHash -LiteralPath $output | Format-List Path, Hash
