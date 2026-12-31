# Проверяем кнопки обновления в WebView2 на локальных релизах без сетевых запросов и изменений служб.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$work = Join-Path $PSScriptRoot ('obj\transition-' + [Guid]::NewGuid().ToString('N'))
$old = Join-Path $work 'legacy'
$current = Join-Path $work 'current'
New-Item -ItemType Directory -Path $old,$current | Out-Null
Write-Output $work
$archive = Join-Path $work 'source.zip'
git -C $root archive --format=zip -o $archive v1.0.0
if ($LASTEXITCODE) {throw 'Cannot export 1.0.0'}
Expand-Archive -LiteralPath $archive -DestinationPath $old
Get-ChildItem -LiteralPath $root -File | Where-Object Extension -in '.cs','.csproj','.ico','.txt' | Copy-Item -Destination $current
Copy-Item -LiteralPath (Join-Path $root 'ui') -Destination $current -Recurse
New-Item -ItemType Directory -Path "$current\tests" | Out-Null
foreach ($src in $old,$current) {
    New-Item -ItemType Directory -Path "$src\payload" | Out-Null
    Copy-Item -LiteralPath "$root\payload\flowseal.zip" -Destination "$src\payload"
    Copy-Item -LiteralPath "$PSScriptRoot\Transition.cs" -Destination "$src\tests\Preview.cs" -Force
    # Во временных копиях заменяем только загрузку данных. Каждая версия сама разбирает релиз и устанавливает обновление.
    $app = [IO.File]::ReadAllText("$src\AppUpdates.cs")
    $i=$app.IndexOf('        string accept = endpoint')
    $j=$app.IndexOf('    internal static async Task Download(')
    if ($i -lt 0 -or $j -le $i) {throw 'Unknown download adapter'}
    $app=$app.Substring(0,$i)+"        await MainWindow.FetchLocal(endpoint,output,progress); }"+[Environment]::NewLine+$app.Substring($j)
    [IO.File]::WriteAllText("$src\AppUpdates.cs",$app)
    $flow = [IO.File]::ReadAllText("$src\Updates.cs")
    $i=if ($src -eq $current) {$flow.IndexOf('        if (cache != null && digest != null)')}
       else {$flow.IndexOf('        using var request = new HttpRequestMessage')}
    $j=if ($src -eq $current) {$flow.IndexOf('    internal static async Task<byte[]> ReadLimited(')}
       else {$flow.IndexOf('    internal static Release? ParseRelease(')}
    if ($i -lt 0 -or $j -le $i) {throw 'Unknown Flowseal adapter'}
    $flow=$flow.Substring(0,$i)+"        return await Task.FromResult(MainWindow.FlowLocal(url)); }"+[Environment]::NewLine+$flow.Substring($j)
    if ($src -eq $current) {
        $flow=$flow.Replace('return await Task.FromResult(MainWindow.FlowLocal(url));',
            'using var data = new MemoryStream(MainWindow.FlowLocal(url)); return await ReadLimited(data,limit,progress,CancellationToken.None);')
    }
    [IO.File]::WriteAllText("$src\Updates.cs",$flow)
}
foreach($build in 'legacy','fixed','A','B') {
    $source=if ($build -eq 'legacy') {$old} else {$current}
    $version=if ($build -in 'legacy','fixed') {'1.0.0'} else {'1.0.3'}
    dotnet publish "$source\Zapret.csproj" -c Release -p:Preview=true -p:NuGetAudit=false "-p:Version=$version" "-p:InformationalVersion=$version+$build" -o "$work\$build" --verbosity quiet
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
