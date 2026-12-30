"""Prüft die commitbasierte Auswahl und Erzeugung des Änderungsprotokolls."""

import importlib.util
import json
import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch


ROOT = Path(__file__).resolve().parents[2]


def load_script(name: str, filename: str):
    """Lädt ein Skript mit Bindestrich im Dateinamen als Testmodul."""
    spec = importlib.util.spec_from_file_location(name, ROOT / 'scripts' / filename)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


collector = load_script('collect_changelog_prs', 'collect-changelog-prs.py')
generator = load_script('generate_changelog', 'generate-changelog.py')


class ChangelogTests(unittest.TestCase):
    """Prüft Git-Grenzen und GitHub-PR-Zuordnung mit isolierter Historie."""

    def setUp(self):
        """Legt ein isoliertes Git-Repository für jeden Test an."""
        self.temp = tempfile.TemporaryDirectory()
        self.previous_dir = Path.cwd()
        os.chdir(self.temp.name)
        self.git('init', '-q')
        self.git('config', 'user.email', 'tests@example.invalid')
        self.git('config', 'user.name', 'Tests')

    def tearDown(self):
        """Verlässt und entfernt das isolierte Testrepository."""
        os.chdir(self.previous_dir)
        self.temp.cleanup()

    def git(self, *args):
        """Führt einen Git-Befehl im Testrepository aus."""
        return subprocess.run(['git', *args], check=True, text=True, encoding='utf-8',
                              stdout=subprocess.PIPE).stdout.strip()

    def commit(self, path, content, message):
        """Schreibt eine Datei und gibt den daraus entstandenen Commit zurück."""
        Path(path).write_text(content, encoding='utf-8')
        self.git('add', path)
        self.git('commit', '-q', '-m', message)
        return self.git('rev-parse', 'HEAD')

    def collect_with_prs(self, head, prs):
        """Ersetzt nur GitHub-Aufrufe durch vorbereitete API-Antworten."""
        real_run = collector.run

        def run(*args):
            """Liefert zu jedem angefragten Commit die simulierten API-Seiten."""
            if args[0] == 'gh':
                commit = args[-1].split('/commits/')[1].split('/')[0]
                return json.dumps(prs.get(commit, [[]]))
            return real_run(*args)

        with patch.object(collector, 'run', side_effect=run):
            return collector.collect_prs('example/repo', head, Path('CHANGELOG.md'))

    @staticmethod
    def pr(number, commit, body, base='main', merged_at='2026-12-29T12:00:00Z'):
        """Erzeugt die für die Zuordnung benötigten GitHub-PR-Felder."""
        return {'number': number, 'merge_commit_sha': commit, 'body': body,
                'base': {'ref': base}, 'merged_at': merged_at}

    def test_legacy_baseline_excludes_old_prs_even_on_same_day(self):
        """Ältere Abschnitte nutzen ihren Änderungs-Commit statt des Kalendertags."""
        old = self.commit('old', 'old', 'old feature')
        self.commit('CHANGELOG.md', '# Protokoll\n\n## 1.2.38\n', 'version')
        new = self.commit('new', 'new', 'new feature')
        prs = {old: [[self.pr(1, old, 'feat: alt')]],
               new: [[self.pr(2, new, 'feat: neu')]]}
        self.assertEqual([{'body': 'feat: neu'}], self.collect_with_prs(new, prs))

    def test_saved_source_includes_pr_merged_before_version_commit(self):
        """Zwischen Quellstand und Versions-Merge eingegangene PRs bleiben erhalten."""
        source = self.commit('old', 'old', 'source')
        feature = self.commit('feature', 'new', 'feature')
        version = self.commit('CHANGELOG.md', f'# Protokoll\n\n## 1.0.1\n\n<!-- changelog-source: {source} -->\n', 'version')
        prs = {feature: [[self.pr(3, feature, 'feat: dazwischen')]],
               version: [[self.pr(4, version, 'Automatischer Versions-PR')]]}
        self.assertEqual([{'body': 'feat: dazwischen'}, {'body': 'Automatischer Versions-PR'}],
                         self.collect_with_prs(version, prs))

    def test_filters_pages_and_requires_actual_main_merge_commit(self):
        """Ignoriert fremde, offene und mehrfach zugeordnete PRs über alle API-Seiten."""
        self.commit('CHANGELOG.md', '# Protokoll\n\n## 1.0\n', 'version')
        commit = self.commit('feature', 'new', 'feature')
        valid = self.pr(1, commit, 'feat: gültig')
        prs = {commit: [[valid, self.pr(2, commit, 'fremd', base='other')],
                        [valid, self.pr(3, commit, 'offen', merged_at=None),
                         self.pr(4, 'a' * 40, 'anderer Commit')]]}
        self.assertEqual([{'body': 'feat: gültig'}], self.collect_with_prs(commit, prs))

    def test_missing_changelog_includes_all_mainline_prs(self):
        """Ohne bestehendes Protokoll werden auch frühe Hauptlinien-PRs erfasst."""
        first = self.commit('first', 'first', 'first feature')
        second = self.commit('second', 'second', 'second feature')
        prs = {first: [[self.pr(1, first, 'feat: erster')]],
               second: [[self.pr(2, second, 'fix: zweiter')]]}
        self.assertEqual([{'body': 'feat: erster'}, {'body': 'fix: zweiter'}],
                         self.collect_with_prs(second, prs))

    def test_source_in_older_section_is_not_used(self):
        """Eine Quellenmarkierung eines älteren Abschnitts ist keine aktuelle Grenze."""
        old = self.commit('old', 'old', 'old feature')
        baseline = self.commit('CHANGELOG.md', '# Protokoll\n\n## 1.1\n\n- Neu\n\n## 1.0\n\n<!-- changelog-source: ' + old + ' -->\n', 'version')
        self.assertEqual(baseline, collector.find_baseline(Path('CHANGELOG.md'), baseline))

    def test_rejects_unreachable_source(self):
        """Ein nicht auf der Hauptlinie liegender Quellstand bricht die Erzeugung ab."""
        head = self.commit('CHANGELOG.md', '# Protokoll\n\n## 1.0\n\n<!-- changelog-source: ' + 'a' * 40 + ' -->\n', 'version')
        with self.assertRaises(ValueError):
            collector.find_baseline(Path('CHANGELOG.md'), head)

    def test_generator_records_source_and_preserves_previous_sections(self):
        """Der gespeicherte Quellstand bleibt im neuen Abschnitt nachvollziehbar."""
        source = 'a' * 40
        section = generator.generate_version_section('1.0.1', [('feat', 'Neu')], source)
        self.assertIn(f'<!-- changelog-source: {source} -->', section)
        self.assertIn('- Neu', section)
        old = '## 1.0.1 – 01.01.2026\n\n- Alt\n\n## 1.0.0 – 01.01.2026\n'
        self.assertEqual('## 1.0.0 – 01.01.2026\n', generator.remove_version_section(old, '1.0.1'))


if __name__ == '__main__':
    unittest.main()
