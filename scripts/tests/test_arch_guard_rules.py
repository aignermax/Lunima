"""Each local architecture guard must block its violation and pass clean code (slices, tokens, paths, size)."""
import pathlib
import re
import sys
import unittest

sys.path.append(str(pathlib.Path(__file__).resolve().parent))

from arch_test_support import ROOT, GuardCase  # noqa: E402
from arch_guards import (guard_design_tokens, guard_namespace_ownership, guard_source_size,  # noqa: E402
                         guard_tmp_paths, guard_vertical_slice)
from arch_guards.common import SHIPPING_ROOTS  # noqa: E402


class VerticalSliceTests(GuardCase):
    guard = guard_vertical_slice

    def test_conventions_are_read_from_the_authoritative_test(self):
        folders, namespaces, allowed = guard_vertical_slice.conventions(self.repo)
        self.assertEqual({"Analysis", "Export", "ComponentRegistry", "NativeGds", "LayoutPlan", "AgentBridge"}, set(folders))
        self.assertIn("Connect-A-Pic-Core/Analysis/", folders["Analysis"])
        self.assertIn("CAP_Core.Export", namespaces["Export"])
        self.assertIn("Connect-A-Pic-Core/Export/NativeGds/", folders["NativeGds"])
        self.assertEqual(["Analysis", "Export", "NativeGds"], allowed["AgentBridge"])
        self.assertEqual(["Export", "LayoutPlan"], allowed["NativeGds"])
        self.assertEqual(["Export"], allowed["LayoutPlan"])
        self.assertIn("Connect-A-Pic-Core/Export/LayoutPlan/", folders["LayoutPlan"])

    def test_a_nested_feature_folder_is_checked_under_the_nested_feature_only(self):
        folders, _, _ = guard_vertical_slice.conventions(self.repo)
        owners = guard_vertical_slice.owning_features
        self.assertEqual(["NativeGds"], owners("Connect-A-Pic-Core/Export/NativeGds/Builder.cs", folders))
        self.assertEqual(["Export"], owners("Connect-A-Pic-Core/Export/NazcaCoordinateMapper.cs", folders))
        self.assertClean("Connect-A-Pic-Core/Export/NativeGds/Builder.cs",
                         "using CAP_Core.Export;\nusing CAP_Core.Export.NativeGds.Gdsii;\nclass Builder { }\n")

    def test_blocks_a_reach_into_the_nested_feature_from_its_parent(self):
        found = self.assertBlocked("Connect-A-Pic-Core/Export/NazcaExporter.cs",
                                   "using CAP_Core.Export.NativeGds;\nclass NazcaExporter { }\n")
        self.assertIn("'Export'", found[0].message)

    def test_blocks_a_sibling_feature_reach_in(self):
        found = self.assertBlocked("Connect-A-Pic-Core/Analysis/Sweep.cs",
                                   "using CAP_Core.Export.Netlist;\nnamespace CAP_Core.Analysis;\nclass Sweep { }\n")
        self.assertIn("'Analysis'", found[0].message)

    def test_passes_shared_kernel_and_declared_dependencies(self):
        self.assertClean("Connect-A-Pic-Core/Analysis/Sweep.cs",
                         "using CAP_Core.Components.Core;\nusing CAP_Core.Analysis.OnaAnalysis;\nclass Sweep { }\n")
        self.assertClean("CAP.Avalonia/Services/AgentBridge/Tools/ExportTool.cs",
                         "using CAP_Core.Export;\nclass ExportTool { }\n")
        self.assertClean("CAP.Avalonia/Services/AgentBridge/Registration/Runner.cs",
                         "using CAP_Core.Export.Processes;\nclass Runner { }\n")

    def test_keeps_the_tests_exemption_cases(self):
        check = guard_vertical_slice.is_sibling_import
        self.assertTrue(check("CAP.Avalonia/Services/AgentBridge/Registration/Registrar.cs",
                              "Export = CAP_Core.Export.GdsExportService", ["CAP_Core.Export"]))
        self.assertFalse(check("UnitTests/AgentBridge/Fixture.cs",
                               "Factory = CAP_Core.Export.ProcessLaunchFactory", ["CAP_Core.Export"]))
        self.assertTrue(check("UnitTests/AgentBridge/Fixture.cs", "CAP_Core.Export.ProcessesExtra",
                              ["CAP_Core.Export"]))


class DesignTokenTests(GuardCase):
    guard = guard_design_tokens

    def test_blocks_hex_colors_and_tiny_fonts_in_views(self):
        self.assertBlocked("CAP.Avalonia/Views/Panels/NewPanel.axaml",
                           '<Border Background="#FF2200">\n  <TextBlock FontSize="9" />\n</Border>\n', count=2)

    def test_passes_tokens_and_the_styles_folder(self):
        self.assertClean("CAP.Avalonia/Views/Panels/NewPanel.axaml",
                         '<Border Background="{DynamicResource Brush.Accent}">\n'
                         '  <TextBlock Classes="caption" FontSize="12" />\n</Border>\n')
        self.assertClean("CAP.Avalonia/Styles/Colors.axaml", '<Color x:Key="Accent">#FF2200</Color>\n'
                                                             '<SolidColorBrush Color="#FF2200" />\n')

    def test_patterns_match_the_authoritative_test(self):
        text = (ROOT / "UnitTests/Architecture/DesignTokenGuardTests.cs").read_text(encoding="utf-8-sig")
        literals = [s.replace('\\"', '"').replace("\\\\", "\\")
                    for s in re.findall(r'new\("((?:[^"\\]|\\.)*)", RegexOptions', text)]
        self.assertEqual([guard_design_tokens._HEX.pattern, guard_design_tokens._SMALL_FONT.pattern], literals)


class TmpPathTests(GuardCase):
    guard = guard_tmp_paths

    def test_blocks_literal_tmp_writes_in_tests(self):
        self.assertBlocked("UnitTests/Export/ScratchTests.cs", 'File.WriteAllText("/tmp/out.json", json);\n')

    def test_passes_portable_paths_and_reads(self):
        self.assertClean("UnitTests/Export/ScratchTests.cs",
                         'File.WriteAllText(Path.Combine(Path.GetTempPath(), "out.json"), json);\n'
                         'File.Exists("/tmp/does_not_exist.py").ShouldBeFalse();\n')

    def test_pattern_matches_the_authoritative_test(self):
        text = (ROOT / "UnitTests/Architecture/HardcodedTempPathTests.cs").read_text(encoding="utf-8-sig")
        literal = re.search(r'LiteralTmpWrite = new\(\s*@"((?:[^"]|"")*)"', text).group(1).replace('""', '"')
        self.assertEqual(guard_tmp_paths._LITERAL_TMP_WRITE.pattern, literal)


class SourceSizeTests(GuardCase):
    guard = guard_source_size

    def test_blocks_more_than_999_lines(self):
        self.assertBlocked("CAP.Avalonia/Services/Huge.cs", "// line\n" * 1000)

    def test_passes_the_ceiling_and_non_source_files(self):
        self.assertClean("CAP.Avalonia/Services/Big.cs", "// line\n" * 999)
        self.assertClean("CAP-DataAccess/PDKs/data.json", "1\n" * 5000)

class CopiedConstantDriftTests(unittest.TestCase):
    """The few rule constants that live in C# code, not data, must match their source."""

    def read(self, relative):
        return (ROOT / relative).read_text(encoding="utf-8-sig")

    def test_shipping_roots_match_the_process_launch_test(self):
        text = self.read("UnitTests/Architecture/CrossPlatformProcessLaunchTests.cs")
        block = re.search(r"ProductionRoots\s*=\s*\{(.*?)\};", text, re.S).group(1)
        expected = sorted(root + "/" for root in re.findall(r'"([^"]+)"', block))
        self.assertEqual(expected, sorted(SHIPPING_ROOTS))

    def test_presentation_roots_match_the_inventory_sections(self):
        text = self.read("Tools/Lunima.ArchitectureAnalyzers/RepositoryPresentationNamespaces.cs")
        sections = sorted(name + "/" for name in re.findall(r"^\s*// (CAP\.\w+)\s*$", text, re.M))
        self.assertEqual(sections, sorted(guard_namespace_ownership._PRESENTATION_ROOTS))

    def test_vertical_slice_exemptions_match_the_test(self):
        text = self.read("UnitTests/Architecture/VerticalSliceConventionTests.cs")
        for literal in ("CAP.Avalonia/Services/AgentBridge/", "CAP.Avalonia/ViewModels/Settings/AgentBridge/",
                        "UnitTests/AgentBridge/", "CAP.Avalonia/Services/AgentBridge/Registration/") \
                + guard_vertical_slice._PROCESS_IMPORTS:
            self.assertIn('"%s"' % literal, text)
        self.assertEqual(2, text.count('import == "CAP_Core.Export.Process'))



if __name__ == "__main__":
    unittest.main()
