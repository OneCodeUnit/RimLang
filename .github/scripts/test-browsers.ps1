$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$project = 'tests/RimLang.Browser.Tests'
dotnet build $project -c Release
& "$project/bin/Release/net11.0/playwright.ps1" install --only-shell chromium firefox webkit
foreach ($browser in 'chromium','firefox','webkit') {
    $env:RIMLANG_BROWSER = $browser
    dotnet test $project -c Release --no-build --logger trx --results-directory "TestResults/$browser"
}
