# Mac installer bundle

`make-bundle.sh <UnityModManagerInstaller folder> <out.zip>` (any path, relative or absolute; it refuses a missing or out-of-date `bin/mcs/KingmakerCoop.dll`, so build the mod first) builds `Kingmaker Co-op/` for a friend on a Mac:
double-click `Install Kingmaker Co-op.command`. It installs Unity Mod Manager 0.33.3 by its Doorstop method (no game
data file is patched: the loader files go inside `Kingmaker.app`, and `Contents/MacOS/Kingmaker` is renamed
`Kingmaker-original` with a small starter in its place so Steam starts the game through the loader), then the mod
into `<game>/Mods/KingmakerCoop`. `Uninstall Kingmaker Co-op.command` undoes it. A `.game-path` file next to the
installer (tests only) points it at another game folder.

The manager's files are not in this repository; the builder copies them from its official download (MIT licence,
included in the bundle). `run.sh` is the manager's Doorstop script with two settings filled in, as its installer does.

After a Steam update or "Verify integrity" (the game's program is back in place of the starter, the loader files and
`Kingmaker-original` are left), the installer takes the program now in place as the real one and puts the starter
back; the uninstaller removes the left-over files. `bash tests/installer-test.sh` checks install, reinstall, uninstall
and both of those cases against a fake game folder (no Mac needed; it does not show what Steam really does on a Mac).
