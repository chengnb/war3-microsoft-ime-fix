$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
$build = Join-Path $PSScriptRoot 'build'
New-Item -ItemType Directory -Force -Path $build | Out-Null
$source = Join-Path $PSScriptRoot 'src\War3Ime.cs'
$tests = Join-Path $PSScriptRoot 'tests\War3ImeTests.cs'
$staging = Join-Path $build ("compile-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $staging | Out-Null
$testExe = Join-Path $staging 'War3ImeTests.exe'
$candidate = Join-Path $staging 'War3.exe'
$output = Join-Path $build 'War3.exe'
$flags = @('/nologo', '/codepage:65001', '/platform:x86', '/warnaserror+', '/optimize+')
try {
    & $compiler @flags /target:winexe "/out:$candidate" $source
    if ($LASTEXITCODE -ne 0) { throw 'Failed to build launcher.' }
    & $compiler @flags /define:TEST_BUILD /target:exe /main:War3ImeTests "/out:$testExe" $source $tests
    if ($LASTEXITCODE -ne 0) { throw 'Failed to compile tests.' }
    & $testExe $candidate
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    Copy-Item -LiteralPath $candidate -Destination $output -Force
} finally {
    [IO.File]::Delete($testExe)
    [IO.File]::Delete($candidate)
    [IO.Directory]::Delete($staging)
}
Write-Output 'Built build\War3.exe'
