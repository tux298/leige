param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'build'))
$ErrorActionPreference = 'Stop'
$compiler = Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'csc.exe'
if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The Windows .NET Framework 4.x C# compiler was not found.'
}
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$target = Join-Path (Resolve-Path -LiteralPath $OutputDirectory).Path 'classmate-pointer-companion.exe'
$source = Join-Path $PSScriptRoot 'src\Companion.cs'
$image = Join-Path $PSScriptRoot 'assets\mascot.png'
$icon = Join-Path $PSScriptRoot 'assets\mascot.ico'
& $compiler /nologo /target:winexe /optimize+ "/out:$target" "/win32icon:$icon" "/resource:$image,mascot.png" $source
if ($LASTEXITCODE -ne 0) { throw "C# compilation failed with exit code $LASTEXITCODE." }
Write-Output $target
