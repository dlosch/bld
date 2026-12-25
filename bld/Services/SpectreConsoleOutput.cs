using bld.Infrastructure;
using bld.Models;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace bld.Services;

/// <summary>
/// Console output implementation using Spectre.Console
/// </summary>
internal class SpectreConsoleOutput : IConsoleOutput {
    private readonly LogLevel _logLevel;

    public SpectreConsoleOutput(LogLevel logLevel = LogLevel.Warning) {
        _logLevel = logLevel;
    }

    public void WriteLine(string message) {
        AnsiConsole.MarkupLine(Markup.Escape(message));
    }

    public void WriteInfo(string message) {
        if (_logLevel <= LogLevel.Info) {
            AnsiConsole.MarkupLine($"[dim]info:[/] {Markup.Escape(message)}");
        }
    }

    public void WriteOutput(string caption, string? message) {
        // The payload here is verbatim text (markdown tables, generated batch scripts). Spectre wraps
        // at the profile width - 80 columns when redirected - which splits markdown rows and breaks
        // the table. Write the body straight to stdout so it survives redirection unaltered.
        AnsiConsole.MarkupLine(message is { } ? $"{Markup.Escape(caption)}:" : $"{Markup.Escape(caption)}");
        if (message is { }) Console.Out.WriteLine(message);
        Console.Out.WriteLine();
    }

    public void WriteWarning(string message) {
        if (_logLevel <= LogLevel.Warning) {
            AnsiConsole.MarkupLine($"[yellow]warning:[/] {Markup.Escape(message)}");
        }
    }

    public void WriteError(string message, Exception? exception = default) {
        if (_logLevel <= LogLevel.Error) {
            AnsiConsole.MarkupLine($"[red]error:[/] {Markup.Escape(message)}");
            // The caller took the trouble to hand us the exception; surfacing its type and message
            // is usually the only way to tell "missing SDK" from "malformed XML".
            if (exception is { }) {
                AnsiConsole.MarkupLine($"[red]     [/] {Markup.Escape($"{exception.GetType().Name}: {exception.FormatMessage()}")}");
                if (_logLevel <= LogLevel.Debug) AnsiConsole.WriteException(exception);
            }
        }
    }

    public void WriteDebug(string message) {
        if (_logLevel <= LogLevel.Debug) {
            AnsiConsole.MarkupLine($"[dim]debug:[/] {Markup.Escape(message)}");
        }
    }

    public void WriteVerbose(string message) {
        if (_logLevel <= LogLevel.Verbose) {
            AnsiConsole.MarkupLine($"[dim]verbose:[/] {Markup.Escape(message)}");
        }
    }

    public void WriteTable(Table table) {
        AnsiConsole.Write(table);
    }

    /// <summary>Title is markup — callers pass literals like "[bold]x[/]". Never pass user data here.</summary>
    public void WriteRule(string title) {
        AnsiConsole.Write(new Rule(title) { Justification = Justify.Left });
    }

    /// <summary>Title is plain text (callers pass file paths), so it is escaped.</summary>
    public void WriteHeader(string title, string? additionalText = default) {
        AnsiConsole.Write(new Rule(Markup.Escape(title)) { Justification = Justify.Left });
        if (!string.IsNullOrWhiteSpace(additionalText)) {
            AnsiConsole.MarkupLine($"[dim]{Markup.Escape(additionalText)}[/]");
        }
    }

    public bool CanPrompt => !Console.IsInputRedirected && AnsiConsole.Profile.Capabilities.Interactive;

    public bool Confirm(string message, bool defaultValue = false) {
        // In non-interactive contexts (CI, piped/redirected stdin) AnsiConsole.Confirm throws while
        // trying to read input. Fall back to the supplied default so callers (e.g. clean --delete,
        // the batch-file overwrite prompt) skip safely instead of crashing with a stack trace.
        if (!CanPrompt) {
            WriteWarning($"Non-interactive input; assuming '{(defaultValue ? "yes" : "no")}' for prompt: {message}");
            return defaultValue;
        }
        // Callers pass plain text containing paths and package ids; Confirm renders markup.
        return AnsiConsole.Confirm(Markup.Escape(message), defaultValue);
    }

    // Unlike Confirm these have no sensible fallback answer, so they refuse instead of letting
    // Spectre throw somewhere inside its input loop. Callers are expected to check CanPrompt first.
    public T Prompt<T>(SelectionPrompt<T> prompt) where T : notnull {
        if (!CanPrompt) throw new InvalidOperationException("Interactive prompt requires a terminal");
        return AnsiConsole.Prompt(prompt);
    }

    public string Ask(string message, string defaultValue) {
        if (!CanPrompt) throw new InvalidOperationException("Interactive prompt requires a terminal");
        var prompt = new TextPrompt<string>(Markup.Escape(message)).DefaultValue(defaultValue).AllowEmpty();
        // The default is rendered as markup, unescaped: a value with brackets ("[1.0]") would be read as a style tag.
        prompt.Converter = Markup.Escape;
        return AnsiConsole.Prompt(prompt).Trim();
    }

    public List<T> MultiPrompt<T>(MultiSelectionPrompt<T> prompt) where T : notnull {
        if (!CanPrompt) throw new InvalidOperationException("Interactive prompt requires a terminal");
        return AnsiConsole.Prompt(prompt);
    }

    public PickerOutcome RunPicker(PickerModel model, string title) {
        if (!CanPrompt) throw new InvalidOperationException("Interactive prompt requires a terminal");

        var state = new PickerState(model);
        // The whole terminal height, less the lines the header and the overflow hints take. The
        // earlier cap of 30 rows left half of a tall terminal empty.
        var pageSize = PackagePickerRenderer.PageSize(state.Mode, title, AnsiConsole.Profile.Height, AnsiConsole.Profile.Width);

        RunKeyLoop(
            () => PackagePickerRenderer.Render(state, title, pageSize),
            () => state.Done,
            key => state.Handle(key is null ? PickerKey.Cancel : PackagePickerRenderer.MapKey(key.Value)));

        return state.Result();
    }

    public CleanPickerOutcome RunCleanPicker(CleanPickerModel model, string title) {
        if (!CanPrompt) throw new InvalidOperationException("Interactive prompt requires a terminal");

        int PageSize() => CleanPickerRenderer.PageSize(title, AnsiConsole.Profile.Height, AnsiConsole.Profile.Width);
        var state = new CleanPickerState(model, PageSize());

        RunKeyLoop(
            () => CleanPickerRenderer.Render(state, title, PageSize(), AnsiConsole.Profile.Width),
            () => state.Done,
            key => state.Handle(key is null ? CleanPickerKey.Cancel : CleanPickerRenderer.MapKey(key.Value)));

        return state.Result();
    }

    /// <summary>
    /// Draws, reads a key, hands it to the state, redraws, until the state is done. A null key means
    /// the input ended under us; the state gets it as a cancel, since nothing was confirmed.
    /// </summary>
    private static void RunKeyLoop(Func<IRenderable> render, Func<bool> done, Action<ConsoleKeyInfo?> handle) {
        AnsiConsole.Live(render())
            .AutoClear(false)
            .Start(ctx => {
                // Live draws nothing until the first Refresh, and the loop below only refreshes
                // after a key: the picker was invisible until the user pressed something.
                ctx.Refresh();
                while (!done()) {
                    var key = AnsiConsole.Console.Input.ReadKey(intercept: true);
                    handle(key);
                    if (key is null) break;
                    ctx.UpdateTarget(render());
                    ctx.Refresh();
                }
            });
    }

    public void StartProgress(string description, Action<ProgressContext> action) {
        AnsiConsole.Progress()
            .Start(ctx => action(ctx));
    }

    public async Task StartProgressAsync(string description, Func<ProgressContext, Task> action) {
        await AnsiConsole.Progress()
            .StartAsync(async ctx => await action(ctx));
    }

    public async Task StartStatusAsync(string description, Func<StatusContext, Task> action) {
        await AnsiConsole.Status().Spinner(Spinner.Known.Aesthetic)
            .StartAsync(description, async ctx => await action(ctx));
    }

    public void WriteException(Exception exception) {
        AnsiConsole.WriteException(exception);
    }
}