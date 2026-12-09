$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
Push-Location -LiteralPath $PSScriptRoot
try {
    & $compiler /nologo /target:winexe /out:RonaldoPet.exe "/lib:$framework\WPF" '/reference:PresentationCore.dll,PresentationFramework.dll,WindowsBase.dll,System.Xaml.dll,UIAutomationClient.dll,UIAutomationTypes.dll' Pet.cs
    if ($LASTEXITCODE) { throw 'RonaldoPet.exe build failed.' }
    & $compiler /nologo /target:winexe /out:PetLauncher.exe PetLauncher.cs
    if ($LASTEXITCODE) { throw 'PetLauncher.exe build failed.' }
}
finally {
    Pop-Location
}
