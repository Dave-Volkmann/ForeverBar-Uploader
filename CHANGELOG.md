# Changelog / Änderungen

## 1.2.0

### English

- Uploads after /reload remain available. Confirmed observations are removed only after WoW has fully exited and all blocks of the latest authorized snapshot are confirmed; an atomic replacement with a local recovery backup preserves other settings. Requires ForeverBar 1.6.11 or later.
- Display the actual application version in the lower-right corner.
- Prepared a Visual Studio ClickOnce installation profile for Windows x64, with optional application updates checked before startup.
- GitHub Actions creates a clean ClickOnce web deployment and prepares the signed Setup-only release workflow. The production server and signing remain gated until configuration and approval.
- Replaced the planned SignPath integration with Certum/SimplySign: owner-authenticated Windows signing, exact CI-artifact verification and gated web deployment. Actual certificate issuance and acceptance testing are pending.
- Installed Windows startup uses the stable ClickOnce Start menu link instead of a version-specific executable; portable startup remains unchanged.
- Existing upload settings, queue and consent remain in the same local directory. Updated privacy documentation.

### Deutsch

- Uploads nach /reload bleiben möglich. Bestätigte Beobachtungen werden erst nach vollständigem Spielende und bestätigtem Upload aller Teile der neuesten freigegebenen Sammlung entfernt; atomarer Dateiaustausch mit lokaler Sicherung erhält sonstige Einstellungen. Erfordert ForeverBar 1.6.11 oder neuer.
- Tatsächliche Programmversion rechts unten anzeigen.
- Visual-Studio-ClickOnce-Installationsprofil für Windows x64 mit automatischer Prüfung auf optionale Programmupdates vor dem Start vorbereitet.
- GitHub Actions erzeugt ein bereinigtes ClickOnce-Webpaket und bereitet den signierten Release mit nur einer Setup-Datei vor. Produktivserver und Signierung bleiben bis zur Freigabe und Einrichtung gesperrt.
- Geplante SignPath-Integration durch Certum/SimplySign ersetzt: lokale Signierung nach Anmeldung, Vergleich mit dem ursprünglichen CI-Artefakt und abgesichertes Web-Deployment. Zertifikatsausstellung und Praxistest stehen noch aus.
- Windows-Autostart nutzt bei installierten Versionen die feste ClickOnce-Startmenüverknüpfung statt einer versionsabhängigen EXE. Portabler Autostart bleibt unverändert.
- Bestehende Upload-Einstellungen, Warteschlange und Zustimmung verbleiben im selben lokalen Verzeichnis. Datenschutzhinweise aktualisiert.

## 1.1.0

### English

- Dark ForeverBar design with the original logo and matching window, executable and notification-area icons.
- Clear introduction and well-organized upload counters without a vertical scrollbar at the default window size.
- Automatic WoW installation detection at startup, selection of multiple installations and manual folder search.
- Server-confirmed import statistics, including submitted data, database changes and duplicate status.
- Local history of the last 100 confirmed export blocks; existing confirmations are retained.
- Visible numeric status counters and clear upload success feedback.
- Safe automatic addon data cleanup at the next full WoW startup, after all associated export blocks have been acknowledged; no external changes to SavedVariables.
- MIT license, documented privacy and code signing policies, consistent product version and automatically built unsigned Windows release candidate; SignPath integration prepared.
- Privacy notice before initially enabling or re-enabling uploads; existing consent is retained.
- Existing settings, voluntary upload consent and the AFD transport protocol remain unchanged.

### Deutsch

- Dunkles ForeverBar-Design mit Original-Logo, Fenster-, EXE- und Tray-Symbol.
- Verständlicher Einführungstext und übersichtliche Upload-Zähler ohne vertikale Bildlaufleiste bei Standardfenstergröße.
- Automatische WoW-Ordnererkennung beim Start, Auswahl bei mehreren Installationen und manuelle Suche.
- Serverbestätigte Importstatistik mit übermittelten Daten, Datenbankänderungen und Duplikatstatus.
- Lokaler Verlauf der letzten 100 bestätigten Exportblöcke; vorhandene Bestätigungen bleiben erhalten.
- Sichtbare numerische Statuszähler und eindeutiges Erfolgsfeedback.
- Automatische sichere Addon-Datenbereinigung beim nächsten vollständigen WoW-Start nach Bestätigung sämtlicher zugehöriger Exportblöcke; keine externen Änderungen an SavedVariables.
- MIT-Lizenz, dokumentierte Datenschutz- und Codesignaturrichtlinien, einheitliche Produktversion und automatisch erzeugter unsignierter Windows-Release-Kandidat; SignPath-Anbindung vorbereitet.
- Datenschutzinformation vor erstmaliger oder erneuter Aktivierung des Uploads; bestehende Zustimmung bleibt erhalten.
- Bestehende Einstellungen, freiwillige Upload-Freigabe und AFD-Transportprotokoll bleiben unverändert.

## 1.0.0

### English

- Initial standalone Windows application for automatic AFD uploads.

### Deutsch

- Erste eigenständige Windows-Anwendung für automatische AFD-Uploads.
