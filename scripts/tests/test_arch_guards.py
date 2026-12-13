"""Each local architecture guard must block its violation and pass clean code (ownership, layers, launches)."""
import pathlib
import sys
import unittest

sys.path.append(str(pathlib.Path(__file__).resolve().parent))

from arch_test_support import GuardCase  # noqa: E402
from arch_guards import (guard_layer_imports, guard_namespace_ownership, guard_process_launch,  # noqa: E402
                         guard_service_locator)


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


if __name__ == "__main__":
    unittest.main()
