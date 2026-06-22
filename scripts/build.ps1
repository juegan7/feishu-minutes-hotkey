param(
    [string]$Configuration = "Release",
    [string]$OutputDirectory = "dist"
)

$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
$src = Join-Path $repo "src\FeishuMinutesHotkey.cs"
if ([System.IO.Path]::IsPathRooted($OutputDirectory)) {
    $dist = $OutputDirectory
} else {
    $dist = Join-Path $repo $OutputDirectory
}
$out = Join-Path $dist "FeishuMinutesHotkey.exe"
$csc64 = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$csc32 = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe"
$csc = if (Test-Path $csc64) { $csc64 } elseif (Test-Path $csc32) { $csc32 } else { throw "csc.exe was not found" }
$searchRoots = @(
    "${env:ProgramFiles(x86)}",
    "$env:ProgramFiles",
    "$env:LOCALAPPDATA"
) | Where-Object { $_ -and (Test-Path $_) }
$webViewCandidates = Get-ChildItem -Path $searchRoots -Recurse -Filter "Microsoft.Web.WebView2.WinForms.dll" -ErrorAction SilentlyContinue
$webViewPick = $null
foreach ($candidate in $webViewCandidates | Sort-Object @{Expression={$_.VersionInfo.FileVersion};Descending=$true}) {
    $dir = Split-Path -Parent $candidate.FullName
    $core = Join-Path $dir "Microsoft.Web.WebView2.Core.dll"
    $loader = Join-Path $dir "runtimes\win-x64\native\WebView2Loader.dll"
    if ((Test-Path $core) -and (Test-Path $loader)) {
        $webViewPick = [pscustomobject]@{
            WinForms = $candidate.FullName
            Core = $core
            Loader = $loader
        }
        break
    }
}
if (!$webViewPick) {
    throw "A complete x64 Microsoft.Web.WebView2 SDK was not found"
}

New-Item -ItemType Directory -Force -Path $dist | Out-Null
Remove-Item -LiteralPath (Join-Path $dist "self-test-report.json") -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path $dist "live-test-report.json") -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path $dist "live-stop-report.json") -Force -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path $dist "live-inspect-report.json") -Force -ErrorAction SilentlyContinue

& $csc `
    /nologo `
    /target:winexe `
    /platform:x64 `
    /optimize+ `
    /utf8output `
    /out:$out `
    /reference:System.dll `
    /reference:System.Core.dll `
    /reference:System.Drawing.dll `
    /reference:System.Windows.Forms.dll `
    /reference:System.Web.Extensions.dll `
    /reference:$($webViewPick.WinForms) `
    /reference:$($webViewPick.Core) `
    $src

if ($LASTEXITCODE -ne 0) {
    throw "Build failed, csc exit code: $LASTEXITCODE"
}

Copy-Item -LiteralPath (Join-Path $repo "appsettings.json") -Destination (Join-Path $dist "appsettings.json") -Force
Copy-Item -LiteralPath (Join-Path $repo "README.md") -Destination (Join-Path $dist "README.md") -Force
Copy-Item -LiteralPath (Join-Path $repo "LICENSE") -Destination (Join-Path $dist "LICENSE") -Force
foreach ($doc in @("CHANGELOG.md", "CONTRIBUTING.md", "SECURITY.md")) {
    $sourceDoc = Join-Path $repo $doc
    if (Test-Path $sourceDoc) {
        Copy-Item -LiteralPath $sourceDoc -Destination (Join-Path $dist $doc) -Force
    }
}
$docsDir = Join-Path $repo "docs"
if (Test-Path $docsDir) {
    Copy-Item -LiteralPath $docsDir -Destination (Join-Path $dist "docs") -Recurse -Force
}
Copy-Item -LiteralPath $webViewPick.WinForms -Destination (Join-Path $dist "Microsoft.Web.WebView2.WinForms.dll") -Force
Copy-Item -LiteralPath $webViewPick.Core -Destination (Join-Path $dist "Microsoft.Web.WebView2.Core.dll") -Force
Copy-Item -LiteralPath $webViewPick.Loader -Destination (Join-Path $dist "WebView2Loader.dll") -Force

Get-ChildItem -LiteralPath $dist | Select-Object Name,Length,LastWriteTime
