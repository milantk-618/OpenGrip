param([switch]$Test)
$ErrorActionPreference = "Stop"
Push-Location $PSScriptRoot
try {
    $fx = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319"
    $csc = Join-Path $fx "csc.exe"
    if (!(Test-Path $csc)) { throw "64-bit .NET Framework compiler not found." }
    New-Item -ItemType Directory -Path bin -Force | Out-Null
    & $csc /nologo /target:winexe /platform:x64 /optimize+ /win32icon:assets\app.ico /win32manifest:src\app.manifest /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll /r:"$fx\WPF\UIAutomationClient.dll" /r:"$fx\WPF\UIAutomationTypes.dll" /r:"$fx\WPF\WindowsBase.dll" /out:bin\OpenGrip.exe src\OpenGrip.cs
    if ($LASTEXITCODE -ne 0) { throw "Build failed." }
    if ($Test) {
        $dir = Join-Path $PSScriptRoot ("bin\test-" + [guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $dir | Out-Null
        Copy-Item bin\OpenGrip.exe "$dir\Verify.exe"
        New-Item -ItemType File -Path "$dir\test-only.flag" | Out-Null
        $p = Start-Process "$dir\Verify.exe" -ArgumentList '--test' -WindowStyle Hidden -PassThru -Wait
        if ($p.ExitCode -ne 0) { throw "Test failed with exit $($p.ExitCode). Inspect $dir" }
        $log = Get-Content "$dir\layout.log"
        if (($log -match '^overflow') -or @($log -match '^ok ').Count -ne 5) { throw "Layout failed. Inspect $dir" }
        $log
        Write-Output "PASS $dir"
    }
    Get-FileHash bin\OpenGrip.exe -Algorithm SHA256
} finally { Pop-Location }
