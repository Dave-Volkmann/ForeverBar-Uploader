# Privacy / Datenschutz

Status: 27 December 2026. Project: [ForeverBar Uploader](https://github.com/Dave-Volkmann/ForeverBar-Uploader), maintained by [Dave Volkmann](https://github.com/Dave-Volkmann). This notice describes the desktop application. The recipient website is [Azeroth Forever](https://azeroth-forever.net/); consult its current privacy notice and contact information for server-side processing and data-subject requests.

## Deutsch

### Welche Daten werden verarbeitet?

Der Uploader ist ein freiwilliges Werkzeug, das vom ForeverBar-Addon vorbereitete AFD-Exportblöcke mit Spielbeobachtungen (z. B. Quests, Gegenstände, NPCs, Flug- und Reisebeobachtungen) überträgt. Er durchsucht lokal die üblichen WoW-Installationspfade, Windows-Installationseinträge und laufende WoW-Prozesse, um die Installation zu finden. Alternativ kann ein Ordner manuell ausgewählt werden. Im ausgewählten WoW-Ordner liest er nur die für den Transport vorgesehenen Tabellen `ForeverBarUpload` und `ForeverBarUploadManifest` in den ForeverBar-SavedVariables. Er führt keine Lua-Dateien aus und dekodiert die AFD-Blöcke nicht.

Die Automatik ist bei einer neuen Installation ausgeschaltet. Erst nachdem der Nutzer sie ausdrücklich erlaubt, sendet der Uploader die vom Addon bereitgestellten AFD-Blöcke über HTTPS an:

- `https://azeroth-forever.net/api/foreverbar/v1/upload`

Die AFD-Blöcke dienen der gemeinsamen Spieldatenbank. Der Uploader sendet keine kompletten SavedVariables, keine lokalen Pfade, keine Zugangsdaten, keine WoW-Konto-/Charakternamen als separate Felder und keine lokalen Batch-IDs. Da der AFD-Export als unveränderter Block übertragen wird, bestimmt das Addon dessen Inhalt. Bei jeder HTTPS-Anfrage erhält der Zielserver außerdem technisch notwendige Verbindungsdaten wie die IP-Adresse. Das Programm hat keine eigene Werbe- oder Telemetrie-Schnittstelle, sendet keine Absturzberichte und enthält keine eigene Update-Schnittstelle. Eine künftig installierte ClickOnce-Version prüft vor dem Programmstart automatisch am konfigurierten HTTPS-Bereitstellungsserver nach Programmupdates. Dabei fallen technisch notwendige Verbindungsdaten (z. B. IP-Adresse) und Anfragen nach Programmdateien an, unabhängig von der Zustimmung zur Übertragung von Spieldaten. Es werden dabei keine AFD-Blöcke oder Spielerdaten gesendet. Die portable Version führt keine automatische Updateprüfung durch.

### Lokale Speicherung und Änderungen

Unter `%LOCALAPPDATA%\ForeverBarUploader` speichert der Uploader Einstellungen (WoW-Ordner, Upload-Zustimmung) und die Warteschlange: noch nicht bestätigte bzw. abgelehnte AFD-Blöcke, Inhaltsprüfsummen und bestätigte Importstatistiken. Nach einer zum Block passenden Serverbestätigung wird dessen lokale Warteschlangendatei entfernt; die Bestätigung bleibt lokal erhalten. In kompatiblen Addon-Versionen kann eine lokale Lua-Datei mit ausschließlich bestätigten Batch-IDs im ForeverBar-Addon-Ordner aktualisiert werden. Das Addon entfernt daraufhin beim nächsten vollständigen WoW-Start nur die unveränderte, vollständig bestätigte Sammlung. SavedVariables werden nicht durch den Uploader umgeschrieben.

„Mit Windows starten“ ist optional und schreibt einen Eintrag in den Autostart des aktuellen Windows-Benutzers. Das Deaktivieren entfernt diesen Eintrag.

### Kontrolle und Löschen

Die Datenupload-Einstellung kann jederzeit deaktiviert werden. Dadurch werden neue Übertragungen gestoppt; ein bereits vom Server angenommener Import lässt sich damit nicht rückgängig machen. Die lokale Warteschlange bleibt erhalten und wird bei erneuter Zustimmung weiterverarbeitet.

Anleitung zur vollständigen lokalen Entfernung siehe [Deinstallation](README.md#uninstallation). Das Entfernen lokaler Daten entfernt keine bereits auf der Webseite importierten Beobachtungen. Für Auskünfte zum serverseitigen Zweck, Speicherfristen und Betroffenenrechten wende dich an den Betreiber der [Empfänger-Webseite](https://azeroth-forever.net/); diese technische Beschreibung legt keine ungeprüften serverseitigen Speicherfristen fest.

## English

The uploader is an optional desktop utility that submits opaque AFD export blocks prepared by ForeverBar (game observations such as quests, items, NPCs, flights and travel observations). It searches conventional local WoW paths, Windows installation hints and running game processes to find the game; manual selection is available. It reads the dedicated transport tables in ForeverBar's SavedVariables, without executing Lua or decoding AFD blocks.

On a fresh installation automatic uploads are off. When the user explicitly enables them, the program sends the unchanged blocks over HTTPS to `https://azeroth-forever.net/api/foreverbar/v1/upload` to contribute to the shared game database. The application does not send complete SavedVariables files, local paths, login credentials, separate account or character name fields, or local batch IDs. The addon defines the contents of the opaque export blocks. The receiving server necessarily receives network connection information such as the IP address. There is no dedicated advertising, telemetry or crash reporting. In the future installed ClickOnce build, Windows checks the configured HTTPS deployment server for application updates before startup. These requests involve technical connection information (such as the IP address) and application file requests, independent of consent to game-data uploads; no AFD blocks or game data are sent by this check. The portable build does not automatically check for application updates.

Settings, queued/rejected export blocks, content hashes and confirmed import statistics are stored locally under `%LOCALAPPDATA%\ForeverBarUploader`. A confirmed block is removed from the local queue after the matching response; its receipt remains. For compatible addon versions, a dedicated local confirmation file containing only acknowledged batch IDs may be updated. The addon, not the uploader, removes the unchanged fully confirmed collection at the next complete game restart. The uploader never rewrites SavedVariables. Optional Windows startup creates a per-user registry entry; disabling it removes that entry.

Users may disable automatic upload at any time. This stops further uploads; data already accepted by the server cannot be recalled by this setting. The queue is kept locally and is processed only if upload is enabled again. See [uninstallation](README.md#uninstallation) for local removal. Removal of local data does not delete already imported observations from the website. Consult the current privacy notice and contact information of the [receiving website](https://azeroth-forever.net/) for its server-side processing, retention and data-subject rights.
