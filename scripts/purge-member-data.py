#!/usr/bin/env python3
"""Entfernt personenbezogene Mitglieds- und Vereinsdaten aus einer WeVerein-SQLite-Datenbank.

Gelöscht werden Mitglieder mit allen abhängigen Daten (Beitragsforderungen, Bankverbindungen,
Mandate, Anträge, Einladungen, Portalkonten), sämtliche Logs, Termine, Sitzungen mit Tagesordnung
und Beschlüssen, Chats, Foren, Aufgaben, Dateien, Kontakte, Kurse und Abstimmungsstimmen.
Erhalten bleiben Organisation, Administratoren und Rollen, Gruppen, Beitragsmodelle, Beitragsgruppen,
Beitragsläufe, Ehrungen, Vorlagen, Statistikvorlagen, Finanzdaten und alle übrigen Einstellungen.

Ohne Zusatzoption wird nur eine Vorschau mit Anzahlen ausgegeben. Mit --ausfuehren wird vorher
eine Sicherungskopie neben der Datenbank angelegt und die Bereinigung in einer einzigen Transaktion
ausgeführt. Schlägt ein Schritt fehl oder bleiben Fremdschlüsselverletzungen zurück, wird alles verworfen.

Beispiele:
  python purge-member-data.py C:\\Daten\\weverein.db
  python purge-member-data.py C:\\Daten\\weverein.db --ausfuehren --vacuum
"""

import argparse
import datetime
import pathlib
import sqlite3
import sys

PURGE_STEPS = [
    # Logs und flüchtige Daten
    ("EmailLogs", None),
    ("NotificationLogs", None),
    ("AuditEntries", None),
    ("OperationAuditEntries", None),
    ("LoginEntries", None),
    ("MemberLoginEntries", None),
    ("DataQualityIssues", None),
    ("RecycleBinEntries", None),
    ("PasswordResetTokens", None),
    ("AutomatedEmailDispatches", None),
    ("PollVotes", None),
    # Termine und Sitzungen
    ("PushDeliveries", None),
    ("PushDevices", None),
    ("EventNotices", None),
    ("EventInvitationRecipients", None),
    ("EventInvitations", None),
    ("EventParticipations", None),
    ("MeetingAttachments", None),
    ("Resolutions", None),
    ("MeetingAgendaItems", None),
    ("Meetings", None),
    ("Events", None),
    # Chats und Foren
    ("ChatMessages", None),
    ("ChatMemberships", None),
    ("ChatRooms", None),
    ("ForumPosts", None),
    ("ForumThreads", None),
    # Aufgaben, Dateien, Kontakte
    ("TaskComments", None),
    ("OrganizationTasks", None),
    ("FileShares", None),
    ("FileEntries", None),
    ("FileFolders", None),
    ("Contacts", None),
    # Kurse
    ("CourseAttendances", None),
    ("CourseWaitlistEntries", None),
    ("CoursePaymentEvents", None),
    ("CourseEnrollments", None),
    ("CourseLeaderAssignments", None),
    ("CourseSessions", None),
    ("Courses", None),
    ("Participants", None),
    ("CoursePaymentRuns", None),
    # Beitragsforderungen und Zahlungsdaten der Mitglieder (Beitragsmodelle und Beitragsläufe bleiben)
    ("ContributionClaimEvents", None),
    ("ContributionRunPreNotifications", None),
    ("ContributionClaims", None),
    ("ContributionGroupAssignments", None),
    ("ContributionPayerAssignments", None),
    ("DirectDebitMandateDocuments", None),
    ("DirectDebitMandates", None),
    ("MemberBankAccounts", None),
    ("PaymentFiles", None),
    ("ExternalPayers", None),
    # Anträge, Einladungen und Importe
    ("AdmissionRequests", None),
    ("DfbNetImportIdentities", None),
    ("DfbNetImportSources", None),
    ("DfbNetImportDrafts", None),
    ("MemberImportIdentities", None),
    ("MemberInvitationBatchItems", None),
    ("MemberInvitationBatches", None),
    ("MemberRequestAttachments", None),
    ("MemberRequests", None),
    # Mitglieder selbst; Gruppen-Zuordnungen von Administratoren bleiben erhalten
    ("MemberAccounts", None),
    ("PortalPreferences", None),
    ("MemberHonors", None),
    ("Memberships", None),
    ("GroupAssignments", "MemberId IS NOT NULL"),
    ("CustomFieldValues", "EntityType = 'Member'"),
    ("Members", None),
]

KEEP_CHECK = [
    "Organizations",
    "AspNetUsers",
    "OrganizationRoles",
    "Groups",
    "FeePlans",
    "ContributionGroups",
    "ContributionRuns",
    "Honors",
    "EmailTemplates",
    "EmailCampaigns",
    "AutomatedEmailRules",
    "CustomFieldDefinitions",
    "Locations",
    "AdmissionForms",
    "FinancialTransactions",
]


def table_exists(conn, table):
    """Prüft, ob die Tabelle in dieser Datenbankversion vorhanden ist, damit fehlende Tabellen übersprungen werden."""
    row = conn.execute("SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = ?", (table,)).fetchone()
    return row is not None


def where_sql(where):
    """Liefert die WHERE-Klausel als Text oder einen leeren Text, wenn alle Zeilen betroffen sind."""
    return f" WHERE {where}" if where else ""


def count_rows(conn, table, where):
    """Zählt die Zeilen, die für die Tabelle gelöscht würden, ohne etwas zu verändern."""
    return conn.execute(f'SELECT COUNT(*) FROM "{table}"{where_sql(where)}').fetchone()[0]


def count_kept(conn):
    """Liefert die Zeilenanzahl der erhaltenen Tabellen zur Kontrolle vor und nach der Bereinigung."""
    result = {}
    for table in KEEP_CHECK:
        if table_exists(conn, table):
            result[table] = count_rows(conn, table, None)
    return result


def print_kept(title, counts):
    """Gibt die Zeilenanzahlen der erhaltenen Tabellen aus."""
    print(title)
    for table, count in counts.items():
        print(f"  {table:<28} {count}")


def preview(conn):
    """Gibt für jeden Bereinigungsschritt die Anzahl der direkt zu löschenden Zeilen aus."""
    total = 0
    for table, where in PURGE_STEPS:
        if not table_exists(conn, table):
            print(f"  {table:<34} (Tabelle nicht vorhanden, wird übersprungen)")
            continue
        count = count_rows(conn, table, where)
        total += count
        print(f"  {table:<34} {count}")
    print(f"Direkt zu löschende Zeilen insgesamt: {total}")
    print("Zusätzlich entfernt die Datenbank abhängige Zeilen mit ON DELETE CASCADE automatisch.")


def create_backup(conn, db_path):
    """Legt vor der Bereinigung eine vollständige Sicherungskopie der Datenbank neben der Originaldatei an."""
    stamp = datetime.datetime.now().strftime("%Y%m%d-%H%M%S")
    target = db_path.with_name(f"{db_path.stem}.vor-bereinigung-{stamp}{db_path.suffix}")
    if target.exists():
        raise FileExistsError(f"Sicherungsdatei existiert bereits: {target}")
    destination = sqlite3.connect(target)
    try:
        conn.backup(destination)
    finally:
        destination.close()
    return target


def purge(conn):
    """Führt alle Löschschritte in einer Transaktion aus und committet nur, wenn die Fremdschlüssel konsistent sind."""
    conn.execute("BEGIN IMMEDIATE")
    try:
        for table, where in PURGE_STEPS:
            if not table_exists(conn, table):
                print(f"  {table:<34} übersprungen (nicht vorhanden)")
                continue
            deleted = conn.execute(f'DELETE FROM "{table}"{where_sql(where)}').rowcount
            print(f"  {table:<34} {deleted} gelöscht")
        violations = conn.execute("PRAGMA foreign_key_check").fetchall()
        if violations:
            raise RuntimeError(f"{len(violations)} Fremdschlüsselverletzungen gefunden, alle Änderungen werden verworfen.")
        conn.execute("COMMIT")
    except Exception:
        conn.execute("ROLLBACK")
        raise


def main(argv=None):
    """Liest die Argumente, zeigt die Vorschau oder führt die Bereinigung mit Sicherung aus und gibt den Exit-Code zurück."""
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")

    parser = argparse.ArgumentParser(description="Entfernt Mitglieds- und Vereinsdaten aus einer WeVerein-Datenbank.")
    parser.add_argument("database", type=pathlib.Path, help="Pfad zur SQLite-Datenbank (z. B. weverein.db)")
    parser.add_argument("--ausfuehren", action="store_true", help="Bereinigung tatsächlich ausführen (ohne Option nur Vorschau)")
    parser.add_argument("--vacuum", action="store_true", help="Nach der Bereinigung VACUUM ausführen, um die Datei zu verkleinern")
    args = parser.parse_args(argv)

    db_path = args.database.resolve()
    if not db_path.is_file():
        print(f"Datenbank nicht gefunden: {db_path}", file=sys.stderr)
        return 1

    conn = sqlite3.connect(db_path, isolation_level=None, timeout=30)
    conn.execute("PRAGMA foreign_keys = ON")
    try:
        print(f"Datenbank: {db_path}")
        if not args.ausfuehren:
            print("Vorschau, es wird nichts verändert:")
            preview(conn)
            print_kept("Erhaltene Tabellen (Anzahl heute):", count_kept(conn))
            print("Zum Ausführen --ausfuehren angeben. Vorher die WeVerein-API stoppen.")
            return 0

        kept_before = count_kept(conn)
        backup = create_backup(conn, db_path)
        print(f"Sicherung angelegt: {backup}")

        print("Bereinigung:")
        purge(conn)

        if args.vacuum:
            conn.execute("VACUUM")
            print("VACUUM abgeschlossen.")

        kept_after = count_kept(conn)
        print_kept("Erhaltene Tabellen (vorher -> nachher):", {
            table: f"{kept_before.get(table, '-')} -> {kept_after[table]}" for table in kept_after
        })
        print("Bereinigung abgeschlossen.")
        return 0
    except (sqlite3.Error, RuntimeError, FileExistsError) as error:
        print(f"Abbruch, die Datenbank wurde nicht verändert: {error}", file=sys.stderr)
        return 2
    finally:
        conn.close()


if __name__ == "__main__":
    sys.exit(main())
