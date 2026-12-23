# Contributing

## Improve or add a language

Texts are in [`src/EdgeNap/Lang`](src/EdgeNap/Lang), one JSON file per language. The first translations were made
with the help of AI and have not been reviewed by native speakers yet, so corrections are very welcome, even for a
single word.

To add a language, copy `en.json`, name it after its Windows culture code
(`nl.json`, `pt-PT.json`), translate the values and keep the `{0}`. That is all: the app finds it by itself, and a
test checks that nothing is missing. Then look at every window in every language:

```powershell
dotnet build src/EdgeNap -c Release
src\EdgeNap\bin\Release\net48\EdgeNap.exe --demo --shots shots
```

## Build

You need the [.NET SDK](https://dotnet.microsoft.com/download) 10 or later, on Windows.

```powershell
.\build.ps1
```

`dist\` then holds the portable exe, the installer and their checksums.

## Release

1. Change `<Version>` in `src/EdgeNap/EdgeNap.csproj` and add a section to `CHANGELOG.md`.
2. Tag that commit `v` + the version, `v1.1.0` for example, and push the tag.
3. GitHub tests, builds and drafts the release, with the files and the changelog. Read it, then publish it.

The app itself uses no package at all, and should stay that way. xunit is for the tests, WiX for the installer.

## Try it without the screen

`EdgeNap.exe --demo` runs with a simulated screen that has the quirks of the real one, and never touches your
settings. The tests use the same simulation. If your screen behaves in a way the simulation does not, please tell us:
that is how we found most of our bugs.

## Where things are

| Folder | |
|---|---|
| `src/EdgeNap/Core` | decisions without Windows or the screen: who wins, when it is night, settings, languages |
| `src/EdgeNap/Display` | the screen: DDC/CI, retries, simulation |
| `src/EdgeNap/Shell` | Windows: tray icon, shortcut, lock, startup, touch, commands |
| `src/EdgeNap/UI` | the windows |
| `src/EdgeNap/EdgeController.cs` | ties them together |
