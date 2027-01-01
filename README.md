# NBT Companion Classic

One Windows program (a single `.exe`, nothing to install) for the **original BMW NBT** (iDrive 4, 2012-2016): installs, updates and
removes **Android Auto and CarPlay** from [valinet/nbt-aacp](https://github.com/valinet/nbt-aacp) (cable or wireless, the project
that moves on) or [JayJay3071/nbt-android-auto](https://github.com/JayJay3071/nbt-android-auto) (cable, 2026.12.14). For **NBT EVO** use [NBT Companion](https://github.com/deathwalker80/nbt-companion).

**Status: 1.1.11, not tested in a car yet.** The install, update, removal, restart and diagnostic steps, the
sysetshell step and the BMW online services fix were run against a simulated head unit (OpenSSH on ports 22 and 31, fake QNX tools, a fake
sysetshell with prompts), with the real release zips of JayJay3071 (2026.11.10.2 to 2026.12.14) and valinet (2026.12.24.150 to
2026.12.26.169), and with the loaders of both projects compiled for the PC.

| Page | |
|---|---|
| 1 Connection | Finds the car (HSFZ identification, UDP 6811: VIN and gateway), checks SSH ports 22, 31 and 8000, logs in as `root` (on port 8000 with the web interface's user, `admin` / `admin` by default; address `169.254.199.99` and the NBT / NBT EVO default password pre-filled and editable; the password is never saved), reads what the unit is: `uname`, NBT version from the system log, HMI version (`/opt/hmi/data/ro/version.txt`), clock (a year before 2020 is flagged: Android Auto then drops the phone), and an NBT EVO (`/net/hu-omap`) is refused. When the head unit is not reached it says why, with the steps to take: no network port, cable without signal, wrong address, car silent, SSH closed. **Automatic connection** with the cable in: port 22 first, then 31. |
| 2 SSH: opening | See below. |
| 3 Android Auto / CarPlay | **valinet/nbt-aacp**, releases and pre-releases since 2026.12.24: takes `NBT-AndroidAuto-Installer-<version>-python.zip`, checks GitHub's SHA-256 and every file of the manifest, then the same steps as its installer over SSH: the package goes into `/var/opt/hmi/data/rw/NbtAndroidAutoUpdate`, then the new loader, the request last; the head unit puts it into the slot not in use at its next start. Goes on top of JayJay3071 2026.12.08 and 2026.12.14 without removing anything. Its SRM option (`/var/opt/sys/srm.cfg`, install without coding) and its USB stick way are not in this app: use its own installer. Going back from valinet to JayJay3071 removes the package first. **JayJay3071/nbt-android-auto**: lists the releases and pre-releases of JayJay3071/nbt-android-auto, downloads `NBT-AndroidAuto-Python-<version>.zip`, checks GitHub's SHA-256, `SHA256SUMS.txt` and every file of `payload/manifest.json` (SHA-256 and size), refuses targets outside `/var/opt/hmi/data/rw/NbtAndroidAutoRT` and `/var/opt/hmi/data/rw/Plugins/NbtAndroidAuto`. Since 2026.12.14 the package has **two slots**: the install goes into the one not running, with the same steps as `nbt_aa_installer.py` 2026.12.14 (`unproven` mark, files, `version`, slot file, loader swapped in with two renames; files already equal are not written again). On the first start of a new version leave the ignition on for 2 minutes. A package up to 2026.11.28 is never overwritten by a newer one: the app removes it, restarts the head unit and asks to press Install again. Versions up to 2026.11.28 are neither listed nor installed (no protection against a restart loop, see nbt-android-auto #59). 2026.12.08 (one folder) installs with these steps: preflight (QNX, NmeCmdLine, Cinemo configuration, writable data folder, NbtAad warning), every file written as `.tmp`, read back byte for byte, `chmod`, renamed; plugin manifest last; `vid.dpi`, `disabled` removed, `iap.off` removed (sound on), `decoder.hw` only at the first install, gateway file for "Restart NBT", `VERSION`. The procedure is known for the installer versions of 2026.11.10.2, 2026.11.24, 2026.11.24.2/26, 2026.11.28, 2026.12.08 and 2026.12.14 (SHA-256 of `nbt_aa_installer.py`); a release with another installer is installed only after the user approves it. Going back to an older version asks first. On software of 2012-2013 (the two digits after the letter: `NBT_A12...`, `NBT_B13...`) the install first says what works with the chosen version: music on 2013 software since valinet's 2026.12.27.174, never on source F3 with 2012 software (it names BMW's newer software for the same head unit, `NBT_O16255A` or `NBT_L15184A`, and the risk of that flash), the controller since 2026.12.25.161. If the connection drops while files are written, the app connects again for up to 120 seconds, goes on from where the file stopped and checks every file again before the package is declared ready. When iDrive has not loaded the package since the head unit started, the page says so and what to do (restart, or the coding `REMOTE_HMI = aktiv` in HU_NBT). Leave `TERMINAL_UI` as it is, even if `REMOTE_HMI` still has to be coded: it is not needed, and switching it on left the screen black on several cars until the old coding was put back (valinet/nbt-aacp discussion 453). Save a copy of the coding before changing it: an X3 F25 left without any sound was fixed by restoring the BimmerCode backup (discussion 489). **NBT without navigation, with the small 6.5" screen**: nobody has confirmed yet that the packages work there (valinet/nbt-aacp discussion 487), better wait. **Uninstall**: stops the service and removes exactly the folders of the package; `srm.cfg` of HU Tool (SSH on port 31) stays; an install made with valinet's SRM option is removed by the head unit at its next start. **Restart NBT**: `nbt_reset` of the package (UDS `11 01`; since 2026.12.14 to the head unit's own diagnostic server, before that through the gateway, HSFZ 6801), first its own dry run `-n`; without `nbt_reset` on the head unit the app sends it through the gateway; never `/sbin/shutdown`. |
| 4 Versions and options | What is in slot A and slot B, and back to the other slot (a slot that is incomplete or whose first start was cut short is refused). Low-power profile for ID3 or defaults: 30 fps is set only when every version on the head unit is valinet's 2026.12.28.182 or later, because at 30 the video of the versions before it stops at the start (black screen, valinet/nbt-aacp discussion 418); when the app finds the limit set with an older version it offers to remove it. Two options of 2026.12.14: iPhone at 500 mA, audio source F6; with 2026.12.27.174 or later the app offers to go back to F3. **Fix controller**: when the iDrive controller does nothing in Android Auto / CarPlay on older NBT software (2012-2013), adds `NBT_MOST_MINOR=3` to `boot.sh` of the slots, only when `knob.log` shows exactly this fault; kept by updates made with the app; **Undo** removes it. **Music over Bluetooth**: for cars that refuse both music sources, F3 and F6 (`ERROR 42` in `knob.log`: prompts are heard, music is not). CarPlay stays on the cable and the music goes over the phone's Bluetooth: `NBT_BT_AUDIO=0` and `NBT_PLAY_AUX=0` in `boot.sh` of the slots, written only when the log shows F6 refused (F3 on software of 2012) and "Always keep telephone connected via Bluetooth" is ticked; kept by updates, **Undo** removes them. Reported by one owner (nbt-android-auto #203), not a real fix. |
| 5 Diagnostics | Two read-only ZIPs with the same files, `...-complete.zip` with everything and `...-public.zip` without personal data (VIN, telephone numbers, names, streets, Wi-Fi names, positions, device addresses; only known kinds, listed in `privacy.txt`: look through it before posting): `versions.txt`, `cpu.txt` (CPU time per thread, for units that are slow or restart), the package logs, `/fs/ram3` logs (every session since the start, `switch.log`), the head unit's crash and restart reports (`/var/dump`), the last graphics freeze, the car's media tables (`media.txt`, SELECT only: valinet asks for them on cars with silent music), the system log, gateway, versions of the slots, vid.dpi, sessions.log, an overview and the complete log of the app. If the connection drops, or the PC switches off, the files collected until then are kept (`...-partial-...zip` with `missing.txt`, or the folder `...-in-progress`). **If the head unit keeps restarting**: let it restart (since 2026.12.14 a new version that crashes in its first 2 minutes is not started again), then "Uninstall" on page 3 over SSH. The stick with `disable_aacp.txt`, prepared by versions 1.1.5 to 1.1.10, **does not work**: the car mounts it too late (valinet/nbt-aacp discussion 371). |

## Opening SSH

The stock NBT does not accept SSH logins.

**Over the ENET cable (since 1.1.2, no stick).** Page 2, **Open SSH over ENET** downloads
[NBT Tool](https://github.com/mmsa-tech/nbt-tool) by MMSA TECH (GPL-3.0-only, not part of this app) from its releases,
checks the SHA-256 published by GitHub and starts it unchanged. In its first tab: FIND CAR, then OPEN SSH; when port 22
answers this app connects by itself. SSH stays open until the head unit restarts: do not press its REBOOT NBT button before
you are done. Its author reports 30+ cars; not tried
in a car together with this app yet. It opens only units with bootloader (BTLD) `00001275`: for the others there is no safe
way today (kdrcoding/bmw-headunit-carplay #76, #94), so do not buy FC codes for them and do not force it.

**With a USB stick (permanent).** The documented way without opening the unit
([Bimmerfest "Enable SSH"](https://www.bimmerfest.com/threads/enable-ssh.1495527/), tested by its author on NBT ID4,
I-level F025-17-03-510):

1. A file `UPDxxxxx.bin` made by **HU Tool** (Patching -> NBT-SSH -> Generate). HU Tool is a closed third-party
   program: **this app neither contains it nor makes the file.**
2. **Prepare stick**: the app copies that file to an empty FAT32 stick as `UPD` + 5 digits (proposed: the last 5 of
   the VIN) and reads it back. It never formats or deletes anything on the stick.
3. In the car, ignition on: stick in, iDrive -> Settings -> Software update -> Update software. It ends with an error.
4. While the stick is in, SSH answers on **port 31** (`root` / same password): the app connects by itself.
5. **Make SSH permanent**: in `sysetshell` the app sends `connect`, `login Diagnose`, `setk SYS_DEBUG=0x01`, `store`,
   `exit`, each line only after the `syset:>` prompt; on a missing prompt or an answer with error words it stops
   before `store` and leaves with `exit` (nothing stored). Refused when port 22 already answers.
6. Remove the stick, unplug the cables, lock the car and let it sleep: SSH then answers on port 22.

**BMW online services after the unlock.** The HU Tool NBT-SSH file leaves its start-up entry on the head unit
(`/var/opt/sys/srm.cfg`): at every start it loads `/var/opt/sys/libsrm.so`, which turns the head unit's packet filter off
(`pfctl -d`) and starts SSH on port 31 every 15 s. BMW's own online connection runs through that filter, so My BMW, remote
lock, BMW Online and the automatic clock stop. Page 2: **Check online services** (read only: `srm.cfg`, `srm.cfg.off`,
`/etc/inetd.conf` to the log), **Fix online services** (moves `srm.cfg` to `srm.cfg.off`, only when it is the stick file's
own entry, only connected on port 22 because port 31 goes away, never over an existing file, checked after; it applies at the
next start of the head unit), **Undo fix** (puts it back). Source: [JayJay3071/nbt-android-auto #195](https://github.com/JayJay3071/nbt-android-auto/issues/195)
(reported working by two users on an F11, NBT_O16255A); same fix and file name as NBT CarPlay 1.1.0 (kdrcoding), so
either app can undo the other's. Not tried in a car with this app.

**SSH without unlocking BMW's:** with valinet's package on the head unit (since 2026.12.24.150, also installed with its USB
stick), hold BACK, OPTION > Settings > System > Developer Options > **Enable SSH and SFTP on port 8000**. The app then connects
on port 8000 with the web interface's login (`admin` / `admin` by default, editable on page 1). It is used only when ports 22 and
31 are closed. An X5 F15 owner ran commands and saved the logs through it with valinet's installer (valinet/nbt-aacp PR 551);
not tried in a car with this app. That SSH goes away with the package: for changes that need the package removed first the app
stops before writing anything. Change the default password: whoever is on the car's Wi-Fi and knows it has root access.

**Closing SSH:** this app does not do it. valinet's official installer has a **Close SSH** button over ENET since
2026.12.29.203: it restores the state saved when SSH was opened with it, otherwise the locked factory state. Not tried
with this app. Opening SSH changes the head
unit's configuration: at your own risk. Xayanix's nbt-evo-ssh-unlocker (used by NBT Companion) is **not** for the
original NBT (NBT-Evo 007.xxx only).

Every operation is written to a complete log (`%LOCALAPPDATA%\NBT-Companion-Classic\logs`). The password never
reaches it. Interface in Italian and English. Self-update from the releases of `deathwalker80/nbt-companion-classic`
(asset `NBT-Companion-Classic.exe`, GitHub SHA-256 and version inside the exe checked); it asks first.

## Build

```
dotnet publish src/NbtClassic/NbtClassic.csproj -c Release -o out
```

.NET 8 SDK, output `out/NBT-Companion-Classic.exe` (self-contained single file). SSH.NET 2024.2.0, as NBT Companion.

## Licence and credits

PolyForm Noncommercial 1.0.0. Noncommercial use only.

* **JayJay3071** - nbt-android-auto (PolyForm Noncommercial 1.0.0 / GPL-3.0-only parts). This app does not include or
  redistribute its files: it downloads the release from GitHub onto the user's PC.
* **Valentin Radu (valinet)** - nbt_decoder, nbt_carplay, nbt_reset (GPL-3.0-only, binary releases by his permission,
  shown by the app under "Credits").
* **MMSA TECH** - NBT Tool, SSH over ENET (GPL-3.0-only; downloaded from its author, not included).
* **nanaisu / Sq00ky** - NBT-AAD, the Android Auto core used by nbt-android-auto.
* **DeathWalkeR** - this program.

Not affiliated with or endorsed by BMW, Google, Apple, JayJay3071 or the HU Tool authors. Use at your own risk.

## In italiano

App Windows unica per l'NBT originale: collegamento via cavo ENET (porta 22, oppure 31 con la chiavetta), aiuto
all'apertura dell'SSH (copia sulla chiavetta del file UPD generato da HU Tool, non incluso, e passo `sysetshell`
automatico che rende l'SSH permanente), installazione / aggiornamento / rimozione del pacchetto Android Auto + CarPlay
di JayJay3071 con controlli prima di scrivere, riavvio con `nbt_reset`, diagnostica. Chiusura dell'SSH non disponibile.
Dalla 1.1.1, pagina 2: controllo e riparazione dei servizi BMW online fermi dopo lo sblocco con la chiavetta (sposta
`/var/opt/sys/srm.cfg` del file di HU Tool in `srm.cfg.off`, solo collegati sulla porta 22; si annulla), come nella issue
#195 di nbt-android-auto. Non provata in auto con questa app.
Dalla 1.1.2: apertura dell'SSH dal cavo ENET con NBT Tool di MMSA TECH (scaricato dal suo autore, non incluso),
riparazione del controller iDrive sulle NBT 2012-2013, versioni fino alla 2026.11.28 non piu' installabili.
Dalla 1.1.3: quando la testata non viene raggiunta l'app dice il motivo e cosa fare (presa di rete assente, cavo senza
segnale, indirizzo sbagliato, auto che non risponde, SSH chiuso); prima di installare su un software molto vecchio
(`NBT_B...`) avvisa che le conferme sono poche.
Dalla 1.1.4, pagina 4 "Musica via Bluetooth": per le auto che rifiutano sia F3 sia F6 (ERROR 42, indicazioni si' e musica
no) CarPlay resta sul cavo e la musica passa dal Bluetooth del telefono. Rimedio di un proprietario (nbt-android-auto
#203); si scrive solo se il log mostra il difetto e si annulla.
Dalla 1.1.5: versioni di valinet/nbt-aacp (cavo e senza cavo) accanto a quelle di JayJay3071, chiavetta d'emergenza (tolta nella 1.1.11: non funziona), l'app dice se iDrive non ha caricato il
pacchetto (riavvio o codifica), avviso prima di installare esteso ai software `NBT_C` e `NBT_D`.
Dalla 1.1.7: profilo basso consumo senza i 30 fps con le versioni prima della 2026.12.28.182 (schermo nero), con avviso e
rimozione se sono gia' attivi; consigli sulla musica per i software 2012 e 2013; diagnostica in due zip, completo e senza dati
personali; se il collegamento cade durante la scrittura l'app si ricollega e riprende da dove era; avviso per le testate con
bootloader diverso da `00001275`, su cui l'SSH non si apre in modo sicuro.
Dalla 1.1.9: diagnostica con tutte le sessioni dall'accensione, i rapporti di riavvio della testata e `switch.log`, salvata anche
se il collegamento cade; avvisi su `TERMINAL_UI` e sullo schermo piccolo da 6.5"; indicato come chiudere l'SSH.
Dalla 1.1.10: collegamento anche sulla porta 8000, l'SSH del pacchetto di valinet (si accende dal menu dell'auto, l'SSH di BMW puo'
restare chiuso); installer 2026.12.30.210 e 2026.12.31.215 riconosciuti; avviso sulla 210.
Dalla 1.1.11: tolta la chiavetta d'emergenza, che non funziona (l'auto la monta troppo tardi); al suo posto, a pagina 5, cosa fare
se la testata si riavvia di continuo; consiglio di salvare la codifica prima di cambiarla.
