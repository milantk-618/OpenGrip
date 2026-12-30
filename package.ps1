$ErrorActionPreference = "Stop"
Push-Location $PSScriptRoot
try {
    & "$PSScriptRoot\build.ps1" -Test
    $dist = Join-Path $PSScriptRoot "dist"
    New-Item -ItemType Directory -Path $dist -Force | Out-Null
    $stage = Join-Path $PSScriptRoot ("bin\pkg-" + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $stage,"$stage\docs","$stage\assets" | Out-Null
    Copy-Item bin\OpenGrip.exe $dist
    Copy-Item bin\OpenGrip.exe,README.md,LICENSE,CHANGELOG.md,NOTICE.md,PRIVACY.md $stage
    Copy-Item docs\audio.md,docs\guide.md,docs\build.md,docs\english.md,docs\hooks.md,docs\vibration.png,docs\audio.png,docs\touchpad.png,docs\controls.svg "$stage\docs"
    Copy-Item assets\OpenGrip.png "$stage\assets"
    $zip = 'OpenGrip-1.3.0-win-x64.zip'
    Compress-Archive -Path "$stage\*" -DestinationPath "$dist\$zip" -Force
    $lines = foreach ($name in @('OpenGrip.exe',$zip)) {
        $sum = (Get-FileHash "$dist\$name" -Algorithm SHA256).Hash.ToLowerInvariant()
        "$sum  $name"
    }
    $lines | Set-Content "$dist\SHA256SUMS.txt" -Encoding ASCII
    $lines
} finally { Pop-Location }
