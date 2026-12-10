"""Each local architecture guard must block its violation and pass clean code."""
import pathlib
import re
import sys
import unittest

SCRIPTS = pathlib.Path(__file__).resolve().parents[1]
ROOT = SCRIPTS.parent
sys.path.append(str(SCRIPTS))

from arch_guards import (guard_design_tokens, guard_layer_imports, guard_namespace_ownership,  # noqa: E402
                         guard_process_launch, guard_service_locator, guard_source_size,
                         guard_tmp_paths, guard_vertical_slice, run_guards)
from arch_guards.common import SHIPPING_ROOTS, SourceFile  # noqa: E402

def source(path, text):
    return SourceFile(path, text.encode("utf-8"))


class GuardCase(unittest.TestCase):
    guard = None

    @classmethod
    def setUpClass(cls):
        cls.repo = run_guards.Repo(ROOT)

    def findings(self, path, text):
        found = self.guard.check(source(path, text), self.repo)
        for finding in found:
            self.assertEqual(self.guard.NAME, finding.guard)
            self.assertTrue(finding.authority)
        return found

    def assertBlocked(self, path, text, count=1):
        found = self.findings(path, text)
        self.assertEqual(count, len(found), found)
        return found

    def assertClean(self, path, text):
        self.assertEqual([], self.findings(path, text))


class NamespaceOwnershipTests(GuardCase):
    guard = guard_namespace_ownership

    def test_blocks_a_namespace_without_an_owner(self):
        found = self.assertBlocked("Connect-A-Pic-Core/BrandNewArea/Widget.cs",
                                   "namespace CAP_Core.BrandNewArea;\n\npublic sealed class Widget { }\n")
        self.assertIn("RepositoryModelNamespaces.cs", found[0].message)
        self.assertIn("LUN002", found[0].authority)

    def test_points_presentation_files_at_the_presentation_inventory(self):
        found = self.assertBlocked("CAP.Avalonia/ViewModels/Brand/NewViewModel.cs",
                                   "namespace CAP.Avalonia.ViewModels.Brand\n{\n    public class NewViewModel { }\n}\n")
        self.assertIn("RepositoryPresentationNamespaces.cs", found[0].message)

    def test_passes_owned_namespaces_types_and_nested_types(self):
        self.assertClean("Connect-A-Pic-Core/Analysis/Widget.cs",
                         "namespace CAP_Core.Analysis;\n\npublic class Widget\n{\n    private sealed class Inner { }\n}\n")
        self.assertClean("Connect-A-Pic-Core/Export/CellPlacement.cs",
                         "namespace CAP_Core.Export;\npublic record CellPlacement(double X);\n")

    def test_ignores_tests_and_tooling(self):
        self.assertClean("UnitTests/Brand/WidgetTests.cs", "namespace UnitTests.Brand;\npublic class WidgetTests { }\n")

    def test_resolves_nested_block_namespaces(self):
        self.assertClean("Connect-A-Pic-Core/Analysis/Widget.cs",
                         "namespace CAP_Core\n{\n    namespace Analysis\n    {\n        public class Widget { }\n"
                         "    }\n}\n")
        found = self.assertBlocked("Connect-A-Pic-Core/Brand/Widget.cs",
                                   "namespace CAP_Core\n{\n    namespace Brand\n    {\n        public class Widget { }\n"
                                   "    }\n}\n")
        self.assertIn("'CAP_Core.Brand'", found[0].message)

    def test_namespace_text_inside_strings_is_ignored(self):
        self.assertClean("Connect-A-Pic-Core/Analysis/Widget.cs",
                         "namespace CAP_Core.Analysis;\npublic class Widget\n{\n    const string Code = @\"\n"
                         "namespace Fake;\nclass Ghost { }\n\";\n    const string Raw = \"\"\"\nnamespace Fake2;\n\"\"\";\n}\n")


class LayerImportTests(GuardCase):
    guard = guard_layer_imports
    CORE = "namespace CAP_Core.Analysis;\n\npublic class Widget { }\n"

    def test_blocks_avalonia_in_core(self):
        found = self.assertBlocked("Connect-A-Pic-Core/Analysis/Widget.cs", "using Avalonia.Media;\n" + self.CORE)
        self.assertIn("ui-framework", found[0].message)
        self.assertIn("LUN001", found[0].authority)

    def test_blocks_mvvm_in_data_access_and_contracts(self):
        self.assertBlocked("CAP-DataAccess/Persistence/Thing.cs",
                           "using CommunityToolkit.Mvvm.ComponentModel;\nnamespace CAP_DataAccess.Persistence;\n"
                           "public class Thing { }\n")
        self.assertBlocked("CAP_Contracts/IThing.cs",
                           "global using Avalonia.Controls;\nnamespace CAP_Contracts;\npublic interface IThing { }\n")

    def test_blocks_the_container_outside_composition(self):
        found = self.assertBlocked("CAP.Avalonia/ViewModels/Analysis/SweepViewModel.cs",
                                   "using Microsoft.Extensions.DependencyInjection;\n"
                                   "namespace CAP.Avalonia.ViewModels.Analysis;\npublic class SweepViewModel { }\n")
        self.assertIn("composition roots", found[0].message)

    def test_blocks_lower_layers_importing_presentation(self):
        self.assertBlocked("CAP.Avalonia/Services/Lifetime/Worker.cs",
                           "using CAP.Avalonia.ViewModels;\nnamespace CAP.Avalonia.Services.Lifetime;\n"
                           "public class Worker { }\n")

    def test_passes_allowed_imports(self):
        self.assertClean("Connect-A-Pic-Core/Analysis/Widget.cs",
                         "using System.Linq;\nusing MathNet.Numerics;\nusing CAP_Core.Components.Core;\n" + self.CORE)
        self.assertClean("CAP.Avalonia/DI/WidgetFeatureExtensions.cs",
                         "using Microsoft.Extensions.DependencyInjection;\nnamespace CAP.Avalonia.DI;\n"
                         "public static class WidgetFeatureExtensions { }\n")
        self.assertClean("CAP.Avalonia/ViewModels/Analysis/SweepViewModel.cs",
                         "using Avalonia.Threading;\nusing CommunityToolkit.Mvvm.ComponentModel;\n"
                         "namespace CAP.Avalonia.ViewModels.Analysis;\npublic partial class SweepViewModel { }\n")

    def test_passes_mixed_namespaces_that_hold_an_allowed_type(self):
        # CAP_Core.Export.PythonEnvironmentManager is infrastructure but owns contract types.
        self.assertClean("Connect-A-Pic-Core/Export/Contracts/IEnvironments.cs",
                         "using CAP_Core.Export.PythonEnvironmentManager;\nnamespace CAP_Core.Export.Contracts;\n"
                         "public interface IEnvironments { }\n")

    def test_ignores_commented_imports(self):
        self.assertClean("Connect-A-Pic-Core/Analysis/Widget.cs", "// using Avalonia.Media;\n" + self.CORE)

    def test_member_owned_composition_justifies_the_import(self):
        # RepositoryMemberOwnership makes MainShellView's parameterless constructor composition.
        shell = ("using CAP.Avalonia.DI;\nusing Microsoft.Extensions.DependencyInjection;\n"
                 "namespace CAP.Avalonia.Views.Shell;\npublic partial class %s { }\n")
        self.assertClean("CAP.Avalonia/Views/Shell/MainShellView.axaml.cs", shell % "MainShellView")
        self.assertBlocked("CAP.Avalonia/Views/Shell/OtherView.axaml.cs", shell % "OtherView", count=2)


class ServiceLocatorTests(GuardCase):
    guard = guard_service_locator
    VIEWMODEL = ("namespace CAP.Avalonia.ViewModels.Analysis;\npublic class SweepViewModel\n{\n"
                 "    private object Get() => %s;\n}\n")

    def test_blocks_app_services_in_presentation(self):
        found = self.assertBlocked("CAP.Avalonia/ViewModels/Analysis/SweepViewModel.cs",
                                   self.VIEWMODEL % "App.Services.GetService(typeof(object))")
        self.assertEqual(4, found[0].line)

    def test_passes_composition_roots_and_comments(self):
        self.assertClean("CAP.Browser/Program.cs",
                         "namespace CAP.Browser;\ninternal static class Program\n{\n"
                         "    static object Get() => App.Services;\n}\n")
        self.assertClean("CAP.Avalonia/ViewModels/Analysis/SweepViewModel.cs",
                         "// App.Services is debt\n" + self.VIEWMODEL % "new object()")

    def test_ignores_strings_and_trailing_comments(self):
        self.assertClean("CAP.Avalonia/ViewModels/Analysis/SweepViewModel.cs",
                         self.VIEWMODEL % "\"App.Services is debt\"")
        self.assertClean("CAP.Avalonia/ViewModels/Analysis/SweepViewModel.cs",
                         self.VIEWMODEL % "new object() // not App.Services")


class ProcessLaunchTests(GuardCase):
    guard = guard_process_launch
    LAUNCH = "class L\n{\n    void Run() { var info = new ProcessStartInfo(\"tool\"); }\n}\n"

    def test_allowlist_is_read_from_the_authoritative_test(self):
        allowed = guard_process_launch.allowed_files(self.repo)
        self.assertIn("connect-a-pic-core/export/processlaunchfactory.cs", allowed)
        self.assertIn("cap.avalonia/services/platformshelllauncher.cs", allowed)

    def test_blocks_direct_process_start_info(self):
        self.assertBlocked("CAP.Avalonia/Services/Exporter.cs", self.LAUNCH)

    def test_blocks_hardcoded_executables_everywhere(self):
        self.assertBlocked("CAP.Avalonia/Services/PlatformShellLauncher.cs",
                           'class L { void Open() { Process.Start("explorer.exe"); } }\n')

    def test_passes_sanctioned_launchers_variables_and_comments(self):
        self.assertClean("CAP.Avalonia/Services/PlatformShellLauncher.cs", self.LAUNCH)
        self.assertClean("CAP.Avalonia/Services/Exporter.cs",
                         "class L\n{\n    // new ProcessStartInfo is banned\n    /// <see cref=\"Process.Start\"/>\n"
                         "    void Run(System.Diagnostics.ProcessStartInfo psi) => Process.Start(psi);\n}\n")
        self.assertClean("UnitTests/Export/LaunchTests.cs", self.LAUNCH)


class VerticalSliceTests(GuardCase):
    guard = guard_vertical_slice

    def test_conventions_are_read_from_the_authoritative_test(self):
        folders, namespaces, allowed = guard_vertical_slice.conventions(self.repo)
        self.assertEqual({"Analysis", "Export", "ComponentRegistry", "AgentBridge"}, set(folders))
        self.assertIn("Connect-A-Pic-Core/Analysis/", folders["Analysis"])
        self.assertIn("CAP_Core.Export", namespaces["Export"])
        self.assertEqual(["Analysis", "Export"], allowed["AgentBridge"])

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
