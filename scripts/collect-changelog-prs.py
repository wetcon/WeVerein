#!/usr/bin/env python3
"""Sammelt PR-Zusammenfassungen anhand der ausgewerteten Git-Hauptlinie."""

import json
import os
import re
import subprocess
import sys
from pathlib import Path


SOURCE_PATTERN = re.compile(r'<!-- changelog-source: ([0-9a-f]{40}) -->')


def run(*args: str) -> str:
    """Führt einen Befehl aus und meldet Fehler statt unvollständiger Ergebnisse."""
    return subprocess.run(args, check=True, text=True, encoding='utf-8', stdout=subprocess.PIPE).stdout.strip()


def find_baseline(changelog: Path, head: str) -> str | None:
    """Ermittelt den Quell-Commit des letzten Abschnitts oder dessen historischen Änderungs-Commit."""
    if not changelog.exists():
        return None
    content = changelog.read_text(encoding='utf-8')
    sections = re.split(r'^##\s+', content, maxsplit=2, flags=re.MULTILINE)
    match = SOURCE_PATTERN.search(sections[1]) if len(sections) > 1 else None
    if match:
        baseline = match.group(1)
        history = set(run('git', 'rev-list', '--first-parent', head).splitlines())
        if baseline not in history:
            raise ValueError('Der gespeicherte Quell-Commit liegt nicht auf der Hauptlinie.')
        return baseline
    return run('git', 'log', '--first-parent', '-1', '--format=%H', head, '--', str(changelog)) or None


def collect_prs(repo: str, head: str, changelog: Path) -> list[dict]:
    """Liest gemergte PRs zu den Commits seit dem zuletzt ausgewerteten Stand."""
    baseline = find_baseline(changelog, head)
    revision = f'{baseline}..{head}' if baseline else head
    commits = run('git', 'rev-list', '--first-parent', '--reverse', revision).splitlines()
    results = []
    seen = set()
    for commit in commits:
        pages = json.loads(run('gh', 'api', '--paginate', '--slurp',
                               f'repos/{repo}/commits/{commit}/pulls?per_page=100'))
        for pr in (item for page in pages for item in page):
            if (pr.get('merged_at') and pr.get('base', {}).get('ref') == 'main'
                    and pr.get('merge_commit_sha') == commit and pr['number'] not in seen):
                seen.add(pr['number'])
                results.append({'body': pr.get('body') or ''})
    return results


def main() -> None:
    """Gibt die ausgewählten PR-Texte als JSON für den Changelog-Generator aus."""
    if len(sys.argv) != 3:
        raise ValueError('Aufruf: collect-changelog-prs.py <commit> <changelog>')
    print(json.dumps(collect_prs(os.environ['GITHUB_REPOSITORY'], sys.argv[1], Path(sys.argv[2])), ensure_ascii=False))


if __name__ == '__main__':
    main()
