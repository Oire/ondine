#
# Ondine installer build script
# Copyright (c) 2026 Oire Software.
#
# Publishes Ondine (Release, win-x64, single file, framework-dependent) and builds the Inno Setup
# installer from installer\ondine.iss. The build compiles the translation catalogs and embeds
# them in ondine.exe, so there is no translation step here. Run it from PowerShell:
#
#   ./installer/Build-Installer.ps1
#
# A release is built from a clean working tree: the script refuses uncommitted or untracked
# files, which would ship under a committed version number, unless -AllowDirty is given (for a
# trial build).
#
# ondine.exe, the installer and its uninstaller are signed with Azure Artifact Signing whenever
# installer\signing.json exists (copy signing.example.json; -NoSign skips it). Without it the
# build goes out unsigned with a warning. Signing needs the Artifact Signing client tools and the
# signing service principal's variables in the environment (AZURE_TENANT_ID, AZURE_CLIENT_ID,
# AZURE_CLIENT_CERTIFICATE_PATH), or else an Azure CLI session.
#

[CmdletBinding(PositionalBinding=$false)]
param(
    [switch]$SkipBuild,
    [switch]$OpenOutput,
    [switch]$AllowDirty,
    [switch]$NoSign,
    [string]$InnoSetupPath = "",
    [string]$SignToolPath = "",
    [string]$DlibPath = "",
    [string]$BaseUrl = "https://ondine.oire.dev"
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

# What ships (ondine.iss lists the same set in [Files]; InstallerTests checks). The single-file
# publish leaves everything but the exe beside it: wxkitnative.dll (wxKit's native library, which
# a single-file bundle cannot hold), sounds\ (one WAV per background event), and LICENSE.txt (the
# repository's LICENSE, renamed by the .csproj so Notepad and Explorer know it as text) and
# THIRD-PARTY-NOTICES.txt.
$ShippedItems = @("ondine.exe", "wxkitnative.dll", "sounds", "LICENSE.txt", "THIRD-PARTY-NOTICES.txt")

# What the publish folder also holds and does not ship. Anything else stops the build: a new file
# there (another native library after a wxKit update, say) has to be shipped or listed here.
$UnshippedItems = @("ondine.pdb")

Write-Host "Ondine Installer Build Script" -ForegroundColor Green
Write-Host "=============================" -ForegroundColor Green
Write-Host ""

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
# profile. Without it the build goes out unsigned with a warning.
$SigningConfigPath = Join-Path $ScriptDir "signing.json"
$TimestampUrl = "http://timestamp.acs.microsoft.com"
# The UAC prompt shows the description as the program name (instead of the file name); the URL
# is the signature's more-info link
$SignDescription = "Ondine"
$Sign = !$NoSign -and (Test-Path $SigningConfigPath)

if (!$NoSign -and !$Sign) {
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

    Write-Host "Publishing Ondine (Release, win-x64)..." -ForegroundColor Yellow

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

Write-Host ""
Write-Host "Build completed successfully!" -ForegroundColor Green

if ($OpenOutput) {
    Start-Process -FilePath "explorer.exe" -ArgumentList "/select,`"$($Installer.FullName)`""
}
