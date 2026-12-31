#!/usr/bin/env python3
"""
Generate CHANGELOG.md from merged PR bodies.

Reads PR JSON from stdin and the existing CHANGELOG.md (if any),
generates the complete new CHANGELOG.md with the new version's entries
prepended.

Usage: python3 generate-changelog.py <version> [changelog-file] [source-commit]
"""

import json
import re
import sys
from datetime import datetime, timezone
from pathlib import Path


HEADER = """# Änderungsprotokoll

Alle wesentlichen Änderungen an WeVerein, neueste Einträge zuerst.
Diese Datei wird aus den PR-Zusammenfassungen auf `main` erzeugt und darf
nicht von Hand bearbeitet werden.

"""


MARKER_PATTERN = re.compile(
    r'^(?:[-*]\s*)?(feat|fix)\s*:\s*(.+)$',
    re.IGNORECASE,
)


def strip_html_comments(text: str) -> str:
    """Entfernt HTML-Kommentare, damit nur echte PR-Einträge gelesen werden."""
    return re.sub(r'<!--.*?-->', '', text or '', flags=re.DOTALL)


def clean_description(description: str) -> str:
    """Bereinigt unsichtbare Zeichen und hängende PR-Nummern aus einer Beschreibung."""
    description = re.sub(r'[\u200b-\u200f\u2060\ufeff]', '', description)
    description = re.sub(r'\s*[-–]\s*#\d+\s*$', '', description)
    return description.strip()


def parse_pr_body(body: str) -> list[tuple[str, str]]:
    """Liest Marker-Zeilen aus einem PR-Text, mit oder ohne Überschrift und Aufzählungszeichen."""
    entries: list[tuple[str, str]] = []
    seen: set[tuple[str, str]] = set()
    in_code_block = False
    for raw_line in strip_html_comments(body).splitlines():
        line = raw_line.strip()
        if line.startswith('```'):
            in_code_block = not in_code_block
            continue
        if in_code_block or not line:
            continue
        match = MARKER_PATTERN.match(line)
        if not match:
            continue
        marker = match.group(1).lower()
        description = clean_description(match.group(2))
        key = (marker, description.casefold())
        if description and key not in seen:
            seen.add(key)
            entries.append((marker, description))
    return entries


def marker_to_group(marker: str) -> str:
    """Ordnet die Marker feat und fix ihrer Gruppe im Änderungsprotokoll zu."""
    mapping = {
        'feat': 'Neue Funktionen',
        'fix': 'Fehlerbehebungen',
    }
    return mapping.get(marker, 'Sonstiges')


def generate_version_section(version: str, entries: list[tuple[str, str]], source_commit: str | None = None) -> str:
    """Generate the changelog section for a version."""
    today = datetime.now(timezone.utc).strftime('%d.%m.%Y')
    lines = [f'## {version} – {today}', '']
    if source_commit:
        lines.extend([f'<!-- changelog-source: {source_commit} -->', ''])

    groups = [
        'Neue Funktionen',
        'Fehlerbehebungen',
    ]

    grouped = {g: [] for g in groups}
    for marker, desc in entries:
        group = marker_to_group(marker)
        grouped[group].append(desc)

    for group_name in groups:
        group_entries = grouped[group_name]
        if group_entries:
            lines.append(f'### {group_name}')
            lines.append('')
            for desc in group_entries:
                lines.append(f'- {desc}')
            lines.append('')

    return '\n'.join(lines).rstrip('\n') + '\n'


def remove_version_section(sections: str, version: str) -> str:
    """Entfernt eine bereits erzeugte Sektion derselben Version für wiederholte Workflow-Läufe."""
    pattern = re.compile(
        rf'^##\s+{re.escape(version)}(?:\s*[–-][^\n]*)?\r?\n.*?(?=^##\s|\Z)',
        re.MULTILINE | re.DOTALL,
    )
    return pattern.sub('', sections, count=1).lstrip()


def main():
    if len(sys.argv) < 2:
        print('Usage: generate-changelog.py <version> [changelog-file]', file=sys.stderr)
        sys.exit(1)

    version = sys.argv[1]
    changelog_path = sys.argv[2] if len(sys.argv) > 2 else 'CHANGELOG.md'

    # Read PR data from stdin
    raw = sys.stdin.read().strip()
    if not raw:
        print('Keine PR-Daten erhalten', file=sys.stderr)
        sys.exit(1)

    try:
        prs = json.loads(raw)
    except json.JSONDecodeError:
        print('Ungültige JSON-Eingabe', file=sys.stderr)
        sys.exit(1)

    if not isinstance(prs, list):
        prs = [prs]

    all_entries = []
    for pr in prs:
        if not isinstance(pr, dict):
            continue
        body = pr.get('body') or ''
        entries = parse_pr_body(body)
        all_entries.extend(entries)

    if not all_entries:
        print('::warning::Keine Einträge in den PR-Zusammenfassungen gefunden – erzeuge leeren Abschnitt', file=sys.stderr)

    # Generate new version section
    source_commit = sys.argv[3] if len(sys.argv) > 3 else None
    if source_commit and not re.fullmatch(r'[0-9a-f]{40}', source_commit):
        print('Ungültiger Quell-Commit', file=sys.stderr)
        sys.exit(1)
    new_section = generate_version_section(version, all_entries, source_commit)

    # Read existing CHANGELOG
    existing = Path(changelog_path)
    if existing.exists():
        content = existing.read_text(encoding='utf-8')
        # Header bis vor die erste Abschnittsüberschrift erhalten
        match = re.search(r'^##\s+', content, re.MULTILINE)
        if match:
            header = content[:match.start()]
            rest = content[match.start():]
        else:
            header = content
            rest = ''
    else:
        header = HEADER
        rest = ''

    # Combine: header + new version + existing versions
    rest = remove_version_section(rest, version)
    result = header.rstrip() + '\n\n' + new_section + '\n' + rest.lstrip()

    # Write
    Path(changelog_path).write_text(result, encoding='utf-8')
    print(f'CHANGELOG.md aktualisiert mit Version {version}', file=sys.stderr)


if __name__ == '__main__':
    main()
