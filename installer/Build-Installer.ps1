#
# Ondine installer build script
# Copyright (c) 2026 Oire Software.
#
# Publishes Ondine (Release, win-x64, Native AOT: one self-contained ondine.exe, so Setup installs
# no .NET runtime) and builds the Inno Setup installer from installer\ondine.iss. The AOT publish
# needs the MSVC linker: Visual Studio or its Build Tools with "Desktop development with C++". The build compiles the translation catalogs and embeds
# them in ondine.exe, so there is no translation step here. Optionally it writes a signed
# appcast.xml for NetSparkle updates (-Appcast), and uploads the installer and the appcast to the
# download server over SCP (-Deploy, which reads installer\deploy.json and implies -Appcast).
# Run it from PowerShell:
#
#   ./installer/Build-Installer.ps1
#   ./installer/Build-Installer.ps1 -Appcast
#   ./installer/Build-Installer.ps1 -Deploy
#
# A release is built from a clean working tree: the script refuses uncommitted or untracked
# files, which would ship under a committed version number, unless -AllowDirty is given (for a
# trial build). With -Appcast or -Deploy it warns when HEAD does not carry the four-part tag
# vX.Y.Z.N of the version it built.
#
# ondine.exe, the installer and its uninstaller are signed with Azure Artifact Signing whenever
# installer\signing.json exists (copy signing.example.json; -NoSign skips it). Without it a trial
# build goes out unsigned with a warning, but -Appcast and -Deploy refuse to unless -NoSign says
# so. Signing needs the Artifact Signing client tools and the signing service principal's
# variables in the environment (AZURE_TENANT_ID, AZURE_CLIENT_ID, AZURE_CLIENT_CERTIFICATE_PATH),
# or else an Azure CLI session.
#
# The appcast and the installer are signed with the NetSparkle Ed25519 key in keys\ (gitignored;
# -KeyPath names another folder), after Authenticode signing, since the Ed25519 signature covers
# the signed installer's bytes. It needs netsparkle-generate-appcast, a global dotnet tool:
#
#   dotnet tool install --global NetSparkleUpdater.Tools.AppCastGenerator
#
# The release notes come from changelogs\<version>.md (see -ChangeLog).
#

[CmdletBinding(PositionalBinding=$false)]
param(
    [switch]$SkipBuild,
    [switch]$Appcast,
    [switch]$Deploy,
    [switch]$OpenOutput,
    [switch]$AllowDirty,
    [switch]$NoSign,
    [string]$InnoSetupPath = "",
    [string]$SignToolPath = "",
    [string]$DlibPath = "",
    [string]$BaseUrl = "https://ondine.oire.dev",
    [string]$KeyPath = "",
    [string]$ChangeLog = ""
)

# Script directory and paths
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$RepoRoot = Split-Path -Parent $ScriptDir
$ProjectDir = Join-Path $RepoRoot "src\Ondine"
$ProjectPath = Join-Path $ProjectDir "Ondine.csproj"
$IssPath = Join-Path $ScriptDir "ondine.iss"
$OutputDir = Join-Path $ScriptDir "Output"

# The Release build folder and the publish folder inside it; ondine.iss reads SourcePath from
# the same place.
$BuildOutputPath = Join-Path $ProjectDir "bin\Release"
$PublishOutputPath = Join-Path $BuildOutputPath "publish"

# What ships (ondine.iss lists the same set in [Files]; InstallerTests checks). The AOT publish
# links the .NET runtime, every assembly and wxWidgets into ondine.exe, and leaves beside it
# sounds\ (one WAV per background event), help\ (the user manual, help\<code>\manual.html, which
# Help > User manual opens in the browser), and LICENSE.txt (the repository's LICENSE, renamed by
# the .csproj so Notepad and Explorer know it as text) and THIRD-PARTY-NOTICES.txt.
$ShippedItems = @("ondine.exe", "sounds", "help", "LICENSE.txt", "THIRD-PARTY-NOTICES.txt")

# What the publish folder also holds and does not ship. Anything else stops the build: a new file
# there (another native library after a wxKit update, say) has to be shipped or listed here.
$UnshippedItems = @("ondine.pdb")

Write-Host "Ondine Installer Build Script" -ForegroundColor Green
Write-Host "=============================" -ForegroundColor Green
Write-Host ""

# -Deploy implies -Appcast (deploying without an appcast would be pointless)
if ($Deploy) {
    $Appcast = $true
}

# Check if the project file exists
if (!(Test-Path $ProjectPath)) {
    Write-Error "Project file not found at: $ProjectPath"
    exit 1
}

# Find InnoSetup compiler
if ([string]::IsNullOrEmpty($InnoSetupPath)) {
    $PossiblePaths = @(
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles}\Inno Setup 6\ISCC.exe",
        "${env:LOCALAPPDATA}\Programs\Inno Setup 6\ISCC.exe"
    )

    foreach ($Path in $PossiblePaths) {
        if (Test-Path $Path) {
            $InnoSetupPath = $Path
            break
        }
    }
}

if ([string]::IsNullOrEmpty($InnoSetupPath) -or !(Test-Path $InnoSetupPath)) {
    Write-Error "Inno Setup compiler not found. Please install Inno Setup 6 or specify the path using the -InnoSetupPath parameter."
    Write-Host "Download from: https://jrsoftware.org/isdl.php"
    exit 1
}

Write-Host "Using Inno Setup: $InnoSetupPath" -ForegroundColor Yellow

# Code signing with Azure Artifact Signing. signing.json (gitignored; copy signing.example.json)
# is the signtool plugin's own metadata file: the account endpoint, account and certificate
# profile. Without it a trial build goes out unsigned with a warning, but a release does not.
$SigningConfigPath = Join-Path $ScriptDir "signing.json"
$TimestampUrl = "http://timestamp.acs.microsoft.com"
# The UAC prompt shows the description as the program name (instead of the file name); the URL
# is the signature's more-info link
$SignDescription = "Ondine"
$Sign = !$NoSign -and (Test-Path $SigningConfigPath)

if (!$NoSign -and !$Sign) {
    if ($Appcast) {
        Write-Error "Signing configuration not found at: $SigningConfigPath"
        Write-Host "Copy signing.example.json to signing.json and fill in the Artifact Signing details, or pass -NoSign to release unsigned." -ForegroundColor Yellow
        exit 1
    }

    Write-Warning "signing.json not found: building unsigned. Copy signing.example.json to signing.json to sign."
}

if ($Sign) {
    # The newest signtool of the Windows SDK
    if ([string]::IsNullOrEmpty($SignToolPath)) {
        $SignToolPath = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
            Where-Object { $null -ne ($_.Directory.Parent.Name -as [version]) } |
            Sort-Object { $_.Directory.Parent.Name -as [version] } -Descending |
            Select-Object -First 1 -ExpandProperty FullName
    }

    if ([string]::IsNullOrEmpty($SignToolPath) -or !(Test-Path $SignToolPath)) {
        Write-Error "signtool.exe not found. Install the Windows SDK signing tools or specify the path using the -SignToolPath parameter."
        exit 1
    }

    # The signtool plugin, from the Artifact Signing client tools (it needs .NET 8 or later)
    if ([string]::IsNullOrEmpty($DlibPath)) {
        $PossiblePaths = @(
            "${env:LOCALAPPDATA}\Microsoft\MicrosoftArtifactSigningClientTools\Azure.CodeSigning.Dlib.dll",
            "${env:LOCALAPPDATA}\Microsoft\MicrosoftTrustedSigningClientTools\Azure.CodeSigning.Dlib.dll"
        )

        foreach ($Path in $PossiblePaths) {
            if (Test-Path $Path) {
                $DlibPath = $Path
                break
            }
        }
    }

    if ([string]::IsNullOrEmpty($DlibPath) -or !(Test-Path $DlibPath)) {
        Write-Error "Azure.CodeSigning.Dlib.dll not found. Install it with:"
        Write-Host "  winget install --id Microsoft.Azure.ArtifactSigningClientTools --exact"
        exit 1
    }

    # The plugin signs in as the service principal whose credentials are in the environment
    # (AZURE_TENANT_ID, AZURE_CLIENT_ID, AZURE_CLIENT_CERTIFICATE_PATH), or else through the
    # Azure CLI session. Checking here fails in a second rather than after the publish.
    if (![string]::IsNullOrEmpty($env:AZURE_CLIENT_ID)) {
        $CertPath = $env:AZURE_CLIENT_CERTIFICATE_PATH

        if ([string]::IsNullOrEmpty($CertPath) -or !(Test-Path $CertPath)) {
            Write-Error "AZURE_CLIENT_CERTIFICATE_PATH does not name an existing certificate file: '$CertPath'"
            exit 1
        }

        Write-Host "Signing as service principal: $env:AZURE_CLIENT_ID" -ForegroundColor Yellow
    } else {
        if ($null -eq (Get-Command az -ErrorAction SilentlyContinue)) {
            Write-Error "No signing credentials: set the service principal variables or install the Azure CLI."
            exit 1
        }

        $AzAccount = & az account show --query user.name --output tsv 2>&1

        if ($LASTEXITCODE -ne 0) {
            Write-Error "No signing credentials: set the service principal variables or run az login."
            exit 1
        }

        Write-Host "Signing as: $AzAccount" -ForegroundColor Yellow
    }

    Write-Host "Using signtool: $SignToolPath" -ForegroundColor Yellow
}

# Signs a file with Artifact Signing and checks the result
function Invoke-CodeSigning([string]$FilePath) {
    Write-Host "Signing $(Split-Path -Leaf $FilePath)..." -ForegroundColor Yellow

    & "$SignToolPath" sign /fd SHA256 /tr $TimestampUrl /td SHA256 /d "$SignDescription" /du $BaseUrl /dlib "$DlibPath" /dmdf "$SigningConfigPath" "$FilePath"

    if ($LASTEXITCODE -ne 0) {
        Write-Error "Signing failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    Assert-Signed $FilePath
}

function Assert-Signed([string]$FilePath) {
    $Signature = Get-AuthenticodeSignature -FilePath $FilePath

    if ($Signature.Status -ne "Valid") {
        Write-Error "$(Split-Path -Leaf $FilePath) has no valid signature: $($Signature.StatusMessage)"
        exit 1
    }

    Write-Host "  $(Split-Path -Leaf $FilePath) signed by: $($Signature.SignerCertificate.Subject)" -ForegroundColor Gray
}

# A release is built from what is committed: an uncommitted change or an untracked file would
# ship under the version number of the commit, and nobody could rebuild it. -AllowDirty is for
# trial builds that are never released.
$GitStatus = @(& git -C $RepoRoot status --porcelain)
if ($LASTEXITCODE -ne 0) {
    Write-Error "git status failed in $RepoRoot; a release is built from a git working tree."
    exit 1
}

if ($GitStatus.Count -gt 0) {
    if ($AllowDirty) {
        Write-Warning "The working tree has uncommitted or untracked files (-AllowDirty): do not release this build."
    } else {
        Write-Error "The working tree has uncommitted or untracked files. Commit or remove them, or pass -AllowDirty for a trial build:"
        $GitStatus | ForEach-Object { Write-Host "  $_" }
        exit 1
    }
}

# Build the application
if (!$SkipBuild) {
    # Clean the Release build folder so nothing stale reaches the installer
    if (Test-Path $BuildOutputPath) {
        Write-Host "Cleaning release build directory..." -ForegroundColor Yellow
        Remove-Item -Path $BuildOutputPath -Recurse -Force
    }

    # The AOT publish finds the MSVC linker through Visual Studio's vcvarsall.bat, which calls
    # vswhere.exe by name: without the Visual Studio Installer folder on PATH, its "not recognized"
    # message ends up in the linker's command and the link fails.
    $VsInstallerDir = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer"
    if (!(Get-Command vswhere.exe -ErrorAction SilentlyContinue) -and (Test-Path (Join-Path $VsInstallerDir "vswhere.exe"))) {
        $env:Path = "$env:Path;$VsInstallerDir"
    }

    Write-Host "Publishing Ondine (Release, win-x64, Native AOT)..." -ForegroundColor Yellow

    try {
        $PublishArgs = @(
            $ProjectPath,
            "--configuration", "Release",
            "--runtime", "win-x64",
            "--output", $PublishOutputPath,
            "--verbosity", "minimal"
        )

        & dotnet publish @PublishArgs

        if ($LASTEXITCODE -ne 0) {
            Write-Error "Publish failed with exit code $LASTEXITCODE"
            exit $LASTEXITCODE
        }

        Write-Host "Publish completed successfully!" -ForegroundColor Green
    } catch {
        Write-Error "Publish failed: $_"
        exit 1
    }
} else {
    Write-Host "Skipping build (using existing binaries)..." -ForegroundColor Yellow
}

# Verify the publish output holds everything that ships, and nothing nobody decided about
Write-Host "Verifying publish output..." -ForegroundColor Yellow

foreach ($Item in $ShippedItems) {
    $ItemPath = Join-Path $PublishOutputPath $Item
    if (!(Test-Path $ItemPath)) {
        Write-Error "Required item not found: $ItemPath"
        exit 1
    }
}

if (@(Get-ChildItem -Path (Join-Path $PublishOutputPath "sounds") -Filter "*.wav" -File).Count -eq 0) {
    Write-Error "No sounds found in $(Join-Path $PublishOutputPath 'sounds')."
    exit 1
}

# One manual per language the source has, so Help > User manual and the Start-menu shortcut (which
# opens help\<Setup's language>\manual.html) find theirs.
foreach ($Language in @(Get-ChildItem -Path (Join-Path $ProjectDir "help") -Directory)) {
    $ManualPath = Join-Path $PublishOutputPath "help\$($Language.Name)\manual.html"
    if (!(Test-Path $ManualPath)) {
        Write-Error "The user manual is missing from the publish output: $ManualPath"
        exit 1
    }
}

$UnknownItems = @(Get-ChildItem -Path $PublishOutputPath |
    Where-Object { ($ShippedItems -notcontains $_.Name) -and ($UnshippedItems -notcontains $_.Name) })
if ($UnknownItems.Count -gt 0) {
    Write-Error "The publish output holds items that neither ship nor are listed as not shipping: $($UnknownItems.Name -join ', '). Add them to `$ShippedItems and to [Files] in ondine.iss, or to `$UnshippedItems."
    exit 1
}

# Sign the exe before the installer takes it. With -SkipBuild it may still carry the signature of
# an earlier run.
if ($Sign) {
    $ExePath = Join-Path $PublishOutputPath "ondine.exe"

    if ((Get-AuthenticodeSignature -FilePath $ExePath).Status -eq "Valid") {
        Write-Host "ondine.exe is already signed, skipping" -ForegroundColor Gray
    } else {
        Invoke-CodeSigning $ExePath
    }
}

# Clean and (re)create output directory
if (Test-Path $OutputDir) {
    Write-Host "Cleaning output directory..." -ForegroundColor Yellow
    Remove-Item -Path "$OutputDir\*" -Recurse -Force
} else {
    New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
}

# Compile installer
Write-Host "Compiling installer..." -ForegroundColor Yellow
Write-Host "ISS File: $IssPath" -ForegroundColor Gray

$IsccArgs = @()

if ($Sign) {
    # Inno Setup signs the installer and its uninstaller itself, through the "azure" sign tool
    # that ondine.iss turns on under /DSign. In the command $q is a quote and $f the quoted
    # file name; single quotes keep PowerShell from expanding them.
    $SignCommand = '$q' + $SignToolPath + '$q sign /fd SHA256 /tr ' + $TimestampUrl + ' /td SHA256 /d $q' + $SignDescription + '$q /du ' + $BaseUrl + ' /dlib $q' + $DlibPath + '$q /dmdf $q' + $SigningConfigPath + '$q $f'
    $IsccArgs += @("/DSign", "/Sazure=$SignCommand")
}

$IsccArgs += $IssPath

try {
    & "$InnoSetupPath" @IsccArgs

    if ($LASTEXITCODE -ne 0) {
        Write-Error "Installer compilation failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    Write-Host "Installer created successfully!" -ForegroundColor Green
} catch {
    Write-Error "Installer compilation failed: $_"
    exit 1
}

# Find the created installer file and extract version
$InstallerFiles = @(Get-ChildItem -Path $OutputDir -Filter "ondine-v*-setup.exe" |
    Sort-Object LastWriteTime -Descending)

if ($InstallerFiles.Count -eq 0) {
    Write-Error "No installer file found in $OutputDir after compilation."
    exit 1
}

$Installer = $InstallerFiles[0]
$FileSize = [math]::Round($Installer.Length / 1MB, 2)

# The appcast signs the installer's bytes, which Authenticode signing changes: it must come after
if ($Sign) {
    Assert-Signed $Installer.FullName
}

if ($Installer.Name -match 'v([\d.]+)-setup') {
    $Version = $Matches[1]
} else {
    Write-Error "Could not extract version from filename: $($Installer.Name)"
    exit 1
}

Write-Host ""
Write-Host "Installer Details:" -ForegroundColor Green
Write-Host "  File: $($Installer.Name)" -ForegroundColor White
Write-Host "  Size: $FileSize MB" -ForegroundColor White
Write-Host "  Version: $Version" -ForegroundColor White
Write-Host "  Signed: $Sign" -ForegroundColor White
Write-Host "  Path: $($Installer.FullName)" -ForegroundColor White

# A release is the commit tagged vX.Y.Z.N with the version it builds as (see "Versioning" in
# CLAUDE.md). Only a warning: the tag can be added after a trial of the appcast.
if ($Appcast) {
    $HeadTags = @(& git -C $RepoRoot tag --points-at HEAD)
    if ($HeadTags -notcontains "v$Version") {
        $FourPartTags = @($HeadTags | Where-Object { $_ -match '^v\d+\.\d+\.\d+\.\d+$' })
        if ($FourPartTags.Count -eq 0) {
            Write-Warning "HEAD has no four-part release tag. Tag the release commit v$Version before publishing it."
        } else {
            Write-Warning "HEAD is tagged $($FourPartTags -join ', '), but this build is $Version. The release tag must be v$Version."
        }
    }
}

# Generate the appcast if requested
if ($Appcast) {
    Write-Host ""
    Write-Host "Generating appcast..." -ForegroundColor Green
    Write-Host "=================================" -ForegroundColor Green
    Write-Host ""

    # Find key path. keys\ is gitignored: the private key must never be committed.
    if ([string]::IsNullOrEmpty($KeyPath)) {
        $KeyPath = Join-Path $RepoRoot "keys"
    }

    $PrivKeyFile = Join-Path $KeyPath "NetSparkle_Ed25519.priv"
    $PubKeyFile = Join-Path $KeyPath "NetSparkle_Ed25519.pub"

    if (!(Test-Path $PrivKeyFile)) {
        Write-Error "Private key not found at: $PrivKeyFile"
        Write-Host "Generate keys with: netsparkle-generate-appcast --generate-keys --key-path `"$KeyPath`""
        exit 1
    }

    if (!(Test-Path $PubKeyFile)) {
        Write-Error "Public key not found at: $PubKeyFile"
        exit 1
    }

    # An appcast signed with a key the app doesn't know is refused by every installed copy.
    $PublicKey = (Get-Content $PubKeyFile -Raw).Trim()
    $AppConstants = Get-Content (Join-Path $ProjectDir "Utils\Constants\App.cs") -Raw
    if (!$AppConstants.Contains("`"$PublicKey`"")) {
        Write-Error "The public key in $PubKeyFile is not App.UpdatePublicKey: installed copies would refuse this appcast."
        exit 1
    }

    Write-Host "Using keys from: $KeyPath" -ForegroundColor Yellow

    # Ensure netsparkle-generate-appcast is available
    $AppcastTool = Get-Command netsparkle-generate-appcast -ErrorAction SilentlyContinue
    if ($null -eq $AppcastTool) {
        Write-Error "netsparkle-generate-appcast not found. Install it with:"
        Write-Host "  dotnet tool install --global NetSparkleUpdater.Tools.AppCastGenerator"
        exit 1
    }

    if ([string]::IsNullOrEmpty($ChangeLog)) {
        $ChangeLog = Join-Path $RepoRoot "changelogs"
    }

    Write-Host "Download base URL: $BaseUrl" -ForegroundColor Yellow

    $AppcastArgs = @(
        "--single-file", $Installer.FullName,
        "--key-path", $KeyPath,
        "--appcast-output-directory", $OutputDir,
        "--os", "windows",
        "--base-url", $BaseUrl,
        "--file-version", $Version,
        "--product-name", "Ondine"
    )

    # Release notes. The generator looks for "<Version>.md" with the full four-part version
    # (1.0.0.7 for the release tagged v1.0.0.7), while changelogs\ is named after the
    # three-part version the cycle opened with (1.0.0.md), since the fourth field is only known
    # once the release commit exists: take a four-part file if there is one, else the
    # three-part one, and hand it to the generator under the name it expects. It embeds the
    # Markdown in the appcast; Ondine shows it as plain text.
    $StagedChangeLogDir = ""
    $ReleaseVersion = ($Version -split '\.')[0..2] -join '.'
    $ChangeLogFile = @(
        (Join-Path $ChangeLog "$Version.md"),
        (Join-Path $ChangeLog "$ReleaseVersion.md")
    ) | Where-Object { Test-Path $_ } | Select-Object -First 1

    if ($null -ne $ChangeLogFile) {
        $StagedChangeLogDir = Join-Path $env:TEMP "ondine-changelog-$Version"
        if (Test-Path $StagedChangeLogDir) {
            Remove-Item -Path $StagedChangeLogDir -Recurse -Force
        }
        New-Item -ItemType Directory -Path $StagedChangeLogDir -Force | Out-Null
        Copy-Item -Path $ChangeLogFile -Destination (Join-Path $StagedChangeLogDir "$Version.md")

        $AppcastArgs += @("--change-log-path", $StagedChangeLogDir)
        Write-Host "Using release notes from: $ChangeLogFile" -ForegroundColor Yellow
    } else {
        Write-Host "No release notes for $Version or $ReleaseVersion in $ChangeLog, skipping them" -ForegroundColor Gray
        Write-Host "  Create per-release files like: changelogs/1.0.0.md" -ForegroundColor Gray
    }

    Write-Host "Generating signed appcast..." -ForegroundColor Yellow

    & netsparkle-generate-appcast @AppcastArgs
    $AppcastExitCode = $LASTEXITCODE

    if (![string]::IsNullOrEmpty($StagedChangeLogDir)) {
        Remove-Item -Path $StagedChangeLogDir -Recurse -Force
    }

    if ($AppcastExitCode -ne 0) {
        Write-Error "Appcast generation failed with exit code $AppcastExitCode"
        exit $AppcastExitCode
    }

    # Verify output
    $AppcastFile = Join-Path $OutputDir "appcast.xml"
    if (!(Test-Path $AppcastFile)) {
        Write-Error "appcast.xml was not created"
        exit 1
    }

    if (!(Test-Path "$AppcastFile.signature")) {
        Write-Error "appcast.xml.signature was not created"
        exit 1
    }

    Write-Host ""
    Write-Host "Appcast generated successfully!" -ForegroundColor Green
}

Write-Host ""
Write-Host "Output files:" -ForegroundColor Green

Get-ChildItem -Path $OutputDir | ForEach-Object {
    Write-Host "  $($_.Name)" -ForegroundColor White
}

Write-Host ""
Write-Host "Build completed successfully!" -ForegroundColor Green

# Deploy via SCP if requested
if ($Deploy) {
    Write-Host ""
    Write-Host "Deploying release files..." -ForegroundColor Green
    Write-Host "=================================" -ForegroundColor Green
    Write-Host ""

    # Load deploy configuration (deploy.json is gitignored: it names the SSH host and path)
    $DeployConfigPath = Join-Path $ScriptDir "deploy.json"
    $DeployExamplePath = Join-Path $ScriptDir "deploy.example.json"

    if (!(Test-Path $DeployConfigPath)) {
        Write-Error "Deploy configuration not found at: $DeployConfigPath"
        if (Test-Path $DeployExamplePath) {
            Write-Host "Copy $DeployExamplePath to $DeployConfigPath and fill in your SSH details." -ForegroundColor Yellow
        }
        exit 1
    }

    $DeployConfig = Get-Content $DeployConfigPath -Raw | ConvertFrom-Json

    if ([string]::IsNullOrEmpty($DeployConfig.SshHost) -or [string]::IsNullOrEmpty($DeployConfig.RemotePath)) {
        Write-Error "deploy.json must contain 'SshHost' and 'RemotePath' fields."
        exit 1
    }

    $SshHost = $DeployConfig.SshHost
    $RemotePath = $DeployConfig.RemotePath

    # The installer first and the appcast last, so the appcast never offers a file that isn't there yet
    $FilesToUpload = @(
        $Installer.FullName,
        (Join-Path $OutputDir "appcast.xml.signature"),
        (Join-Path $OutputDir "appcast.xml")
    )

    Write-Host "Uploading to ${SshHost}:${RemotePath}" -ForegroundColor Yellow
    foreach ($File in $FilesToUpload) {
        Write-Host "  $(Split-Path -Leaf $File)" -ForegroundColor White
    }

    Write-Host ""

    & scp -o BatchMode=yes @FilesToUpload "${SshHost}:${RemotePath}"

    if ($LASTEXITCODE -ne 0) {
        Write-Error "SCP upload failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    Write-Host ""
    Write-Host "Deploy completed successfully!" -ForegroundColor Green
} elseif ($Appcast) {
    Write-Host ""
    Write-Host "Next steps:" -ForegroundColor Cyan
    Write-Host "  Upload $($Installer.Name), appcast.xml.signature and appcast.xml to: $BaseUrl/" -ForegroundColor White
    Write-Host "  Or re-run with -Deploy to upload automatically." -ForegroundColor White
}

if ($OpenOutput) {
    $SelectFile = if ($Appcast) { Join-Path $OutputDir "appcast.xml" } else { $Installer.FullName }
    Start-Process -FilePath "explorer.exe" -ArgumentList "/select,`"$SelectFile`""
}
