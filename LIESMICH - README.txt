Riivolution WBFS Builder 1.0.1
==============================
Baut einen Riivolution-Patch fest in dein eigenes Wii-Spiel ein. Heraus kommt
eine neue WBFS-Datei (oder ISO), z. B. für USB Loader GX oder Dolphin. Eine
SD-Karte mit Riivolution ist dann nicht mehr nötig.

DU BRAUCHST DEIN EIGENES SPIEL. In diesem Paket ist kein Spiel und kein Patch.
Die neue Datei enthält dein Spiel und darf nicht weitergegeben werden.


SO GEHT ES
1. Diese ZIP-Datei ganz entpacken, "Riivolution-WBFS-Builder.exe" starten.
   Warnt Windows: "Weitere Informationen", "Trotzdem ausführen".
2. Spiel (WBFS oder ISO) und Patch (ZIP, Ordner oder XML-Datei) in das Fenster
   ziehen oder auswählen. Beim Patch am besten das ganze ZIP oder den ganzen
   Ordner nehmen, nicht nur die XML-Datei: die anderen Dateien gehören dazu.
3. Die Optionen des Patches prüfen.
4. "Neue Datei bauen". Das dauert ein paar Minuten. Dein Original wird nur
   gelesen. Frei sein muss etwa das Doppelte der Spielgröße.

Einmal nötig ist das kostenlose Hilfsprogramm "wit" von Wiimm:
https://wit.wiimm.de/download.html#os-cygwin64
Das Programm findet die ZIP-Datei von selbst im Ordner "Downloads".


WAS GEHT
- Dateien und Ordner ersetzen, ergänzen und teilweise ändern
- Speicher-Patches: feste Adresse, mit Bedingung, mit Suche, Ocarina
- Optionen mit Auswahl, Platzhalter für Spiel, Region und Hersteller

WAS NICHT GEHT
- Spielstände auf die SD-Karte umleiten. Das kann nur Riivolution selbst. Die
  neue Datei benutzt den Spielstand des Originals. Einen eigenen bekommt sie
  mit einer Spiel-ID, deren erste vier Zeichen anders sind, z. B. RXXP01 statt
  R4QP01. Das vierte Zeichen ist die Region und sollte gleich bleiben.
  Manche Spiele prüfen ihre ID, dann das Feld leer lassen.
- Patches, die im laufenden Spiel von der SD-Karte nachladen.
- GameCube-Spiele. RVZ-Dateien vorher in Dolphin in ISO umwandeln.
Lässt sich ein Teil eines Patches nicht einbauen, sagt das Programm es vorher
und fragt, ob es trotzdem bauen soll.


ENGLISH
Builds a Riivolution patch into your own Wii game and writes a new WBFS file (or
ISO), for example for USB Loader GX or Dolphin. YOU NEED YOUR OWN COPY OF THE
GAME. The new file contains it: do not share it.

Unpack this ZIP file, start "Riivolution-WBFS-Builder.exe", drag game (WBFS or
ISO) and patch (ZIP, folder or XML file) into the window, check the options,
"Build the new file". The free helper program "wit" is needed once:
https://wit.wiimm.de/download.html#os-cygwin64 (leave the ZIP in "Downloads").

Works: files and folders (replace, add, change partly), memory patches (plain,
with condition, with search, Ocarina), options, placeholders.
Does not work: saved games on the SD card (the new file uses the saved game of
the original unless you give it its own game ID, the first four characters
count), patches that load from the SD card while the game runs, GameCube games.
If a part of a patch cannot be built in, the program tells you before and asks.

Command line: Riivolution-WBFS-Builder.exe -help


Idee, Leitung und Tests / idea, direction and testing: Nintold
Programm und Anleitung geschrieben von / program and manual written by:
Claude, die KI von / the AI by Anthropic

The source code is in the folder "src" (build.cmd uses the compiler of Windows).
Uses wit by Dirk Clemens (Wiimm), not included. Behaviour modelled on Riivolution
and on Dolphin's Riivolution support. Not connected with Nintendo.
