$ErrorActionPreference = 'Stop'
$frameworkDir = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path -LiteralPath (Join-Path $frameworkDir 'csc.exe'))) {
    $frameworkDir = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
}

$references = @(
    'WPF\WindowsBase.dll'
    'WPF\PresentationCore.dll'
    'WPF\PresentationFramework.dll'
    'System.Xaml.dll'
    'System.Web.Extensions.dll'
) | ForEach-Object { '/reference:' + (Join-Path $frameworkDir $_) }

$launcherPath = Join-Path $PSScriptRoot 'ReiboType.exe'
$iconPath = Join-Path $PSScriptRoot 'ReiboType.ico'
$sources = 'Practice.cs', 'KeyboardGuide.cs', 'AnnotatedPassage.cs', 'LanguageReadings.cs', 'MaterialContent.cs', 'MaterialImport.cs', 'OnlineMaterialLibrary.cs' | ForEach-Object {
    Join-Path $PSScriptRoot $_
}
$resources = 'Practice.xaml', 'Reibo.png', 'Pinyin.txt', 'Pinyin.LICENSE.txt', 'JapaneseReadings.tsv.gz', 'JapaneseReadings.LICENSE.txt', 'material-template.json' | ForEach-Object {
    '/resource:' + (Join-Path $PSScriptRoot $_) + ',' + $_
}
& (Join-Path $frameworkDir 'csc.exe') /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 "/win32icon:$iconPath" "/out:$launcherPath" @resources @references @sources
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE."
}
Write-Output $launcherPath
