"""Exercise the production apt helper against deterministic runner/feed fixtures."""
import importlib.util
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch


HELPER = Path(__file__).resolve().parents[2] / '.github/actions/setup-test-tools/ubuntu_packages.py'
spec = importlib.util.spec_from_file_location('ubuntu_packages', HELPER)
apt = importlib.util.module_from_spec(spec)
spec.loader.exec_module(apt)


class AptMirrorFallbackTests(unittest.TestCase):
    def setUp(self):
        self.directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.directory.cleanup)
        self.root = Path(self.directory.name)
        (self.root / 'sources.list.d').mkdir()

    def write(self, relative, content):
        path = self.root / relative
        path.write_text(content, encoding='utf-8')
        return path

    def test_runner_mirror_list_is_rewritten_and_other_mirrors_are_preserved(self):
        original = ('http://azure.archive.ubuntu.com/ubuntu\tpriority:1\n'
                    'https://archive.ubuntu.com/ubuntu/\tpriority:2\n'
                    'https://security.ubuntu.com/ubuntu\n')
        mirror = self.write('apt-mirrors.txt', original)
        source = self.write('sources.list', f'deb mirror+file:{mirror} noble main\n')
        with tempfile.TemporaryDirectory() as temporary:
            scope = Path(temporary)
            apt.prepare_sources(self.root, scope)
            apt.fallback(scope)
            copied = next(scope.glob('mirror-*')).read_text()
            self.assertEqual(copied, original.replace('http://azure.archive.ubuntu.com/ubuntu',
                                                     'https://archive.ubuntu.com/ubuntu'))
        self.assertEqual(mirror.read_text(), original)
        self.assertIn(str(mirror), source.read_text())

    def test_other_repository_hosts_and_paths_are_unchanged(self):
        original = ('https://azure.archive.ubuntu.com/ubuntu-other\n'
                    'https://azure.archive.ubuntu.com.example/ubuntu\n'
                    'https://packages.microsoft.com/ubuntu/26.04/prod\n')
        path = self.write('mirror-0.txt', original)
        apt.fallback(self.root)
        self.assertEqual(path.read_text(), original)

    def test_missing_ubuntu_sources_fails_before_apt(self):
        with patch.object(apt.subprocess, 'run') as run:
            with self.assertRaisesRegex(RuntimeError, 'No required Ubuntu'):
                apt.install(['klayout'], self.root)
            run.assert_not_called()

    def test_deb822_inline_signature_and_all_non_uri_fields_are_preserved(self):
        stanza = ('Types: deb\nURIs: https://archive.ubuntu.com/ubuntu\n'
                  'Suites: noble noble-updates\nComponents: main universe\n'
                  'Signed-By:\n -----BEGIN PGP PUBLIC KEY BLOCK-----\n .\n'
                  ' fixture-key\n -----END PGP PUBLIC KEY BLOCK-----\n'
                  'Check-Valid-Until: yes\n')
        with tempfile.TemporaryDirectory() as temporary:
            self.assertEqual(apt.filter_sources(stanza, True, Path(temporary)), stanza + '\n')

    def test_mirror_file_excludes_unrelated_hosts_and_host_lookalikes(self):
        mirror = self.write('apt-mirrors.txt',
                            'https://azure.archive.ubuntu.com/ubuntu\tpriority:1\n'
                            'https://packages.microsoft.com/ubuntu/24.04/prod\n'
                            'https://archive.ubuntu.com.example/ubuntu\n'
                            'https://azure.archive.ubuntu.com/ubuntu-other\n')
        source = f'Types: deb\nURIs: mirror+file:{mirror}\nSuites: noble\nComponents: main\n'
        with tempfile.TemporaryDirectory() as temporary:
            destination = Path(temporary)
            scoped = apt.filter_sources(source, True, destination)
            self.assertNotIn(f'mirror+file:{mirror}', scoped)
            copied = next(destination.glob('mirror-*'))
            self.assertEqual(copied.read_text(), 'https://azure.archive.ubuntu.com/ubuntu\tpriority:1\n')

    def sources(self, deb822):
        ubuntu = 'http://azure.archive.ubuntu.com/ubuntu'
        third_party = 'https://packages.microsoft.com/ubuntu/24.04/prod'
        if deb822:
            self.write('sources.list.d/ubuntu.sources',
                       f'Types: deb\nURIs: {ubuntu}\n {third_party}\nSuites: noble noble-updates\n'
                       'Components: main universe\nSigned-By: /usr/share/keyrings/ubuntu-archive-keyring.gpg\n'
                       'Architectures: amd64\n\nTypes: deb\nURIs: ' + third_party + '\nSuites: noble\n')
        else:
            self.write('sources.list',
                       'deb [arch=amd64 signed-by=/usr/share/keyrings/ubuntu-archive-keyring.gpg] '
                       f'{ubuntu} noble main universe\ndeb {third_party} noble main\n')
        self.write('sources.list.d/microsoft.list', f'deb {third_party} noble main\n')

    def exercise(self, *, deb822=False, failure=None, packages=None):
        self.sources(deb822)
        originals = {p: p.read_bytes() for p in self.root.rglob('*') if p.is_file()}
        calls, scopes = [], []
        packages = packages or ['klayout']

        def run(command, check):
            self.assertTrue(check)
            calls.append(command)
            options = dict(item.split('=', 1) for item in command if '=' in item)
            self.assertEqual(options['Dir::Etc::sourcelist'], '/dev/null')
            self.assertEqual(options['APT::Update::Error-Mode'], 'any')
            self.assertEqual(options['Acquire::Retries'], '2')
            parts = Path(options['Dir::Etc::sourceparts'])
            scopes.append(parts.parent)
            self.assertEqual(Path(options['Dir::State::lists']).parent, parts.parent)
            content = '\n'.join(p.read_text() for p in parts.iterdir())
            if 'packages.microsoft.com' in content:
                raise subprocess.CalledProcessError(100, command, stderr='403 Forbidden')
            self.assertIn('/usr/share/keyrings/ubuntu-archive-keyring.gpg', content)
            self.assertIn('amd64', content)
            self.assertIn('noble', content)
            self.assertIn('universe', content)
            self.assertNotIn('trusted=yes', content)
            is_download = '--download-only' in command
            if 'update' in command or is_download:
                self.assertEqual(command[:2], ['timeout', '--kill-after=15s'])
                self.assertEqual(command[2], '180s' if is_download else '120s')
                if failure == 'update' or (failure == 'download' and is_download):
                    raise subprocess.CalledProcessError(100, command)
                if failure == 'azure' and 'azure.archive' in content:
                    raise subprocess.CalledProcessError(124, command)
            else:
                self.assertEqual(command[0], 'apt-get')
                self.assertIn('--no-download', command)
            if 'install' in command:
                self.assertEqual(command[-len(packages):], packages)
            return subprocess.CompletedProcess(command, 0)

        with patch.object(apt.subprocess, 'run', side_effect=run):
            if failure in ('update', 'download'):
                with self.assertRaises(subprocess.CalledProcessError):
                    apt.install(packages, self.root)
            else:
                apt.install(packages, self.root)
        self.assertEqual(originals, {p: p.read_bytes() for p in originals})
        self.assertTrue(all(not p.exists() for p in scopes))
        return calls

    def test_unrelated_403_does_not_block_either_tool_selection_or_source_format(self):
        for deb822 in (False, True):
            for packages in (['klayout'], ['klayout', 'ngspice']):
                with self.subTest(deb822=deb822, packages=packages):
                    calls = self.exercise(deb822=deb822, packages=packages)
                    self.assertEqual(len(calls), 3)

    def test_legacy_list_and_deb822_mirror_fallback_still_work(self):
        for deb822 in (False, True):
            with self.subTest(deb822=deb822):
                calls = self.exercise(deb822=deb822, failure='azure')
                self.assertEqual(len(calls), 4)
                self.assertIn('--no-download', calls[-1])

    def test_required_source_failure_exhausts_two_attempts_without_installing(self):
        calls = self.exercise(failure='update')
        self.assertEqual(len(calls), 2)
        self.assertTrue(all('update' in call for call in calls))

    def test_required_download_failure_exhausts_two_attempts_without_installing(self):
        calls = self.exercise(failure='download')
        self.assertEqual(len(calls), 4)
        self.assertEqual(sum('--download-only' in call for call in calls), 2)
        self.assertFalse(any('--no-download' in call for call in calls))


if __name__ == '__main__':
    unittest.main()
