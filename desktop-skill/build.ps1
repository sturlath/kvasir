<#
.SYNOPSIS
    Builds the Kvasir skill for the Claude app (Claude Desktop or claude.ai) as one zip file.

.DESCRIPTION
    The zip holds one folder, kvasir/, with this folder's SKILL.md and the files the skill
    reads: the Markdown files in prompts/ (but not prompts/app/, which only the web app uses,
    and not prompts/README.md), templates/, and docs/examples/notes/README.md, which says what
    reference notes look like. The prompts are copied as they are, so the
    skill asks the same questions as the web app and the Claude Code skills.

    Runs in Windows PowerShell 5.1 and in PowerShell 7. Entries are written with forward
    slashes, which the Claude app needs.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File desktop-skill/build.ps1
#>
param(
    [string] $Output = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts/kvasir-skill.zip')
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$folder = 'kvasir'

# Which files go in, as paths from the repository root. DesktopSkillTests keeps to the same rule.
$files = @('desktop-skill/SKILL.md', 'docs/examples/notes/README.md')
$files += Get-ChildItem -Path (Join-Path $root 'prompts') -Recurse -File -Filter '*.md' |
    ForEach-Object { $_.FullName.Substring($root.Length + 1).Replace('\', '/') } |
    Where-Object { $_ -notlike 'prompts/app/*' -and $_ -ne 'prompts/README.md' }
$files += Get-ChildItem -Path (Join-Path $root 'templates') -Recurse -File -Filter '*.md' |
    ForEach-Object { $_.FullName.Substring($root.Length + 1).Replace('\', '/') }

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

$outputFolder = Split-Path -Parent $Output
if (-not (Test-Path $outputFolder)) {
    New-Item -ItemType Directory -Path $outputFolder | Out-Null
}
if (Test-Path $Output) {
    Remove-Item $Output
}

$zip = [System.IO.Compression.ZipFile]::Open($Output, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($file in ($files | Sort-Object)) {
        $entry = if ($file -eq 'desktop-skill/SKILL.md') { "$folder/SKILL.md" } else { "$folder/$file" }
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $zip, (Join-Path $root $file), $entry, [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
}
finally {
    $zip.Dispose()
}

Write-Output "Wrote $Output with $($files.Count) files."
