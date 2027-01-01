param([switch]$Offline, [switch]$Test, [switch]$Preview, [switch]$Transition, [switch]$Win7, [switch]$VerifyUI)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    if ($VerifyUI) { $Test = $true; $Preview = $true }
    if ($Transition -and ($Preview -or $Win7)) { throw 'Transition requires a regular Windows 10/11 build.' }
    $hash = 'D684DD566FF286A4C4FC5615E06455058859F01E98142E2853468A9509AC3D70'
    $package = Join-Path $PSScriptRoot 'payload\flowseal.zip'
    if (!(Test-Path -LiteralPath $package)) {
        if ($Offline) { throw 'payload/flowseal.zip is missing.' }
        New-Item -ItemType Directory -Path payload -Force | Out-Null
        Invoke-WebRequest -UseBasicParsing -Uri 'https://github.com/Flowseal/zapret-discord-youtube/releases/download/2.0.0/zapret-discord-youtube-2.0.0.zip' -OutFile $package
    }
    if ((Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash -ne $hash) { throw 'Unexpected SHA-256 for the Flowseal ZIP.' }
    $options = @()
    if ($Offline) { $options += '-p:NuGetAudit=false' }
    if ($Test) {
        dotnet run --project tests/Tests.csproj @options
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed' }
    }
    $options += "-p:Win7=$Win7"
    $out = if ($Preview) { 'build\preview' } else { 'build\publish' }
    if ($Win7) { $out += '-win7' }
    dotnet publish src/Zapret.Desktop/Zapret.Desktop.csproj -c Release "-p:Preview=$Preview" @options -o $out
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed' }
    if ($Preview) {
        $exe = Join-Path $out 'Zapret.exe'
        Get-FileHash -LiteralPath $exe
        if ($VerifyUI) {
            $log = Join-Path $out 'preview.txt'
            if (Test-Path -LiteralPath $log) { Remove-Item -LiteralPath $log }
            $window = Start-Process -FilePath (Resolve-Path -LiteralPath $exe).Path -WindowStyle Hidden -PassThru
            try {
                if (!$window.WaitForExit(90000)) { throw "Preview timeout. Check $log" }
                if ($window.ExitCode -ne 0 -or !(Test-Path -LiteralPath $log) -or
                    (Get-Content -LiteralPath $log -Tail 1) -ne 'Close passed') {
                    throw "WebView2 checks failed. Check $log"
                }
                Write-Output 'WebView2 checks passed'
            } finally { $window.Dispose() }
        }
    }
    elseif ($Win7) {
        New-Item -ItemType Directory -Path dist\win7 -Force | Out-Null
        Copy-Item -LiteralPath (Join-Path $out 'Zapret.exe') -Destination 'dist\win7\ZapretUI.exe' -Force
        Get-FileHash -LiteralPath 'dist\win7\ZapretUI.exe'
    }
    else {
        New-Item -ItemType Directory -Path dist -Force | Out-Null
        Copy-Item -LiteralPath 'build\publish\Zapret.exe' -Destination 'dist\ZapretUI.exe' -Force
        $built = Get-FileHash -LiteralPath 'dist\ZapretUI.exe'
        # Синхронизируем ранее выданную копию, если она ещё используется.
        $overview = 'dist\overview\ZapretUI.exe'
        if (Test-Path -LiteralPath $overview -PathType Leaf) {
            Copy-Item -LiteralPath 'dist\ZapretUI.exe' -Destination $overview -Force
            if ((Get-FileHash -LiteralPath $overview).Hash -ne $built.Hash) {
                throw 'Копия в dist\overview не совпадает с основной сборкой.'
            }
        }
        $built
        if ($Transition) {
            New-Item -ItemType Directory -Path build\transition -Force | Out-Null
            foreach ($name in 'ZapretUI.exe','Zapret-UI.exe') {
                Copy-Item -LiteralPath 'dist\ZapretUI.exe' -Destination (Join-Path 'build\transition' $name) -Force
            }
            if ((Get-FileHash 'build\transition\ZapretUI.exe').Hash -ne (Get-FileHash 'build\transition\Zapret-UI.exe').Hash) {
                throw 'Transition files do not match'
            }
        }
    }
} finally { Pop-Location }
