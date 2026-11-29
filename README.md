# Gomodere Loader

Windows launcher for **CS:GO Legacy (csgo.exe, x86)**. Uses the supplied `c.exe`
injector unchanged, and downloads `gomodere.dll` plus its SHA-256 checksum from
[the Gomodere nightly Release](https://github.com/elliotlarpson/gomodere/releases/tag/nightly).

## Use

Download `gomodere-loader-win-x86.zip` from this repository's Releases, extract
it and run `GomodereLoader.exe`. Keep the included `c.exe` beside it.

- Select the actual `csgo.exe` if automatic path discovery does not find it.
- **Запустить CS:GO** starts the game manually.
- **Auto run CS:GO** starts it when loading the DLL if it is not already running.
- **Обновить DLL** downloads and checks the latest DLL.
- **Загрузить gomodere.dll** waits for client.dll/engine.dll, then sends
  `csgo.exe` and `gomodere.dll` to the supplied injector's standard input.
- The injector uses its working directory for the DLL's full path, so spaces in
  the installation path are supported. The game is not launched with the Steam
  app-730 URI because that can select a different game version.

Settings, cached DLL, and the previous DLL are kept in `%LOCALAPPDATA%/GomodereLoader`.
Nothing runs at Windows startup. Downloading an update does not inject it. The UI
starts no game/injector until the corresponding button is pressed.

Windows .NET Framework 4.8 and the injector's Microsoft Visual C++ x86 runtime
are required. The original injector SHA-256 is
`039a8073a94ff5c2104bac2087e62576f2fc69ef57430e53f8f998a8d4173fd6`.
The injector binary is user-supplied; this repository does not modify its code.

## Install through PowerShell

Run `download.ps1` from a PowerShell session. It gets the release ZIP and validates
its SHA-256. It does not execute downloaded programs. Extract the verified archive
and open `GomodereLoader.exe` manually.

## Build / validation

Run `powershell -NoProfile -File .\build.ps1`. No NuGet packages or .NET SDK are
needed. The .NET Framework compiler builds the x86 WinForms executable; the build
then runs `--self-test` for settings, checksum parsing, release-source restrictions
and the bundled injector's hash/PE format. Actual game launch and injection are
not run by the tests. The injector's console prompt protocol was identified by
static inspection; an end-to-end injection test is still required on the game.
