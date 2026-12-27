# ForeverBar Uploader

Eigenständiges Visual-Studio-Projekt (C#, .NET 10, Windows Forms). Benötigt Visual Studio mit .NET-Desktopentwicklung und dem .NET 10 SDK (Visual Studio 2026 oder kompatibel).

**Status:** Entwicklungsstand 1.0.0. Die Anbindung von Addon und Website muss vor einem realen Upload bereitgestellt und getestet werden. Es gibt noch keinen veröffentlichten Installer.

## Start

1. ForeverBar-Uploader.sln öffnen.
2. ForeverBar.Uploader als Startprojekt auswählen und mit F5 starten.
3. WoW Forever-Installationsordner auswählen. Unterstützt direkt den Ordner mit WTF sowie Installationswurzeln mit Spielunterordnern.
4. Die freiwillige Datensammlung im ForeverBar-Addon einschalten; im Uploader den automatischen Datenupload separat erlauben.
5. Nach einem normalen Logout oder /reload schreibt das Addon den Export auf die Festplatte. Der Uploader prüft alle 30 Sekunden, auch minimiert im Infobereich.

Die Website muss die API v1 unter https://azeroth-forever.net/api/foreverbar/v1/upload bereitstellen und die bestehende Importberechtigung für die vorgesehenen Benutzer besitzen. Der Uploader sendet nur einen bereits erstellten AFD-Code je POST (AFD2, bei fehlender Client-Kompression AFD1). Er dekodiert weder AFD noch Lua und überträgt weder vollständige SavedVariables noch WoW-Konto-/Charakternamen. Keine Änderungen an Spiel oder Speicherdateien.

## Zuverlässigkeit

Ausstehende Exportblöcke werden lokal unter %LOCALAPPDATA%/ForeverBarUploader/outbox gespeichert. SHA-256 dient als lokale Inhalts-ID. Erst eine passende serverseitige JSON-Bestätigung entfernt einen ausstehenden Block. Abgelehnte Blöcke bleiben lokal und können später ausdrücklich erneut versucht werden. Netzwerkfehler führen zu erneuten Versuchen. Das Deaktivieren der Automatik pausiert die Übertragung; eine bereits vom Server angenommene Anfrage lässt sich nicht zurückrufen. Die Warteschlange bleibt erhalten und wird bei erneuter Zustimmung wieder verarbeitet. Auto-Start ist freiwillig; in der Entwicklungsumgebung verweist er auf den aktuellen Build-Pfad.

## Tests

`dotnet build ForeverBar-Uploader.sln` und `dotnet run --project ForeverBar.Uploader.Core.Tests`.
Die Tests nutzen simulierte HTTP-Antworten, niemals die Live-Datenbank. Ein echter Import nach /reload ist vor Veröffentlichung auf dem Testsystem zu prüfen.

## Verteilung

Noch kein Installer und keine automatische Aktualisierung. Später über Visual Studio veröffentlichen (z. B. ClickOnce mit HTTPS-Veröffentlichungsort und signierten Artefakten), dabei Updateprüfung vor dem Start konfigurieren. WoW-Addons können eine Website nicht selbst per HTTP abfragen; ihre gesonderte Versionserkennung bleibt bestehen.
