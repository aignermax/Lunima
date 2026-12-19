"""The translated landing pages come from one template and one text file per language: every
language has every text, the committed pages are what the generator produces, and a release
version bump reaches every page."""
import contextlib
import importlib.util
import io
import json
import pathlib
import re
import shutil
import sys
import tempfile
import unittest


SCRIPT = pathlib.Path(__file__).resolve().parents[1] / "web" / "build_landing.py"
spec = importlib.util.spec_from_file_location("build_landing", SCRIPT)
build_landing = importlib.util.module_from_spec(spec)
sys.modules["build_landing"] = build_landing
spec.loader.exec_module(build_landing)

ROOT = build_landing.ROOT


def copy_sources(target: pathlib.Path) -> None:
    """A throwaway repository holding the generator's sources and the committed pages."""
    shutil.copytree(build_landing.i18n_dir(ROOT), build_landing.i18n_dir(target))
    for language in build_landing.LANGUAGES:
        page = build_landing.page_path(target, language)
        page.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(build_landing.page_path(ROOT, language), page)


def run_quietly(argv, root) -> int:
    with contextlib.redirect_stdout(io.StringIO()), contextlib.redirect_stderr(io.StringIO()):
        return build_landing.main(argv, root)


class LandingTextsTests(unittest.TestCase):
    def setUp(self):
        self.sources = build_landing.load_sources(ROOT)

    def test_every_language_has_every_text(self):
        self.assertEqual([], build_landing.validate(self.sources))

    def test_committed_pages_are_what_the_generator_produces(self):
        stale = build_landing.stale_pages(self.sources, ROOT)
        self.assertEqual([], stale, "run: python3 scripts/web/build_landing.py")

    def test_a_missing_key_is_reported(self):
        texts = {code: dict(values) for code, values in self.sources.texts.items()}
        del texts["ja"]["hero.title"]
        problems = build_landing.validate(build_landing.Sources(self.sources.template, texts, self.sources.version))
        self.assertIn("landing.ja.json: missing key 'hero.title'", problems)

    def test_an_unknown_template_key_and_a_straight_quote_are_reported(self):
        texts = {code: dict(values) for code, values in self.sources.texts.items()}
        texts["de"]["hero.lede"] = 'Ein "Zitat"'
        sources = build_landing.Sources(self.sources.template + "{{hero.missing}}", texts, self.sources.version)
        problems = build_landing.validate(sources)
        self.assertIn("template: '{{hero.missing}}' has no text", problems)
        self.assertTrue(any("landing.de.json: 'hero.lede' contains a straight double quote" in p for p in problems))

    def test_a_text_file_saved_with_a_byte_order_mark_still_loads(self):
        with tempfile.TemporaryDirectory() as temp:
            root = pathlib.Path(temp)
            copy_sources(root)
            source = build_landing.i18n_dir(root) / "landing.de.json"
            source.write_bytes(b"\xef\xbb\xbf" + source.read_bytes())
            self.assertEqual(0, run_quietly(["--check"], root))

    def test_check_fails_on_a_hand_edited_page(self):
        with tempfile.TemporaryDirectory() as temp:
            root = pathlib.Path(temp)
            copy_sources(root)
            self.assertEqual(0, run_quietly(["--check"], root))
            page = build_landing.page_path(root, build_landing.LANGUAGES[1])
            page.write_text(page.read_text(encoding="utf-8").replace("Lunima", "Lumina", 1), encoding="utf-8")
            self.assertEqual(1, run_quietly(["--check"], root))


class LandingPagesTests(unittest.TestCase):
    def setUp(self):
        self.sources = build_landing.load_sources(ROOT)

    def test_each_page_declares_its_language_and_all_alternates(self):
        for language in build_landing.LANGUAGES:
            page = build_landing.render(self.sources, language)
            self.assertIn(f'<html lang="{language.code}">', page)
            for other in build_landing.LANGUAGES:
                self.assertIn(f'hreflang="{other.code}" href="{build_landing._url(other)}"', page)
            self.assertIn('hreflang="x-default" href="https://lunima.org/"', page)
            self.assertIn(f"<title>{self.sources.texts[language.code]['meta.title']}</title>", page)
            self.assertEqual(1, page.count('aria-current="page"'), language.code)

    def test_translated_pages_load_shared_assets_from_the_site_root(self):
        for language in build_landing.LANGUAGES[1:]:
            page = build_landing.render(self.sources, language)
            local = re.findall(r'(?:src|href)="(?!https?:|#|\.\./|\./|mailto:)([^"]+)"', page)
            self.assertEqual([], local, f"{language.code}: paths that only resolve at the root")

    def test_every_page_keeps_the_license_and_attribution(self):
        for language in build_landing.LANGUAGES:
            page = build_landing.render(self.sources, language)
            self.assertIn("https://github.com/Akhetonics/Connect-A-PIC", page, language.code)
            self.assertIn("MIT", page, language.code)

    def test_only_the_english_page_offers_the_language_hint(self):
        for language in build_landing.LANGUAGES:
            page = build_landing.render(self.sources, language)
            self.assertEqual(language == build_landing.DEFAULT, 'id="lang-hints"' in page, language.code)

    def test_a_version_bump_reaches_every_page(self):
        old = self.sources.version
        with tempfile.TemporaryDirectory() as temp:
            root = pathlib.Path(temp)
            copy_sources(root)
            self.assertEqual(0, run_quietly(["--version", "99.1.2"], root))
            self.assertEqual("99.1.2", json.loads((build_landing.i18n_dir(root) / "site.json").read_text())["version"])
            for language in build_landing.LANGUAGES:
                page = build_landing.page_path(root, language).read_text(encoding="utf-8")
                self.assertNotIn(old, page, language.code)
                self.assertIn("Lunima-Setup-99.1.2.msi", page, language.code)
            self.assertEqual(0, run_quietly(["--check"], root))

    def test_an_invalid_version_is_refused(self):
        with self.assertRaises(ValueError):
            build_landing.set_version("1.2", pathlib.Path("unused"))


if __name__ == "__main__":
    unittest.main()
