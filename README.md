# KokiRP Launcher

Players download `KokiRP-Launcher.exe` from the Releases page, pick their own GTA San Andreas 1.0 US folder, and click the button. It installs SA-MP, installs or updates the KokiRP files, and joins the server.

## Changing what players get

Push to `main`. Players get the change the next time they start the launcher.

- **Mods and cars:** put files in `pack/` the way they sit in the GTA folder. `pack/modloader/colt/colt.dff` lands in `modloader/colt/colt.dff`. Files over 100 MB don't fit on GitHub this way.
- **What's in it now:** `vehskin.asi` shows the custom cars, and `vorbisFile.dll` ([Ultimate ASI Loader](https://github.com/ThirteenAG/Ultimate-ASI-Loader), MIT) makes GTA load it. `keepIfContains` in `config.json` leaves a player's own `vorbisFile.dll` alone when it already mentions `.asi`, because then it is a loader too.
- **Trying something first:** put it in `pack-test/` instead, laid out the same way. Only players who tick **Test version** in the launcher get it, on top of the normal files. The box shows only while `pack-test/` has files. To release it to everyone, move it to `pack/`.
- **Removing a file:** delete it from `pack/`. The launcher removes it for players and puts back any file it replaced.
- **Server address:** players paste it into the launcher once and it is remembered on their PC. Send it to them privately. `server` in `config.json` would fill it in for everyone, but it is public, so keep it empty while the server runs on a home connection.
- **SA-MP version:** `samp` in `config.json`. SA-MP's licence forbids sharing its files, so the launcher runs the original installer from a mirror and checks its hash.

This repository must be public, or players can't download from it. Never put GTA's own files, passwords or the server scripts here.

## Building

`dotnet build src -c Release`, and `dotnet run --project test` for the tests (on Linux: build, then run with `mono`).
