#!/usr/bin/env python3
"""
Generate CHANGELOG.md from merged PR bodies.

Reads PR JSON from stdin and the existing CHANGELOG.md (if any),
generates the complete new CHANGELOG.md with the new version's entries
prepended.

Usage: python3 generate-changelog.py <version> [changelog-file]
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


def parse_pr_body(body: str) -> list[tuple[str, str]]:
    """Parse a PR body and return list of (marker, description) tuples."""
    entries = []
    match = re.search(
        r'##\s*(Zusammenfassung|Summary)\s*\n(.*?)(?=\n##\s|\Z)',
        body,
        re.DOTALL | re.IGNORECASE,
    )
    if not match:
        return entries

    section = match.group(2)
    for line in section.split('\n'):
        line = line.strip()
        m = re.match(
            r'-\s*(feat|fix|perf|refactor|docs|test|ci|build|chore)\s*:\s*(.+)',
            line,
            re.IGNORECASE,
        )
        if m:
            entries.append((m.group(1).lower(), m.group(2).strip()))

    return entries


def marker_to_group(marker: str) -> str:
    """Map a marker to a changelog group name."""
    mapping = {
        'feat': 'Neue Funktionen',
        'fix': 'Fehlerbehebungen',
        'perf': 'Leistung',
        'refactor': 'Umbauten',
        'docs': 'Dokumentation',
        'test': 'Tests',
        'ci': 'Wartung',
        'build': 'Wartung',
        'chore': 'Wartung',
    }
    return mapping.get(marker, 'Sonstiges')


def generate_version_section(version: str, entries: list[tuple[str, str]]) -> str:
    """Generate the changelog section for a version."""
    today = datetime.now(timezone.utc).strftime('%d.%m.%Y')
    lines = [f'## {version} – {today}', '']

    groups = [
        'Neue Funktionen',
        'Fehlerbehebungen',
        'Leistung',
        'Umbauten',
        'Dokumentation',
        'Tests',
        'Wartung',
        'Sonstiges',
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
        body = pr.get('body', '')
        entries = parse_pr_body(body)
        all_entries.extend(entries)

    if not all_entries:
        print('::warning::Keine Einträge in den PR-Zusammenfassungen gefunden – erzeuge leeren Abschnitt', file=sys.stderr)

    # Generate new version section
    new_section = generate_version_section(version, all_entries)

    # Read existing CHANGELOG
    existing = Path(changelog_path)
    if existing.exists():
        content = existing.read_text(encoding='utf-8')
        # Find the first real version header (## v...)
        match = re.search(r'^##\s+v', content, re.MULTILINE)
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
    result = header.rstrip() + '\n\n' + new_section + '\n' + rest.lstrip()

    # Write
    existing.write_text(result, encoding='utf-8')
    print(f'CHANGELOG.md aktualisiert mit Version {version}', file=sys.stderr)


if __name__ == '__main__':
    main()
