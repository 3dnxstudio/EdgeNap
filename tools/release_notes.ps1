# Checks that a tag matches the version of the app and has a section in CHANGELOG.md, and prints that section.
#   tools\release_notes.ps1 -Tag v1.0.0
#   tools\release_notes.ps1 -Tag v1.0.0 -Out notes.md
param([Parameter(Mandatory)][string]$Tag, [string]$Out)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot

$version = ([xml](Get-Content "$root\src\EdgeNap\EdgeNap.csproj" -Raw -Encoding UTF8)).SelectSingleNode('//Version').InnerText
if ($Tag -cne "v$version") { throw "The tag is $Tag but the app is version $version (src/EdgeNap/EdgeNap.csproj)." }

$changelog = Get-Content "$root\CHANGELOG.md" -Raw -Encoding UTF8
$section = [regex]::Match($changelog, "(?ms)^## $([regex]::Escape($version))[^\n]*\n(.*?)(?=^## |\z)")
$notes = $section.Groups[1].Value.Trim()
if (-not $notes) { throw "CHANGELOG.md has nothing about version $version." }

if ($Out) { [IO.File]::WriteAllText([IO.Path]::Combine((Get-Location).Path, $Out), "$notes`n") } else { $notes }
