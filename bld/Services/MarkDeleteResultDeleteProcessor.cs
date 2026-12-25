using bld.Infrastructure;
using bld.Models;

namespace bld.Services;

internal class MarkDeleteResultDeleteProcessor : IMarkDeleteResultProcessor {
    private readonly IConsoleOutput _console;
    private readonly CleaningOptions _options;
    private readonly ErrorSink _errorSink;

    public MarkDeleteResultDeleteProcessor(IConsoleOutput console, ErrorSink errorSink, CleaningOptions options) {
        _console = console;
        _options = options;
        _errorSink = errorSink;
    }

    /// <summary>
    /// Honours --confirm. The option was previously parsed and stored but never read, so every level
    /// behaved like Directory. Sln is treated as "ask once for the run": a marked directory carries its
    /// owning projects but not the solution they came from.
    /// </summary>
    private bool ShouldDelete(string path, IReadOnlyList<Dir> references, bool isFile, Dictionary<string, bool> answers) {
        if (_options.Force) return true;

        var level = _options.ConfirmLevel ?? ConfirmLevel.Directory;
        if (level == ConfirmLevel.None) return true;

        if (level == ConfirmLevel.Project) {
            var owners = references.SelectMany(r => r.AbsProjPath.Keys).Distinct(DirExt.PathComparer).OrderBy(p => p).ToList();
            if (owners.Count == 0) owners.Add(path);
            foreach (var owner in owners) {
                if (!Ask(owner, $"Delete build output for {owner}?")) return false;
            }
            return true;
        }

        return level == ConfirmLevel.Directory
            ? Ask(path, isFile ? $"Delete file {path}?" : $"Delete directory {path} and all its contents?")
            : Ask("*", "Delete all marked build output directories?"); // Sln: once for the whole run

        bool Ask(string scope, string prompt) {
            if (answers.TryGetValue(scope, out var remembered)) return remembered;
            var answer = _console.Confirm(prompt);
            answers[scope] = answer;
            return answer;
        }
    }

    public Task ProcessAsync(MarkDeleteResult result, CancellationToken cancellationToken = default) {
        if (result.IsEmpty) {
            _console.WriteLine("No directories marked for deletion.");
            return Task.CompletedTask;
        }

        var answers = new Dictionary<string, bool>(DirExt.PathComparer);

        // Package files first: they sit in directories that are never marked, so nothing below
        // removes them on the way, and a failure here is reported like a directory's.
        foreach (var entry in result.Files.OrderBy(f => f.File.FullName)) {
            // Ctrl+C is checked between entries; a recursive delete already under way runs to its end.
            cancellationToken.ThrowIfCancellationRequested();
            var file = entry.File;
            file.Refresh();
            if (!file.Exists) continue;

            if (ShouldDelete(file.FullName, entry.References, isFile: true, answers)) {
                try {
                    file.Delete();
                    _console.WriteLine($"Deleted {file.FullName}");
                }
                catch (Exception ex) {
                    _errorSink.AddError($"Failed to delete file {file.FullName}.", exception: ex);
                    _console.WriteError($"Failed to delete file {file.FullName}: {ex.FormatMessage()}");
                }
            }
            else {
                _console.WriteLine($"Skipped deletion of file {file.FullName}.");
            }
        }

        foreach (var kvp in result.Directories.OrderBy(k => k.Directory.FullName)) {
            cancellationToken.ThrowIfCancellationRequested();
            var path = kvp.Directory;
            if (path is null) continue;
            // DirectoryInfo caches Exists from when the result set was built; an earlier iteration may
            // have removed this directory as part of a parent. Refresh so we neither prompt for nor
            // report a failure on something that is already gone.
            path.Refresh();
            if (!path.Exists) continue;

            if (ShouldDelete(path.FullName, kvp.References, isFile: false, answers)) {
                try {
                    path.Delete(true);
                    _console.WriteLine($"Deleted {path.FullName}");
                    RemoveEmptyParents(path.FullName, kvp.References);
                }
                catch (Exception ex) {
                    // Record it so the run exits non-zero; printing alone let CI treat a failed clean as success.
                    _errorSink.AddError($"Failed to delete directory {path.FullName}.", exception: ex);
                    _console.WriteError($"Failed to delete directory {path.FullName}: {ex.FormatMessage()}");
                }
            }
            else {
                _console.WriteLine($"Skipped deletion of directory {path.FullName}.");
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// Removing bin/Debug/net8.0 leaves bin/Debug empty; sweep such parents away so a clean does not
    /// leave hollow shells behind. The walk stops below the bin/obj (or artifacts/&lt;kind&gt;/&lt;project&gt;)
    /// root and never climbs to a project directory. A non-empty parent - an unselected sibling TFM is
    /// still there - stops the climb, since nothing above it can be empty either.
    /// </summary>
    private void RemoveEmptyParents(string deletedDir, IReadOnlyList<Dir> references) {
        foreach (var parent in DirExt.EmptyParentCandidates(deletedDir, references.SelectMany(r => r.AbsParentPath))) {
            var info = new DirectoryInfo(parent);
            info.Refresh();
            if (!info.Exists) continue;
            if (info.IsNotEmpty()) break;
            try {
                info.Delete(false);
                _console.WriteDebug($"Removed empty {info.FullName}");
            }
            catch (Exception ex) {
                _console.WriteDebug($"Could not remove empty {info.FullName}: {ex.FormatMessage()}");
                break;
            }
        }
    }
}
