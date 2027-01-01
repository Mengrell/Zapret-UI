# Проверяем кнопки обновления в WebView2 на локальных релизах без сетевых запросов и изменений служб.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$targetVersion = ([xml](Get-Content -LiteralPath "$root/Directory.Build.props" -Raw)).Project.PropertyGroup.Version
$work = Join-Path $PSScriptRoot ('obj\transition-' + [Guid]::NewGuid().ToString('N'))
$old = Join-Path $work 'legacy'
New-Item -ItemType Directory -Path $old | Out-Null
Write-Output $work
$archive = Join-Path $work 'source.zip'
git -C $root archive --format=zip -o $archive v1.0.0
if ($LASTEXITCODE) {throw 'Cannot export 1.0.0'}
Expand-Archive -LiteralPath $archive -DestinationPath $old
# Для актуальной версии тестовый источник подключается только при сборке Preview.
# Для v1.0.0 меняем сетевой код в распакованном архиве, не затрагивая рабочие файлы.
New-Item -ItemType Directory -Path "$old\payload" -Force | Out-Null
Copy-Item -LiteralPath "$root\payload\flowseal.zip" -Destination "$old\payload"
$scenario = [IO.File]::ReadAllText("$PSScriptRoot\Transition\Scenario.cs")
[IO.File]::WriteAllText("$old\tests\Preview.cs", $scenario.Replace('ZapretProfile','Project'))
$fixture = [IO.File]::ReadAllText("$PSScriptRoot\Transition\ReleaseSource.cs")
[IO.File]::WriteAllText("$old\ReleaseSource.cs", $fixture.Replace('ReleaseTransfer.ReadLimited(data, limit, progress, CancellationToken.None)','Task.FromResult(data.ToArray())'))
function Set-LegacyTransport([string]$file, [string]$start, [string]$end, [string]$body) {
    $source = [IO.File]::ReadAllText($file)
    $i = $source.IndexOf($start)
    $j = $source.IndexOf($end)
    if ($i -lt 0 -or $j -le $i) { throw "Unknown legacy adapter in $file" }
    [IO.File]::WriteAllText($file, $source.Substring(0,$i) + $body + [Environment]::NewLine + $source.Substring($j))
}
Set-LegacyTransport "$old\AppUpdates.cs" '        string accept = endpoint' '    internal static async Task Download(' '        await ReleaseSource.FetchApp(endpoint,output,limit,progress,ct); }'
Set-LegacyTransport "$old\Updates.cs" '        using var request = new HttpRequestMessage' '    internal static Release? ParseRelease(' '        return await Task.FromResult(ReleaseSource.FlowLocal(url)); }'
foreach($build in 'legacy','fixed','A','B') {
    $project = if ($build -eq 'legacy') { "$old\Zapret.csproj" } else { "$root\src\Zapret.Desktop\Zapret.Desktop.csproj" }
    $version=if ($build -in 'legacy','fixed') {'1.0.0'} else { $targetVersion }
    dotnet publish $project -p:TransitionTest=true -c Release -p:Preview=true -p:NuGetAudit=false "-p:Version=$version" "-p:InformationalVersion=$version+$build" -o "$work\$build" --verbosity quiet
    if($LASTEXITCODE) {throw "Build $build failed"}
}
if((Get-FileHash "$work\A\Zapret.exe").Hash -eq (Get-FileHash "$work\B\Zapret.exe").Hash){ throw 'Identical fixtures' }
$bundle="$work\package\zapret-discord-youtube-2.1.0"
New-Item -ItemType Directory -Path "$bundle\bin","$bundle\lua" | Out-Null
Set-Content "$bundle\service.bat" 'set "LOCAL_VERSION=2.1.0"'
foreach ($file in 'general.bat','bin\winws2.exe','bin\WinDivert64.sys','lua\test.lua'){
    Set-Content "$bundle\$file" 'fixture'
}
foreach ($order in 'ui-first','flow-first') {
    $run=Join-Path $work $order
    New-Item -ItemType Directory -Path $run | Out-Null
    [IO.Compression.ZipFile]::CreateFromDirectory("$work\package","$run\flow.zip")
    Copy-Item "$work\legacy\Zapret.exe" "$run\Zapret-UI.exe"
    foreach ($build in 'A','B'){ Copy-Item "$work\$build\Zapret.exe" "$run\$build.exe" }
    Set-Content "$run\version.txt" $targetVersion -Encoding ascii
    Set-Content "$run\asset.txt" 'A'
    if ($order -eq 'flow-first') {Set-Content "$run\flow-first" 'yes'}
    $process=Start-Process -FilePath "$run\Zapret-UI.exe" -PassThru -WindowStyle Hidden
    $retried=$false
    for ($i=0;$i -lt 210;$i++){
        Start-Sleep -Milliseconds 400
        if (!$retried -and (Test-Path "$run\transition.log") -and (Select-String -Quiet -Path "$run\transition.log" -Pattern 'LEGACY ROLLBACK')) {
            if (!$process.WaitForExit(6000)) {throw 'Legacy application still open'}
            if ((Get-FileHash "$run\Zapret-UI.exe").Hash -ne (Get-FileHash "$work\legacy\Zapret.exe").Hash) {throw 'Legacy rollback incomplete'}
            Add-Content "$run\transition.log" 'Retry using test build 1.0.0 with corrected updater'
            Copy-Item "$work\fixed\Zapret.exe" "$run\Zapret-UI.exe" -Force
            $process=Start-Process -FilePath "$run\Zapret-UI.exe" -PassThru -WindowStyle Hidden
            $retried=$true
        }
        if ((Test-Path "$run\transition.log") -and (Select-String -Quiet -Path "$run\transition.log" -Pattern 'FAIL|PASS')) {break}
    }
    Get-Content "$run\transition.log"
    if(!(Select-String -Quiet -Path "$run\transition.log" -Pattern 'PASS')){throw "Transition $order failed"}
    if ((Get-FileHash "$run\Zapret-UI.exe").Hash -ne (Get-FileHash "$run\B.exe").Hash) {throw 'Wrong executable'}
    if ((Get-FileHash "$run\sandbox-profile\Zapret-UI.previous.bak").Hash -ne (Get-FileHash "$run\A.exe").Hash) {throw 'Wrong backup'}
    Start-Sleep -Milliseconds 800
}
