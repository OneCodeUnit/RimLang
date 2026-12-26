$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$package = Resolve-Path 'artifacts/win-x64'
$exe = Join-Path $package 'RimLang.Windows.exe'
if (!(Test-Path $exe) -or !(Test-Path "$package/LICENSE")) { throw 'Incomplete Windows package' }

# Only start the single-instance tray application on a disposable Windows runner.
if ($env:GITHUB_ACTIONS -eq 'true' -and $env:RUNNER_ENVIRONMENT -eq 'github-hosted') {
    $env:RIMLANG_SETTINGS_DIRECTORY = Join-Path $env:RUNNER_TEMP 'rimlang-smoke'
    $process = Start-Process -FilePath $exe -WorkingDirectory $package -WindowStyle Hidden -PassThru
    try {
        if ($process.WaitForExit(5000)) { throw "RimLang exited during startup ($($process.ExitCode))" }
    } finally {
        if (!$process.HasExited) { $process.Kill($true) }
        $process.Dispose()
        Remove-Item Env:RIMLANG_SETTINGS_DIRECTORY
    }
}

$project = 'tests/RimLang.Browser.Tests'
dotnet build $project -c Release
& "$project/bin/Release/net11.0/playwright.ps1" install --only-shell chromium firefox webkit
foreach ($browser in 'chromium','firefox','webkit') {
    $env:RIMLANG_BROWSER = $browser
    dotnet test $project -c Release --no-build --logger trx --results-directory "TestResults/$browser"
}
