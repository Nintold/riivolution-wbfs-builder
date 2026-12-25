# Riivolution WBFS Builder

Builds a Riivolution patch into **your own** copy of a Wii game and writes a new WBFS (or ISO) file, for example for USB Loader GX or Dolphin. No SD card and no Riivolution needed afterwards.

*Deutsche Anleitung: [weiter unten](#deutsch)*

![The window of the program](Vorschau.png)

**You need your own copy of the game.** There is no game and no patch in this repository. The file you build contains your game: do not share it.

## How to use it

1. Download the ZIP from [Releases](../../releases), unpack it, start `Riivolution-WBFS-Builder.exe` (Windows 10 or 11).
2. Drag your game (WBFS or ISO) and the patch (ZIP, folder or XML file) into the window. Take the whole ZIP or folder of the patch, not only the XML file.
3. Check the options of the patch and click **Build the new file**. Your original is only read. You need about twice the size of the game as free space.

The free helper program [wit](https://wit.wiimm.de/download.html#os-cygwin64) by Wiimm is needed once. Leave its ZIP file in your Downloads folder, the program finds it there.

## What works

- Files and folders: replace, add, change partly
- Memory patches: plain, with condition, with search, Ocarina
- Options with choices, parameters, macros, placeholders for game, region and maker
- Own game ID and name, splitting above 4 GB for FAT32

## What does not work

- Redirecting saved games to the SD card. The new file uses the saved game of the original, unless you give it an ID whose first four characters differ.
- Patches that load files from the SD card while the game runs. The program cannot detect these.
- `<shift>` and `<dlc>`, GameCube games, RVZ files (convert them to ISO in Dolphin first)

If files are missing or a change cannot be built in, the program tells you before building and asks.

## Tested so far

In Dolphin, compared with its own Riivolution support:

- Mario Strikers Charged Football (Europe) with Strikers Chargedup
- New Super Mario Bros. Wii (Europe) with Newer Super Mario Bros. Wii 1.30: start, title screen and demo levels

**Not tested yet: a real Wii.** Reports are welcome, please name game ID, patch and the text in the lower part of the window.

## Command line

`Riivolution-WBFS-Builder.exe -help` lists everything. Example:

```
Riivolution-WBFS-Builder.exe -game game.wbfs -patch mod.zip -option "Name=Choice" -out new.wbfs
```

## Building the program

Run `src\build.cmd`. It uses the C# compiler that is part of Windows, nothing has to be installed. `src\package.cmd` makes the ZIP file for a release. `src\stub.s` is the PowerPC start code, its assembled form is in `Dol.cs`. The tests are in `test`.

## Deutsch

Baut einen Riivolution-Patch fest in dein eigenes Wii-Spiel ein und schreibt eine neue WBFS- oder ISO-Datei. Auf einem deutschen Windows ist das Programm deutsch.

1. ZIP unter [Releases](../../releases) laden, entpacken, `Riivolution-WBFS-Builder.exe` starten.
2. Spiel und Patch (am besten das ganze ZIP oder den ganzen Ordner) in das Fenster ziehen.
3. Optionen prüfen, **Neue Datei bauen** klicken. Das Original wird nur gelesen.

Einmal nötig ist das kostenlose Hilfsprogramm [wit](https://wit.wiimm.de/download.html#os-cygwin64). Die ausführliche Anleitung mit allem, was geht und was nicht, liegt im ZIP. Die neue Datei enthält dein Spiel und darf nicht weitergegeben werden.

## Credits and license

- Idea, direction and testing: [Nintold](https://github.com/Nintold)
- Program code, tests and manual: written by [Claude](https://claude.com/claude-code), the AI by Anthropic
- [wit](https://wit.wiimm.de/) by Dirk Clemens (Wiimm), not included
- Behaviour modelled on Riivolution and on Dolphin's Riivolution support, no code taken from them

[MIT license](LICENSE). Not connected with Nintendo.