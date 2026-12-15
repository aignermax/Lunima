"""Preview error JSON retains user-code frames without requiring a CAD package."""
import contextlib
import importlib.util
import io
import json
from pathlib import Path
import sys
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch


def load(name):
    path = Path(__file__).resolve().parents[1] / (name + '.py')
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


class PreviewErrorLocationTests(unittest.TestCase):
    def test_nazca_runtime_traceback_preserves_raw_file_line(self):
        renderer = load('render_component_preview')
        filename = 'lunima_rawcode_0123456789abcdef0123456789abcdef.py'

        def render(_):
            exec(compile('x = 1\nraise ValueError("bad pin")', filename, 'exec'), {})

        output = io.StringIO()
        with patch.object(renderer, '_parse_args'), patch.object(renderer, '_do_render', render):
            with contextlib.redirect_stdout(output), self.assertRaises(SystemExit):
                renderer.main()
        result = json.loads(output.getvalue())
        self.assertFalse(result['success'])
        self.assertIn(f'File "{filename}", line 2', result['error'])
        self.assertIn('ValueError: bad pin', result['error'])

    def test_gdsfactory_syntax_and_runtime_errors_preserve_user_line(self):
        renderer = load('render_gdsfactory_preview')
        for code in ('x = 1\nraise ValueError("bad pin")', 'x = 1\ndef broken(:'):
            with self.subTest(code=code), tempfile.TemporaryDirectory() as root:
                path = Path(root) / 'user.py'
                path.write_text(code, encoding='utf-8')
                output = io.StringIO()
                with patch.object(sys, 'argv', ['preview', str(path)]), patch.dict(sys.modules, {'gdsfactory': SimpleNamespace()}):
                    with contextlib.redirect_stdout(output), self.assertRaises(SystemExit):
                        renderer.main()
                result = json.loads(output.getvalue())
                self.assertFalse(result['success'])
                self.assertIn('File "<override>", line 2', result['error'])


if __name__ == '__main__':
    unittest.main()
