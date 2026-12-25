# -Part 1 to 3 can run at the same time (each with its own -Work folder), 0 = all in a row.
# Tests with a tiny game made from an unpacked one (-Data = folder with sys, files, ticket.bin ...). Takes seconds.
param([Parameter(Mandatory)][string]$Data, [Parameter(Mandatory)][string]$Wit, [Parameter(Mandatory)][string]$Work, [int]$Part = 0)
$ErrorActionPreference = 'Stop'; $exe = Join-Path (Split-Path -Parent $PSScriptRoot) 'Riivolution-WBFS-Builder.exe'; $env:CYGWIN = 'noglob'; $script:bad = 0
if (Test-Path -LiteralPath $Work) { throw 'work folder is there already' }; [void](New-Item -ItemType Directory $Work); Push-Location -LiteralPath $Work
function Put([string]$f, $v) { $f = Join-Path $Work $f; [void][IO.Directory]::CreateDirectory((Split-Path -Parent $f)); if ($v -is [string]) { [IO.File]::WriteAllText($f, $v, (New-Object Text.UTF8Encoding $false)) } else { [IO.File]::WriteAllBytes($f, [byte[]]$v) } }
function Fill([int]$n, [int]$v) { $b = New-Object byte[] $n; for ($i = 0; $i -lt $n; $i++) { $b[$i] = $v }; , $b }
function Ok([string]$what, [bool]$yes) { if ($yes) { "ok    $what" } else { "FAIL  $what"; $script:bad++ } }
function Tool([string[]]$a) {
  $l = Join-Path $Work 'log.txt'; if (Test-Path -LiteralPath $l) { Remove-Item -LiteralPath $l }
  $q = ($a + @('-wit', $Wit, '-log', $l, '-lang', 'en') | ForEach-Object { '"' + $_ + '"' }) -join ' '; $p = Start-Process $exe -ArgumentList $q -PassThru -Wait
  $script:text = if (Test-Path -LiteralPath $l) { [IO.File]::ReadAllText($l) } else { '' }; $script:code = $p.ExitCode
}
function Unpack([string]$f, [string]$to) { & $Wit extract $f $to --psel '-UPDATE' --pmode name -q; if ($LASTEXITCODE) { throw "wit $LASTEXITCODE" } }
function Bytes([string]$f) { , [IO.File]::ReadAllBytes((Join-Path $Work $f)) }

# the game: original program, a few small files, a channel and an update partition
foreach ($pt in 'DATA', 'CHANNEL', 'UPDATE') {
  [void](New-Item -ItemType Directory "$Work\game\$pt" -Force); foreach ($d in 'sys', 'disc') { if (Test-Path "$Data\$d") { Copy-Item "$Data\$d" "$Work\game\$pt\" -Recurse } }
  Get-ChildItem -LiteralPath $Data -File | ForEach-Object { Copy-Item $_.FullName "$Work\game\$pt\" }
}
Put 'game\DATA\files\a\one.bin' (Fill 100 1); Put 'game\DATA\files\a\sub\two.bin' (Fill 100 2); Put 'game\DATA\files\b\three.bin' (Fill 100 3); Put 'game\DATA\files\b\part.bin' (Fill 100 4); Put 'game\DATA\files\b\keep.bin' (Fill 100 5)
Put 'game\DATA\files\c\same.bin' (Fill 10 6); Put 'game\DATA\files\d\same.bin' (Fill 10 7); Put 'game\DATA\files\c\gap.bin' (Fill 10 8); Put 'game\DATA\files\R4QP\reg.bin' (Fill 10 9); Put 'game\CHANNEL\files\x.bin' (Fill 10 1); Put 'game\UPDATE\files\x.bin' (Fill 10 1)
& $Wit copy game game.wbfs --wbfs -q; if ($LASTEXITCODE) { throw "wit $LASTEXITCODE" }; & $Wit list --sections game.wbfs | Select-String 'partition'

# the mod: SD card root = folder "sd"
Put 'sd\mod\one.bin' (Fill 300 11); Put 'sd\mod\patch.bin' (Fill 8 12); Put 'sd\mod\tree\a\one.bin' (Fill 5 13); Put 'sd\mod\tree\a\sub\two.bin' (Fill 5 14); Put 'sd\mod\tree\neu\tief\new.bin' (Fill 5 15)
Put 'sd\mod\flat\three.bin' (Fill 7 16); Put 'sd\mod\flat\unknown.bin' (Fill 7 16); Put 'sd\mod\p-P-2.bin' (Fill 9 17); Put 'sd\mod\p-P-3.bin' (Fill 9 18); Put 'sd\mod\code.bin' ([byte[]](0xDE, 0xAD, 0xBE, 0xEF)); Put 'secret.bin' (Fill 9 99)
Put 'sd\riivolution\test.xml' @"
<!-- comment -- with dashes & more -->
<?xml version="1.0" encoding="utf-8"?>
<wiidisc version="1" root="/mod">
  <id game="R4Q" developer="01" version="2"><region type="P"/><region type="E"/></id>
  <options>
    <section name="S & T">
      <option id="files" name="Files" default="1"><choice name="On"><patch id="files"/></choice><choice name="Tree"><patch id="tree"/></choice><choice name="Bad"><patch id="bad"/><patch id="nowhere"/></choice><choice name="NoWay"><patch id="noway"/></choice></option>
      <option id="par" name="Par"><param name="n" value="2"/><choice name="On"><patch id="par"/></choice><choice name="Three"><param name="n" value="3"/><patch id="par"/></choice></option>
      <option id="boot" name="Boot"><choice name="On"><patch id="boot"/></choice></option>
      <option id="mem" name="Mem"><choice name="On"><patch id="mem"/></choice></option>
    </section>
    <macro id="par" name="ParMacro"><param name="n" value="3"/></macro>
  </options>
  <patch id="files">
    <file disc="/A/ONE.bin" external="one.bin"/>
    <file disc="/b/part.bin" external="patch.bin" offset="0x12" resize="false"/>
    <file disc="/b/keep.bin" external="patch.bin" offset="16" length="0x20"/>
    <file disc="/c/gap.bin" external="patch.bin" offset="20" fileoffset="4"/>
    <file disc="same.bin" external="patch.bin"/>
    <file disc="/neu/a b/c.bin" external="/mod/patch.bin" create="true"/>
    <folder external="flat"/>
    <savegame external="/save"/>
  </patch>
  <patch id="tree"><folder disc="/" external="tree" create="yes"/></patch>
  <patch id="par"><file disc="/{`$__gameid}{`$__region}/reg.bin" external="p-{`$__region}-{`$n}.bin"/></patch>
  <patch id="bad"><file disc="/a/one.bin" external="missing.bin"/><file disc="/none.bin" external="patch.bin"/><folder disc="/" external="nodir"/><file disc="/b/three.bin" external="patch.bin"/><shift source="/a" destination="/b"/></patch>
  <patch id="noway"><file disc="/a/one.bin" external="../../secret.bin"/><file disc="/../../../evil.bin" external="patch.bin" create="true"/><file disc="/b/x:y.bin" external="patch.bin" create="true"/><file disc="/a/one.bin" external="patch.bin"/></patch>
  <patch id="boot"><memory offset="0x80001800" value="9421FFF07C0802A64E800020"/><memory offset="0x80004000" value="80001800"/><memory offset="0x80004004" value="4BFFD7FD"/></patch>
  <patch id="mem">
    <memory offset="0x80004000" value="11223344"/>
    <memory offset="0x80007400" value="55" original="FF"/>
    <memory offset="0x80005800" valuefile="code.bin"/>
    <memory offset="0x90001000" valuefile="/mod/code.bin"/>
    <memory offset="0x80003F80" value="01020304" original="00000000"/>
  </patch>
</wiidisc>
"@
$g = "$Work\game.wbfs"; $x = "$Work\sd"

if ($Part -in 0, 1) {
Tool @('-game', $g, '-patch', $x, '-out', "$Work\1.wbfs"); $script:text; Ok 'files: built without warning' ($code -eq 0); Ok 'saved game is mentioned' ($text -match 'saved games'); Ok 'double name is mentioned' ($text -match '/c/same.bin')
Unpack '1.wbfs' 'o1'
Ok 'channel kept, update dropped' ((Test-Path 'o1\CHANNEL\files\x.bin') -and -not (Test-Path 'o1\UPDATE'))
$b = Bytes 'o1\DATA\files\a\one.bin'; Ok 'whole file' ($b.Length -eq 300 -and $b[299] -eq 11)
$b = Bytes 'o1\DATA\files\b\part.bin'; Ok 'offset rounded to 4, resize=false' ($b.Length -eq 100 -and $b[15] -eq 4 -and $b[16] -eq 12 -and $b[23] -eq 12 -and $b[24] -eq 4)
$b = Bytes 'o1\DATA\files\b\keep.bin'; Ok 'length with zeros, end cut' ($b.Length -eq 48 -and $b[15] -eq 5 -and $b[16] -eq 12 -and $b[24] -eq 0 -and $b[47] -eq 0)
$b = Bytes 'o1\DATA\files\c\gap.bin'; Ok 'gap filled, fileoffset' ($b.Length -eq 24 -and $b[9] -eq 8 -and $b[10] -eq 0 -and $b[20] -eq 12)
Ok 'name only: first file' ((Bytes 'o1\DATA\files\c\same.bin').Length -eq 8 -and (Bytes 'o1\DATA\files\d\same.bin').Length -eq 10)
Ok 'new file' ((Bytes 'o1\DATA\files\neu\a b\c.bin').Length -eq 8); Ok 'folder by names' ((Bytes 'o1\DATA\files\b\three.bin').Length -eq 7 -and -not (Test-Path 'o1\DATA\files\unknown.bin'))

Tool @('-game', $g, '-patch', $x, '-out', "$Work\1.wbfs"); Ok 'nothing is overwritten' ($code -eq 1); Tool @('-game', $g, '-patch', $x, '-out', $g); Ok 'original is safe' ($code -eq 1)
}
if ($Part -in 0, 2) {
Tool @('-game', $g, '-patch', $x, '-out', "$Work\2.wbfs", '-option', 'Files=Tree', '-option', 'Par=On', '-id', 'RTSP99', '-name', 'Test Game'); Ok 'tree: built' ($code -eq 0); Unpack '2.wbfs' 'o2'
Ok 'tree replaced and created' ((Bytes 'o2\DATA\files\a\one.bin').Length -eq 5 -and (Bytes 'o2\DATA\files\a\sub\two.bin')[0] -eq 14 -and (Bytes 'o2\DATA\files\neu\tief\new.bin')[0] -eq 15); Ok 'parameter' ((Bytes 'o2\DATA\files\R4QP\reg.bin')[0] -eq 17)
$l = & $Wit list --sections 2.wbfs; Ok 'own id and name' (($l -match '^id=RTSP99') -and ($l -match '^name=Test Game')); $tm = [Text.Encoding]::ASCII.GetString((Bytes 'o2\DATA\tmd.bin')); Ok 'id in tmd (saved game)' ($tm.Contains('RTSP'))
Tool @('-game', $g, '-patch', $x, '-out', "$Work\3.wbfs", '-option', 'Files=0', '-option', 'Par=Three'); Unpack '3.wbfs' 'o3'; Ok 'parameter of the choice' ((Bytes 'o3\DATA\files\R4QP\reg.bin')[0] -eq 18 -and (Bytes 'o3\DATA\files\a\one.bin').Length -eq 100)
Tool @('-game', $g, '-patch', $x, '-out', "$Work\4.wbfs", '-option', 'Files=0', '-option', 'ParMacro=On', '-noverify'); Unpack '4.wbfs' 'o4'; Ok 'macro' ((Bytes 'o4\DATA\files\R4QP\reg.bin')[0] -eq 18)

}
if ($Part -in 0, 3) {
Tool @('-game', $g, '-patch', $x, '-out', "$Work\5.wbfs", '-option', 'Files=Bad'); $script:text; Ok 'gaps stop the build' ($code -eq 2 -and -not (Test-Path '5.wbfs') -and $text -match 'missing.bin' -and $text -match 'none.bin' -and $text -match 'nodir' -and $text -match '<shift>' -and $text -match 'nowhere')
Tool @('-game', $g, '-patch', $x, '-out', "$Work\5.wbfs", '-option', 'Files=Bad', '-force'); Ok 'force builds' ($code -eq 0 -and (Test-Path '5.wbfs'))
Tool @('-game', $g, '-patch', $x, '-out', "$Work\6.wbfs", '-option', 'Files=NoWay', '-force'); Unpack '6.wbfs' 'o6'; Ok 'no way out of the folders' ((Bytes 'o6\DATA\files\a\one.bin').Length -eq 8 -and -not (Get-ChildItem $Work -Recurse -Filter '*evil*') -and $text -match 'secret.bin' -and $text -match 'not allowed')
Tool @('-game', $g, '-patch', $x, '-out', "$Work\7.wbfs", '-option', 'Files=0', '-option', 'Mem=On'); $script:text; Ok 'memory: built with start code' ($code -eq 0 -and $text -match '4 memory patches' -and $text -match 'start code' -and $text -notmatch 'detour')
Tool @('-game', $g, '-patch', $x, '-out', "$Work\a.wbfs", '-option', 'Files=0', '-option', 'Boot=On'); Ok 'loader at 80001800: detour' ($code -eq 0 -and $text -match 'detour for 0x80001800 at 0x([0-9A-F]{8})')
if ($matches) {
  $at = [Convert]::ToInt64($matches[1], 16); Unpack 'a.wbfs' 'oa'; $b = Bytes 'oa\DATA\sys\main.dol'; function W32([int]$i) { [int64]$b[$i] * 16777216 + $b[$i + 1] * 65536 + $b[$i + 2] * 256 + $b[$i + 3] }
  function AtMem([int64]$a) { for ($i = 0; $i -lt 18; $i++) { $m = W32 (0x48 + 4 * $i); if ($a -ge $m -and $a -lt $m + (W32 (0x90 + 4 * $i))) { return W32 ((W32 (4 * $i)) + $a - $m) } } }
  Ok 'detour: pointer and jump lead there' ((AtMem 0x80004000L) -eq $at -and (AtMem 0x80004004L) -eq (0x48000001L + $at - 0x80004004L))
  Ok 'detour: first instruction, then on' ((AtMem $at) -eq 0x9421FFF0L -and (AtMem ($at + 4)) -eq (0x48000000L + ((0x80001804L - $at - 4) -band 0x03FFFFFCL)))
}
}
if ($Part -in 0, 2) {
Tool @('-game', $g, '-patch', $x, '-out', "$Work\8.iso", '-option', 'Files=Tree'); Ok 'iso' ($code -eq 0 -and (Test-Path '8.iso')); Tool @('-game', "$Work\8.iso", '-patch', $x, '-out', "$Work\9.wbfs", '-option', 'Files=0', '-option', 'Par=On'); Unpack '9.wbfs' 'o9'; Ok 'iso as the game, patch on top of a patch' ($code -eq 0 -and (Bytes 'o9\DATA\files\neu\tief\new.bin')[0] -eq 15)
}
if ($Part -in 0, 1) {
# archives, wrong game, broken files
Add-Type -AssemblyName System.IO.Compression.FileSystem; [IO.Compression.ZipFile]::CreateFromDirectory($x, "$Work\mod.zip"); Tool @('-game', $g, '-patch', "$Work\mod.zip", '-list'); Ok 'zip' ($code -eq 0)
& "$env:SystemRoot\System32\tar.exe" -a -cf "$Work\mod.7z" -C $x .; Tool @('-game', $g, '-patch', "$Work\mod.7z", '-list'); Ok '7z' ($code -eq 0)
Put 'zip.zip' 'nonsense'; Tool @('-game', $g, '-patch', "$Work\zip.zip", '-list'); Ok 'broken archive' ($code -eq 1 -and $text -match 'unpack')
Put 'us\us.xml' '<wiidisc version="1"><id game="R4QE01"/><options/></wiidisc>'; Tool @('-game', $g, '-patch', "$Work\us", '-list'); Ok 'other region is refused' ($code -eq 1 -and $text -match 'another version')
Put 'br\br.xml' '<wiidisc version="1"><id></wiidisc>'; Tool @('-game', $g, '-patch', "$Work\br", '-list'); Ok 'broken xml' ($code -eq 1 -and $text -match 'broken'); Tool @('-game', $g, '-patch', "$Work\br\br.xml", '-list'); Ok 'broken xml, direct' ($code -eq 1)
Tool @('-game', "$Work\secret.bin", '-patch', $x, '-list'); Ok 'no game' ($code -eq 1 -and $text -match 'not a WBFS')
}
Ok 'no temporary folders left' (-not (Get-ChildItem $Work -Filter 'riiv_tmp*')); Pop-Location
"$script:bad failed"; exit $script:bad
