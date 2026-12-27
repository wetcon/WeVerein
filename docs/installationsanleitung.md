# Installationsanleitungen für WeVerein

## Meta
- **Stand:** 2026-12-27
- **Bezug:** `installer/`, `installer-windows-service/`, `scripts/New-InstallerPackage.ps1`, `scripts/New-WindowsServiceSetup.ps1`, `.github/workflows/release.yml`, `code/backend/WeVerein.Api/Program.cs`, `code/backend/WeVerein.Api/Dockerfile`, `code/frontend/Dockerfile`, `code/frontend/docker-entrypoint.sh`

> **Geltungsbereich:** Übersicht der beiden Installationsvarianten von WeVerein. Die Variante Docker wird in [Installationsanleitung Docker](installationsanleitung-docker.md), die Variante Windows-Dienst in [Installationsanleitung Windows-Dienst](installationsanleitung-windows-dienst.md) beschrieben. Der laufende Betrieb steht im [Betriebshandbuch](betriebshandbuch.md), die Sicherheitsprüfung in [Sicherheit und Datenschutz](sicherheit-und-datenschutz.md).

## Varianten im Überblick
WeVerein kann als Docker-Installation oder als Windows-Dienst auf einem Windows-Rechner betrieben werden. Beide Varianten verwenden denselben Anwendungscode, dasselbe SQLite-Datenmodell und dieselben fachlichen Funktionen. Sie unterscheiden sich nur in der Bereitstellung, der Konfiguration und der Aktualisierung.

| Merkmal | Docker-Installation | Windows-Dienst |
|---|---|---|
| Paket | `WeVerein-Installer-<Version>-Offline.zip` | `WeVerein-Setup-<Version>.exe` |
| Bedienung | PowerShell-Installer `Install-WeVerein.ps1` | Inno-Setup-Assistent mit Eintrag unter „Apps & Features“ |
| Voraussetzung | Docker Desktop mit Compose | Windows x64, administrative Rechte, keine Runtime-Installation |
| Architektur | Webserver-Container (TLS, WebUI) und API-Container | Ein Prozess mit Kestrel für WebUI, API und TLS |
| Konfiguration | `.env` und Compose-Dateien | `<Datenordner>\config\weverein.json` |
| TLS-Zertifikat | PFX-Datei mit Kennwort für den Webserver-Container | Import in den Windows-Zertifikatsspeicher |
| Firewall | Docker-Portfreigabe | Eingehende Windows-Firewallregeln für HTTP und optional HTTPS im privaten Profil |
| Dienstkonto | Container-Benutzer | Virtuelles Dienstkonto `NT SERVICE\WeVerein` |
| Deinstallation | `Install-WeVerein.ps1 -Uninstall` | „Apps & Features“ |

Die Docker-Installation bleibt unverändert bestehen. Ein Wechsel von Docker auf den Windows-Dienst ist nicht automatisiert; der dokumentierte manuelle Weg mit frischer Installation und eingespielter Datenbank-Sicherung steht in der [Installationsanleitung Windows-Dienst](installationsanleitung-windows-dienst.md).

## Anleitungen
- [Installationsanleitung Docker](installationsanleitung-docker.md) — Aufbau, Paket, Installation, manuelle Compose-Bereitstellung, Konfiguration und Fehlerbehebung der Docker-Variante.
- [Installationsanleitung Windows-Dienst](installationsanleitung-windows-dienst.md) — Aufbau, Setup-Paket, Installation, Konfiguration, Firewall, Zertifikatswechsel, Upgrade, Rücknahme, Deinstallation und Umstieg von Docker.

## Gemeinsame Betriebsthemen
- [TLS-Zertifikat über IONOS und acme.sh](tls-zertifikat-ionos-acme-sh.md) — öffentliches Let's-Encrypt-Zertifikat per DNS-01 ausstellen und erneuern.
- [Betriebshandbuch](betriebshandbuch.md) — Überwachung, Updates, Sicherung, Wiederherstellung und Verhalten bei Ausfällen.
- [Sicherheit und Datenschutz](sicherheit-und-datenschutz.md) — Authentifizierung, Berechtigungen, Geheimnisse, Transport und Aufbewahrung.
- [Entwicklung](entwicklung.md) — lokale Entwicklungsumgebung und Tests.
