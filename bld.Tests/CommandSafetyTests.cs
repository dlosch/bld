using bld.Infrastructure;
using bld.Commands;
using System.CommandLine;
using System.Reflection;

namespace bld.Tests;

/// <summary>
/// Tests to validate that beta commands have proper dry-run/safe behavior.
/// All commands that modify files should require explicit --apply or --delete flags.
///
/// Note: These tests use reflection to verify that commands have the required options.
/// While reflection-based tests are more tightly coupled to implementation, they ensure
/// that the safety mechanisms (--apply, --delete flags) exist and are properly configured.
/// This is important for publishing quality assurance.
/// </summary>
public class CommandSafetyTests {

    #region TFM Command Safety

    /// <summary>
    /// Validates that TfmCommand has an --apply option to prevent accidental file modifications.
    /// </summary>
    [Fact]
    public void TfmCommand_HasApplyOption() {
        var console = new TestConsole();
        var command = new TfmCommand(console);

        var applyOptionField = typeof(TfmCommand).GetField("_applyOption",
            BindingFlags.NonPublic | BindingFlags.Instance);

        Assert.NotNull(applyOptionField);
        var applyOption = applyOptionField.GetValue(command);
        Assert.NotNull(applyOption);
    }

    [Fact]
    public void TfmCommand_ApplyDefaultIsFalse() {
        var console = new TestConsole();
        var command = new TfmCommand(console);

        var applyOptionField = typeof(TfmCommand).GetField("_applyOption",
            BindingFlags.NonPublic | BindingFlags.Instance);

        Assert.NotNull(applyOptionField);
        var applyOption = applyOptionField.GetValue(command);
        Assert.NotNull(applyOption);

        // Check that the default is false (dry-run mode)
        var defaultFactoryProperty = applyOption.GetType().GetProperty("DefaultValueFactory");
        var defaultFactory = defaultFactoryProperty?.GetValue(applyOption) as Func<object?, bool>;
        if (defaultFactory != null) {
            var defaultValue = defaultFactory(null);
            Assert.False(defaultValue);
        }
    }

    #endregion

    #region CPM Command Safety

    [Fact]
    public void CpmCommand_HasApplyOption() {
        var console = new TestConsole();
        var command = new CpmCommand(console);

        var applyOptionField = typeof(CpmCommand).GetField("_applyOption",
            BindingFlags.NonPublic | BindingFlags.Instance);

        Assert.NotNull(applyOptionField);
        var applyOption = applyOptionField.GetValue(command);
        Assert.NotNull(applyOption);
    }

    [Fact]
    public void CpmCommand_HasOverwriteOption() {
        var console = new TestConsole();
        var command = new CpmCommand(console);

        var overwriteOptionField = typeof(CpmCommand).GetField("_overwriteOption",
            BindingFlags.NonPublic | BindingFlags.Instance);

        Assert.NotNull(overwriteOptionField);
        var overwriteOption = overwriteOptionField.GetValue(command);
        Assert.NotNull(overwriteOption);
    }

    #endregion

    #region Outdated Command Safety

    [Fact]
    public void OutdatedCommand_HasApplyOption() {
        var console = new TestConsole();
        var command = new OutdatedCommand(console);

        var applyOptionField = typeof(OutdatedCommand).GetField("_applyOption",
            BindingFlags.NonPublic | BindingFlags.Instance);

        Assert.NotNull(applyOptionField);
        var applyOption = applyOptionField.GetValue(command);
        Assert.NotNull(applyOption);
    }

    [Fact]
    public void OutdatedCommand_UndoIsASubcommandThatNeedsYesOrATerminalAndTakesNoApply() {
        var command = new OutdatedCommand(new TestConsole());
        var undo = Assert.IsType<OutdatedUndoCommand>(Assert.Single(command.Subcommands));

        // "undo" after outdated is the subcommand, not the root argument.
        var parsed = new System.CommandLine.RootCommand { command }.Parse("outdated undo --run 2 -p \"MassTransit*\" --yes");
        Assert.Empty(parsed.Errors);
        Assert.Same(undo, parsed.CommandResult.Command);
        Assert.DoesNotContain(undo.Options, o => o.Name == "--apply");
        Assert.Contains(undo.Options, o => o.Name == "--yes");

        var bad = new System.CommandLine.RootCommand { command }.Parse("outdated undo --run 0");
        Assert.NotEmpty(bad.Errors);
    }

    /// <summary>
    /// Regression: every command took --markdown, and clean, cpm and `outdated undo` silently ignored it.
    /// An option a command offers has to do something there.
    /// </summary>
    [Fact]
    public void Markdown_IsOfferedOnlyByTheCommandsThatEmitTables() {
        var console = new TestConsole();
        var outdated = new OutdatedCommand(console);
        var commands = new System.CommandLine.Command[] {
            new CleanCommand(console), new StatsCommand(console), new NugetCommand(console), new ContainerizeCommand(console),
            new CpmCommand(console), outdated, outdated.Subcommands.Single(), new TfmCommand(console), new BuildPropsCommand(console),
        };

        var withMarkdown = commands.Where(c => c.Options.Any(o => o.Name == "--markdown")).Select(c => c.Name).Order().ToList();

        Assert.Equal(["build-props", "containerize", "nuget", "outdated", "stats", "tfm"], withMarkdown);
    }

    #endregion

    #region Clean Command Safety

    [Fact]
    public void CleanCommand_HasDeleteOption() {
        var console = new TestConsole();
        var command = new CleanCommand(console);

        var deleteOptionField = typeof(CleanCommand).GetField("_deleteOption",
            BindingFlags.NonPublic | BindingFlags.Instance);

        Assert.NotNull(deleteOptionField);
        var deleteOption = deleteOptionField.GetValue(command);
        Assert.NotNull(deleteOption);
    }

    [Fact]
    public void CleanCommand_HasForceOption() {
        var console = new TestConsole();
        var command = new CleanCommand(console);

        var forceOptionField = typeof(CleanCommand).GetField("_forceOption",
            BindingFlags.NonPublic | BindingFlags.Instance);

        Assert.NotNull(forceOptionField);
        var forceOption = forceOptionField.GetValue(command);
        Assert.NotNull(forceOption);
    }

    [Fact]
    public async Task CleanCommand_ForceWithoutExplicitRoot_FailsFast() {
        var console = new TestConsole();
        var command = new CleanCommand(console);

        var exitCode = await command.Parse(["--force"]).InvokeAsync();

        Assert.Equal(1, exitCode);
    }

    [Fact]
    public async Task StatsCommand_ZeroConcurrency_FailsValidation() {
        // --concurrency 0 would otherwise make Parallel.ForEachAsync throw; it must be rejected.
        var console = new TestConsole();
        var command = new StatsCommand(console);

        var exitCode = await command.Parse(["--concurrency", "0"]).InvokeAsync();

        Assert.NotEqual(0, exitCode);
    }

    #endregion

    #region Stats Command Safety (Read-Only)

    [Fact]
    public void StatsCommand_HasNoDeleteOption() {
        // Stats command should be read-only
        var console = new TestConsole();
        var command = new StatsCommand(console);

        var deleteOptionField = typeof(StatsCommand).GetField("_deleteOption",
            BindingFlags.NonPublic | BindingFlags.Instance);

        // StatsCommand should NOT have a delete option
        Assert.Null(deleteOptionField);
    }

    #endregion

    #region NuGet Command Safety (Read-Only)

    [Fact]
    public void NugetCommand_HasNoApplyOption() {
        // NuGet command (analysis only) should be read-only
        var console = new TestConsole();
        var command = new NugetCommand(console);

        var applyOptionField = typeof(NugetCommand).GetField("_applyOption",
            BindingFlags.NonPublic | BindingFlags.Instance);

        // NugetCommand should NOT have an apply option since it's read-only
        Assert.Null(applyOptionField);
    }

    #endregion

    #region Containerize Command Safety

    [Fact]
    public void ContainerizeCommand_MigrateIsDryRunByDefault() {
        // --migrate writes project files, so it needs the same --apply gate as the other commands.
        var console = new TestConsole();
        var command = new ContainerizeCommand(console);

        var applyOptionField = typeof(ContainerizeCommand).GetField("_applyOption",
            BindingFlags.NonPublic | BindingFlags.Instance);

        Assert.NotNull(applyOptionField);
        var applyOption = Assert.IsType<Option<bool>>(applyOptionField.GetValue(command));
        Assert.NotNull(applyOption.DefaultValueFactory);
        Assert.False(applyOption.DefaultValueFactory(null!));
    }

    private static Option<bool> ContainerizeOption(ContainerizeCommand command, string field) =>
        (Option<bool>)typeof(ContainerizeCommand).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(command)!;

    /// <summary>B2.1: -p collided with outdated's --package, so --projects keeps the long name only.</summary>
    [Fact]
    public void ContainerizeCommand_ProjectsHasNoDashPAlias() {
        var command = new ContainerizeCommand(new TestConsole());
        var projects = ContainerizeOption(command, "_projectsOption");
        var root = new System.CommandLine.RootCommand { command };

        Assert.True(root.Parse("containerize --projects").GetValue(projects));
        // -p is no longer bound to anything on this command.
        Assert.NotEmpty(root.Parse("containerize -p").Errors);
    }

    /// <summary>B2.2: --force was renamed to --allow-unsupported, kept as an alias on the same option.</summary>
    [Fact]
    public void ContainerizeCommand_AllowUnsupportedKeepsForceAsAlias() {
        var command = new ContainerizeCommand(new TestConsole());
        var option = ContainerizeOption(command, "_forceOption");
        var root = new System.CommandLine.RootCommand { command };

        Assert.Equal("--allow-unsupported", option.Name);
        Assert.True(root.Parse("containerize --migrate --allow-unsupported").GetValue(option));
        Assert.True(root.Parse("containerize --migrate --force").GetValue(option));
    }

    /// <summary>B2.4: --concurrency was never read here, so it is no longer offered.</summary>
    [Fact]
    public void ContainerizeCommand_DoesNotOfferConcurrency() {
        var command = new ContainerizeCommand(new TestConsole());
        Assert.DoesNotContain(command.Options, o => o.Name == "--concurrency");
    }

    /// <summary>B2.5: --markdown with --interactive is rejected, not silently downgraded to text.</summary>
    [Fact]
    public async Task ContainerizeCommand_MarkdownWithInteractive_IsRejected() {
        var command = new ContainerizeCommand(new TestConsole());
        var exitCode = await command.Parse(["--validate", "--markdown", "--interactive"]).InvokeAsync();
        Assert.Equal(1, exitCode);
    }

    /// <summary>B2.7: a write-flag without its mode only warns; it does not fail the run.</summary>
    [Fact]
    public async Task ContainerizeCommand_RunAsRootWithoutMigrate_WarnsButSucceeds() {
        var root = Path.Combine(Path.GetTempPath(), $"bld-containerize-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try {
            var command = new ContainerizeCommand(new TestConsole());
            var exitCode = await command.Parse(["--run-as-root", "--root", root]).InvokeAsync();
            Assert.Equal(0, exitCode);
        }
        finally {
            Directory.Delete(root, true);
        }
    }

    /// <summary>
    /// With a solution as the root, --migrate --apply writes the solution's projects only. The project next
    /// to a Dockerfile is found without it being listed anywhere, so one outside the solution was in reach.
    /// </summary>
    [Fact]
    public async Task ContainerizeCommand_MigrateASolution_LeavesProjectsOutsideItAlone() {
        const string project = "<Project Sdk=\"Microsoft.NET.Sdk.Web\">\n  <PropertyGroup>\n    <TargetFramework>net10.0</TargetFramework>\n  </PropertyGroup>\n</Project>\n";
        var root = Path.Combine(Path.GetTempPath(), $"bld-containerize-{Guid.NewGuid():N}");
        try {
            foreach (var name in new[] { "App", "Other" }) {
                Directory.CreateDirectory(Path.Combine(root, name));
                await File.WriteAllTextAsync(Path.Combine(root, name, $"{name}.csproj"), project);
                await File.WriteAllTextAsync(Path.Combine(root, name, "Dockerfile"), $"FROM mcr.microsoft.com/dotnet/aspnet:10.0\nUSER app\nENTRYPOINT [\"dotnet\", \"{name}.dll\"]\n");
            }
            var solution = Path.Combine(root, "App.slnx");
            await File.WriteAllTextAsync(solution, "<Solution>\n  <Project Path=\"App/App.csproj\" />\n</Solution>\n");

            var exitCode = await new ContainerizeCommand(new TestConsole()).Parse(["--migrate", "--apply", solution]).InvokeAsync();

            Assert.Equal(0, exitCode);
            Assert.Contains("EnableSdkContainerSupport", await File.ReadAllTextAsync(Path.Combine(root, "App", "App.csproj")));
            Assert.Equal(project, await File.ReadAllTextAsync(Path.Combine(root, "Other", "Other.csproj")));
        }
        finally {
            Directory.Delete(root, true);
        }
    }

    #endregion
}
