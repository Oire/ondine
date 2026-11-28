# Checks Ondine's gettext catalogs before a build: every supported language has its catalog, and no
# catalog has a fuzzy entry. CI runs it before the build, and so can anyone, from any folder:
#
#   ./src/Ondine/locale/scripts/Check-Catalogs.ps1
#
# A fuzzy entry is msgmerge's guess at a changed string, not a translation. wxKit's build leaves it
# out of the embedded catalog without a word, as msgfmt does, so the interface shows English while
# the catalog looks translated. A fuzzy header is worse: msgfmt drops it, and its Plural-Forms with
# it. Placeholders and accelerators are the build's to check (msgfmt --check-format, and wxKit's
# WXKIT1001-1005 warnings, which are errors in Ondine).
#
# The supported languages are read from <SatelliteResourceLanguages> in Ondine.csproj, which
# LanguageListTests keeps equal to LanguageList.SupportedCodes. English is the source language and
# has no catalog.

[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$localeRoot = Split-Path $PSScriptRoot -Parent
$projectFile = Join-Path (Split-Path $localeRoot -Parent) 'Ondine.csproj'
$catalogName = 'Ondine'
$sourceLanguage = 'en'

[xml]$project = Get-Content -LiteralPath $projectFile -Raw -Encoding UTF8
$languageList = @($project.Project.PropertyGroup | ForEach-Object {
    if ($_.PSObject.Properties['SatelliteResourceLanguages']) { $_.SatelliteResourceLanguages }
}) | Select-Object -First 1

if (-not $languageList) {
    Write-Error "No <SatelliteResourceLanguages> in $projectFile, so the supported languages are unknown."
    exit 1
}

$languages = @($languageList -split ';' | ForEach-Object { $_.Trim() } | Where-Object { $_ -and $_ -ne $sourceLanguage })
$declared = @($project.Project.ItemGroup | ForEach-Object {
    if ($_.PSObject.Properties['WxKitCatalog']) { $_.WxKitCatalog }
} | ForEach-Object { $_.Language })

$problems = [System.Collections.Generic.List[string]]::new()

# Reports each fuzzy entry of a catalog. Entries are separated by blank lines, as msgmerge and
# msginit write them; a flag line ("#, fuzzy, csharp-format") belongs to the entry it is part of,
# and an obsolete entry (#~), which never ships, doesn't count.
function Find-FuzzyEntries([string]$path) {
    $lines = [System.IO.File]::ReadAllLines($path, [System.Text.Encoding]::UTF8)
    $blockStart = 0
    $isFuzzy = $false
    $isLive = $false
    $isHeader = $false

    for ($index = 0; $index -le $lines.Length; $index++) {
        $line = if ($index -lt $lines.Length) { $lines[$index].Trim() } else { '' }

        if ($line.Length -eq 0) {
            if ($isFuzzy -and $isLive) {
                $what = if ($isHeader) { 'the header is fuzzy' } else { 'a fuzzy entry' }
                "${path}:$($blockStart + 1): $what"
            }

            $blockStart = $index + 1
            $isFuzzy = $false
            $isLive = $false
            $isHeader = $false
            continue
        }

        if ($line.StartsWith('#,')) {
            $flags = $line.Substring(2) -split ',' | ForEach-Object { $_.Trim() }
            if ($flags -contains 'fuzzy') { $isFuzzy = $true }
        } elseif ($line -match '^msgid\s+"(.*)"$') {
            $isLive = $true
            # The header's msgid is empty, with its msgstr straight after; a long msgid starts empty too,
            # but goes on on the next line.
            $isHeader = $Matches[1].Length -eq 0 -and $index + 1 -lt $lines.Length -and $lines[$index + 1].Trim().StartsWith('msgstr')
        }
    }
}

foreach ($language in $languages) {
    $catalog = Join-Path (Join-Path $localeRoot $language) "$catalogName.po"

    if (-not (Test-Path -LiteralPath $catalog -PathType Leaf)) {
        $problems.Add("$language has no catalog: $catalog is missing. Make it with msginit (see locale/README.md).")
        continue
    }

    if ($declared -notcontains $language) {
        $problems.Add("$language has no <WxKitCatalog> item in $projectFile, so its catalog isn't embedded.")
    }

    foreach ($fuzzy in Find-FuzzyEntries $catalog) {
        $problems.Add("${fuzzy}: review the translation and remove the fuzzy flag.")
    }
}

foreach ($language in $declared) {
    if ($languages -notcontains $language) {
        $problems.Add("<WxKitCatalog> declares $language, which <SatelliteResourceLanguages> doesn't list.")
    }
}

if ($problems.Count -gt 0) {
    foreach ($problem in $problems) {
        Write-Host "Error: $problem"
    }

    Write-Host "$($problems.Count) problem(s) in the catalogs."
    exit 1
}

Write-Host "Catalogs checked: $($languages -join ', '). Every language has its catalog, with no fuzzy entries."
exit 0
