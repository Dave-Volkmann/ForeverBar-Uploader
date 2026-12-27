# ForeverBar Uploader

Eigenständiges Visual-Studio-Projekt (C#, .NET 10, Windows Forms). Benötigt Visual Studio mit .NET-Desktopentwicklung und dem .NET 10 SDK (Visual Studio 2026 oder kompatibel).

**Status:** Entwicklungsstand 1.1.0. Der erste reale Upload wurde erfolgreich bestätigt. Es gibt noch keinen veröffentlichten Installer; SignPath Foundation wird für Codesignierung vorbereitet.

[MIT-Lizenz](LICENSE) · [Datenschutz / Privacy](PRIVACY.md) · [Code signing policy](CODE_SIGNING.md)

## Start

1. ForeverBar-Uploader.sln öffnen.
2. ForeverBar.Uploader als Startprojekt auswählen und mit F5 starten.
3. Der WoW-Installationsordner wird beim Start automatisch gesucht, sofern kein gültiger gespeicherter Pfad vorhanden ist. Bei mehreren passenden Installationen wird eine Auswahl angeboten. Über **Automatisch suchen** bzw. **Auswählen…** kann der Pfad erneut ermittelt oder manuell gesetzt werden.
4. Die freiwillige Datensammlung im ForeverBar-Addon einschalten; im Uploader den automatischen Datenupload separat erlauben.
5. Nach einem normalen Logout oder /reload schreibt das Addon den Export auf die Festplatte. Der Uploader prüft alle 30 Sekunden, auch minimiert im Infobereich.

Die Website muss die API v1 unter https://azeroth-forever.net/api/foreverbar/v1/upload bereitstellen und die bestehende Importberechtigung für die vorgesehenen Benutzer besitzen. Der Uploader sendet nur einen bereits erstellten AFD-Code je POST (AFD2, bei fehlender Client-Kompression AFD1). Er dekodiert weder AFD noch Lua und überträgt weder vollständige SavedVariables noch WoW-Konto-/Charakternamen. Keine Änderungen am Spielclient oder an SavedVariables durch den Uploader; nur die unten beschriebene lokale Addon-Bestätigungsdatei kann aktualisiert werden.

## Ordnererkennung

Die Suche prüft laufende WoW-Prozesse, Windows-Installationseinträge sowie typische Verzeichnisse auf lokalen Laufwerken. Ein installiertes ForeverBar-Addon (Manifest oder gesicherte Einstellungen) hat Vorrang vor einem generischen WoW-Client. Findet die schnelle Suche kein ForeverBar, durchsucht die Anwendung lokale Laufwerke begrenzt (maximal 8000 Ordner und fünf Ebenen); Systemordner und Verzeichnisverknüpfungen werden übersprungen. Es werden nur Pfade und Vorhandensein benötigter Dateien geprüft, keine Spiel- oder Charakterdaten übertragen. Ein gültiger gespeicherter Pfad bleibt beim Start unverändert.

## Zuverlässigkeit

Ausstehende Exportblöcke werden lokal unter %LOCALAPPDATA%/ForeverBarUploader/outbox gespeichert. SHA-256 dient als lokale Inhalts-ID. Erst eine passende serverseitige JSON-Bestätigung entfernt einen ausstehenden Block. Abgelehnte Blöcke bleiben lokal und können später ausdrücklich erneut versucht werden. Netzwerkfehler führen zu erneuten Versuchen. Das Deaktivieren der Automatik pausiert die Übertragung; eine bereits vom Server angenommene Anfrage lässt sich nicht zurückrufen. Die Warteschlange bleibt erhalten und wird bei erneuter Zustimmung wieder verarbeitet. Auto-Start ist freiwillig; in der Entwicklungsumgebung verweist er auf den aktuellen Build-Pfad.

## Importbestätigung

Die Anwendung zeigt für den letzten bestätigten Exportblock die serverseitigen Importzahlen wie beim manuellen Website-Upload an: übermittelte Beobachtungen und tatsächliche neue bzw. ergänzte Einträge. Bereits verarbeitete Exporte werden ausdrücklich gekennzeichnet. Die letzten 100 lokalen Bestätigungen sind im Upload-Verlauf einsehbar; sie enthalten nur Zeit, Duplikatstatus und Zählwerte, keine AFD-Codes. Ältere Bestätigungen bzw. ältere API-Versionen zeigen „Keine Statistik verfügbar“. Für vollständige Statistiken benötigt die Website das Datenbankmodul ab 0.12.189.

## Automatische Bereinigung der Addon-Sammlung

Mit ForeverBar 1.6.9 (inklusive Bereinigungsfunktion) und dem Uploader 1.1.0 werden bestätigte Sammlungen beim nächsten vollständigen WoW-Start automatisch bereinigt. Der Uploader liest dazu ausschließlich zusätzliche lokale Batch-IDs und die unveränderten AFD-Blöcke. Sobald alle Blöcke eines Build-/Sprach-Exports durch eine passende Serverbestätigung abgesichert sind, schreibt er eine kleine lokale Bestätigung in die vom Addon bereitgestellte Datei `Interface/AddOns/ForeverBar/ForeverBarUploadReceipts.lua`. Dabei werden niemals SavedVariables oder Collector-Rohdaten von außen geändert. Das Addon entfernt nur eine exakt unveränderte gespeicherte Sammlung; bei inzwischen neu hinzugekommenen/geänderten Beobachtungen, fehlender Bestätigung oder Fehlern bleibt sie vollständig erhalten und der nächste Export wird erneut geprüft. Bei älteren Addon-Versionen bleibt der Upload funktionsfähig, ohne automatische Bereinigung. Die Bestätigung enthält ausschließlich lokale zufällige IDs, keine AFD-Daten, Accountnamen oder Zugangsdaten.

## Tests

`dotnet build ForeverBar-Uploader.sln` und `dotnet run --project ForeverBar.Uploader.Core.Tests`.
Die Tests nutzen simulierte HTTP-Antworten, niemals die Live-Datenbank. Die Ordnererkennung wird zusätzlich mit künstlichen Verzeichnisstrukturen geprüft. Die echte Windows-Oberfläche und die Ordnererkennung auf dem Spieler-PC sollten vor Veröffentlichung getestet werden.

## Verteilung

Noch kein veröffentlichter Installer und keine automatische Aktualisierung. GitHub Actions baut und testet einen **unsignierten Windows-x64-Entwicklungskandidaten** (benötigt .NET 10 Desktop Runtime x64). Er ist unter den Artefakten des jeweiligen Workflow-Laufs verfügbar. Ein Artefakt ist noch kein öffentliches GitHub-Release.

### Release vorbereiten

1. Version in `Directory.Build.props` und den passenden Abschnitt in `CHANGELOG.md` aktualisieren (über einen Pull Request nach `main`).
2. In [GitHub Actions](https://github.com/Dave-Volkmann/ForeverBar-Uploader/actions) **Release-Entwurf vorbereiten → Run workflow → main** starten. Der bestehende Windows-Build, die Tests und die Paketprüfung werden erneut ausgeführt.
3. Unter [Releases](https://github.com/Dave-Volkmann/ForeverBar-Uploader/releases) den automatisch angelegten Entwurf mit ZIP, SHA-256 und Versionshinweisen prüfen. Erst **Publish release** macht ihn öffentlich. Die Action erstellt derzeit bewusst nur eine unsignierte Vorabversion. Bestehende Versionen werden nicht überschrieben.

Code-Signing und ClickOnce mit einem festen HTTPS-Veröffentlichungsort sind nach Genehmigung durch SignPath geplant; siehe [SignPath-Vorbereitung](docs/SIGNPATH_SETUP.md). Keine Windows-Sicherheitsmechanismen für Entwicklungskandidaten deaktivieren.

## Deinstallation

1. Automatischen Upload und „Mit Windows starten“ deaktivieren. Über das Symbol im Infobereich **Beenden** wählen.
2. Bei der portablen Version den entpackten Programmordner entfernen. Sobald ein ClickOnce-Installer existiert, die installierte Anwendung über Windows **Einstellungen → Apps → Installierte Apps** deinstallieren.
3. Optional: `%LOCALAPPDATA%/ForeverBarUploader` manuell entfernen, **nur wenn** die lokale Warteschlange (auch noch nicht übertragene Beobachtungen), Einstellungen und Bestätigungen nicht mehr benötigt werden. Dies entfernt keine Daten von der Webseite und löscht nicht das Addon.

## Uninstallation

Disable automatic upload and Windows startup in the application, then select **Beenden** (Exit) from its notification-area menu. Remove the extracted application folder for portable builds, or uninstall a future ClickOnce installation through Windows Settings → Apps → Installed apps. Optionally remove `%LOCALAPPDATA%/ForeverBarUploader` only if you no longer need its local queued data (including unsubmitted blocks), settings and receipts. This does not delete imported website observations or uninstall the addon.

## Lizenz / License

Dieses Repository unterliegt der [MIT-Lizenz](LICENSE). Sie betrifft den Uploader mit seinen eigenen Quelltexten und Assets, nicht die getrennten Repositories des ForeverBar-Addons oder der Webseite. Marken und Drittanbieter-Runtime bleiben ihren jeweiligen Rechteinhabern bzw. Lizenzbedingungen unterstellt.

## Code signing policy

[Code signing policy](CODE_SIGNING.md) — SignPath Foundation is being prepared. No approval or signed release is claimed until actually available. [Privacy / Datenschutz](PRIVACY.md).
