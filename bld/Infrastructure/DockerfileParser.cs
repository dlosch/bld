using System.Text.RegularExpressions;

namespace bld.Infrastructure;

/// <summary>
/// Parses Dockerfiles to extract configuration information. Backslash continuations are folded into
/// one logical line before parsing; the body of a `RUN`/`COPY`/`ADD` heredoc (`<<EOF`) is skipped so
/// that its lines are not read as instructions, while the instruction that opens it is kept as
/// written. ARG/ENV substitution is left to the caller (see <see cref="DockerfileSubstitution"/>).
/// </summary>
internal class DockerfileParser {
    public record DockerfileInfo {
        public string FilePath { get; init; } = string.Empty;
        public List<string> BaseImages { get; init; } = new();
        public List<string> Stages { get; init; } = new();
        public List<string> ExposedPorts { get; init; } = new();
        public string? WorkDir { get; set; }
        public string? EntryPoint { get; set; }
        public string? Cmd { get; set; }

        /// <summary>Every build stage in file order, with the instructions it contains.</summary>
        public List<DockerStage> StageDetails { get; init; } = new();

        /// <summary>
        /// ARG defaults declared before the first FROM. They are the only values available for
        /// substitution in FROM lines.
        /// </summary>
        public Dictionary<string, string> GlobalArgs { get; init; } = new(StringComparer.Ordinal);
    }

    /// <summary>One instruction as written, directive upper-cased, arguments verbatim.</summary>
    public sealed record DockerInstruction(string Directive, string Arguments);

    /// <summary>
    /// A FROM ... AS block. <see cref="BaseRef"/> is the raw FROM argument without flags; it may name
    /// another stage instead of an image.
    /// </summary>
    public sealed record DockerStage(int Index, string BaseRef, string? Name) {
        public List<DockerInstruction> Instructions { get; } = new();
    }

    public static async Task<DockerfileInfo> ParseAsync(string filePath) {
        var info = new DockerfileInfo { FilePath = filePath };

        if (!File.Exists(filePath)) {
            return info;
        }

        var lines = await File.ReadAllLinesAsync(filePath);
        Parse(info, lines);
        return info;
    }

    /// <summary>Parses already-read lines; lets tests and the migration avoid a temp file.</summary>
    internal static DockerfileInfo Parse(IEnumerable<string> lines, string filePath = "") {
        var info = new DockerfileInfo { FilePath = filePath };
        Parse(info, lines);
        return info;
    }

    private static void Parse(DockerfileInfo info, IEnumerable<string> lines) {
        DockerStage? stage = null;

        foreach (var line in JoinContinuations(lines)) {
            // Directive and argument may be separated by any whitespace, including a tab.
            var split = line.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
            if (split.Length < 2) continue;
            var directive = split[0].ToUpperInvariant();
            var rest = split[1].Trim();

            if (directive == "FROM") {
                // FROM [--platform=...] <image> [AS <stage>] - the flags are not the image name.
                var parts = rest.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                    .SkipWhile(p => p.StartsWith("--", StringComparison.Ordinal))
                    .ToArray();
                if (parts.Length >= 1) {
                    info.BaseImages.Add(parts[0]);

                    string? name = null;
                    if (parts.Length >= 3 && parts[1].Equals("AS", StringComparison.OrdinalIgnoreCase)) {
                        name = parts[2];
                        info.Stages.Add(name);
                    }

                    stage = new DockerStage(info.StageDetails.Count, parts[0], name);
                    info.StageDetails.Add(stage);
                }
                continue;
            }

            if (stage is null) {
                // Only ARG is legal before the first FROM; anything else is a Dockerfile error Docker
                // would reject, so ignoring it here is harmless.
                if (directive == "ARG") {
                    foreach (var (key, value) in DockerfileSubstitution.ParseKeyValues(rest)) {
                        if (value is { }) info.GlobalArgs[key] = value;
                    }
                }
                continue;
            }

            stage.Instructions.Add(new DockerInstruction(directive, rest));

            if (directive == "EXPOSE") {
                info.ExposedPorts.AddRange(rest.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            }
            else if (directive == "WORKDIR") {
                info.WorkDir = rest;
            }
            else if (directive == "ENTRYPOINT") {
                info.EntryPoint = rest;
            }
            else if (directive == "CMD") {
                info.Cmd = rest;
            }
        }
    }

    /// <summary>
    /// Folds backslash-continued lines into single logical instructions. Dropping a continued line and
    /// then parsing the next physical line as a fresh instruction did not merely lose detail - it
    /// reported no ENTRYPOINT at all for the common `ENTRYPOINT ["dotnet", \` / `"app.dll"]` form.
    /// </summary>
    internal static IEnumerable<string> JoinContinuations(IEnumerable<string> lines) {
        var pending = (string?)null;
        // Terminators of the heredocs opened by the current instruction, in the order their bodies
        // appear. While any is pending, the lines in between are heredoc content, not instructions.
        var heredocs = new Queue<string>();

        foreach (var rawLine in lines) {
            if (heredocs.Count > 0) {
                // The body ends at the terminator word on its own line; `<<-` allows it to be indented,
                // so the comparison is against the trimmed line. Nothing in between is parsed.
                if (rawLine.Trim() == heredocs.Peek()) heredocs.Dequeue();
                continue;
            }

            var line = rawLine.Trim();

            if (pending is null && (line.Length == 0 || line.StartsWith('#'))) continue;
            // A comment inside a continuation is stripped by Docker as well.
            if (pending is { } && line.StartsWith('#')) continue;

            var continues = line.EndsWith('\\');
            if (continues) line = line[..^1].TrimEnd();

            pending = pending is null ? line : $"{pending} {line}".Trim();

            if (!continues) {
                if (pending.Length > 0) {
                    foreach (var terminator in HeredocTerminators(pending)) heredocs.Enqueue(terminator);
                    yield return pending;
                }
                pending = null;
            }
        }

        if (!string.IsNullOrWhiteSpace(pending)) yield return pending;
    }

    // `<<EOF`, `<<-EOF`, quoted `<<"EOF"`/`<<'EOF'`; several on one instruction are allowed.
    private static readonly Regex HeredocRegex =
        new(@"<<-?(?:""([A-Za-z_][A-Za-z0-9_]*)""|'([A-Za-z_][A-Za-z0-9_]*)'|([A-Za-z_][A-Za-z0-9_]*))", RegexOptions.Compiled);

    /// <summary>The terminator words of the heredocs a RUN/COPY/ADD instruction opens, in body order.</summary>
    private static IEnumerable<string> HeredocTerminators(string instruction) {
        var split = instruction.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries);
        if (split.Length < 2) yield break;
        var directive = split[0].ToUpperInvariant();
        // Heredocs are only legal on these; restricting avoids reading a stray `<<` elsewhere as one.
        if (directive is not ("RUN" or "COPY" or "ADD")) yield break;
        foreach (Match match in HeredocRegex.Matches(instruction)) {
            if (IsQuoted(instruction, match.Index) || (match.Index > 0 && instruction[match.Index - 1] == '<')) continue;
            yield return match.Groups[1].Success ? match.Groups[1].Value
                : match.Groups[2].Success ? match.Groups[2].Value
                : match.Groups[3].Value;
        }
    }

    /// <summary>Whether <paramref name="index"/> lies inside a quoted span of the shell text.</summary>
    private static bool IsQuoted(string text, int index) {
        var quote = '\0';
        for (var i = 0; i < index; i++) {
            var c = text[i];
            if (c == '\\' && quote != '\'') i++;
            else if (quote == '\0') { if (c is '"' or '\'') quote = c; }
            else if (c == quote) quote = '\0';
        }
        return quote != '\0';
    }

    /// <summary>
    /// Dockerfile, Dockerfile.prod and api.Dockerfile, case-insensitively. The scan used to take only
    /// the exact name, so the suffixed variants were silently skipped while passing one directly worked.
    /// Dockerfile.dockerignore is the ignore file BuildKit pairs with a Dockerfile, not one itself.
    /// </summary>
    internal static bool IsDockerfileName(string fileName) =>
        !fileName.EndsWith(".dockerignore", StringComparison.OrdinalIgnoreCase)
        && (fileName.Equals("Dockerfile", StringComparison.OrdinalIgnoreCase)
            || fileName.StartsWith("Dockerfile.", StringComparison.OrdinalIgnoreCase)
            || fileName.EndsWith(".Dockerfile", StringComparison.OrdinalIgnoreCase));

    public static Task<List<string>> FindDockerfilesAsync(string rootPath, int maxDepth = 3, Action<string, Exception>? onError = null) {
        var dockerfiles = new List<string>();

        if (File.Exists(rootPath) && bld.Models.CleaningOptions.FilterSupportedSlnFileFormats(rootPath)) {
            rootPath = Path.GetDirectoryName(Path.GetFullPath(rootPath))!;
        }

        // A Dockerfile passed directly as the root used to yield nothing at all.
        if (File.Exists(rootPath)) {
            if (IsDockerfileName(Path.GetFileName(rootPath))) dockerfiles.Add(rootPath);
            return Task.FromResult(dockerfiles);
        }

        if (!Directory.Exists(rootPath)) {
            return Task.FromResult(dockerfiles);
        }

        FindDockerfilesRecursive(rootPath, 0, maxDepth, dockerfiles, onError);

        return Task.FromResult(dockerfiles);
    }

    private static void FindDockerfilesRecursive(string currentPath, int currentDepth, int maxDepth, List<string> dockerfiles, Action<string, Exception>? onError) {
        if (currentDepth > maxDepth) {
            return;
        }

        try {
            var files = Directory.EnumerateFiles(currentPath, "*", SearchOption.TopDirectoryOnly)
                .Where(f => IsDockerfileName(Path.GetFileName(f)));
            dockerfiles.AddRange(files);

            // Recurse into subdirectories
            var directories = Directory.GetDirectories(currentPath);
            foreach (var dir in directories) {
                // Skip common directories that shouldn't contain Dockerfiles at root
                var dirName = Path.GetFileName(dir);
                if (dirName is "bin" or "obj" or "node_modules" or ".git" or ".vs") {
                    continue;
                }

                FindDockerfilesRecursive(dir, currentDepth + 1, maxDepth, dockerfiles, onError);
            }
        }
        catch (Exception ex) {
            onError?.Invoke(currentPath, ex);
        }
    }
}

/// <summary>
/// The small subset of Dockerfile argument syntax the migration needs: `key=value` lists as used by
/// ARG/ENV/LABEL (quoted values, the legacy `ENV key value` form), exec-form JSON arrays, and
/// `$VAR`/`${VAR}`/`${VAR:-default}` substitution.
/// </summary>
internal static class DockerfileSubstitution {

    /// <summary>
    /// Splits `k=v k2="v 2"` into pairs. A single token without `=` followed by more text is the legacy
    /// `ENV key value with spaces` form. A key without a value (a bare `ARG NAME`) yields null.
    /// </summary>
    internal static List<(string Key, string? Value)> ParseKeyValues(string arguments) {
        var tokens = Tokenize(arguments);
        var result = new List<(string, string?)>();
        if (tokens.Count == 0) return result;

        if (!tokens[0].Contains('=')) {
            // Legacy form: everything after the key is the value, quotes kept as written.
            var rest = arguments.Length > tokens[0].Length ? arguments[tokens[0].Length..].Trim() : null;
            result.Add((tokens[0], rest is { Length: > 0 } ? Unquote(rest) : null));
            return result;
        }

        foreach (var token in tokens) {
            // A quoted key (`LABEL "com.example.vendor"="ACME"`) may contain `=` inside the quotes.
            var eq = token.StartsWith('"') || token.StartsWith('\'')
                ? token.IndexOf('=', Math.Max(1, token.IndexOf(token[0], 1)))
                : token.IndexOf('=');
            if (eq < 0) {
                result.Add((Unquote(token), null));
                continue;
            }
            result.Add((Unquote(token[..eq]), Unquote(token[(eq + 1)..])));
        }
        return result;
    }

    /// <summary>
    /// ENTRYPOINT/CMD/RUN arguments as a command vector. The exec form `["a", "b"]` maps to its
    /// elements; the shell form is what Docker runs through `/bin/sh -c`, so it becomes that vector.
    /// </summary>
    internal static List<string> ParseCommand(string arguments) {
        var trimmed = arguments.Trim();
        if (trimmed.StartsWith('[')) {
            try {
                var parts = System.Text.Json.JsonSerializer.Deserialize<List<string>>(trimmed);
                if (parts is { }) return parts;
            }
            catch (System.Text.Json.JsonException) {
                // Not valid JSON: Docker treats it as the shell form too.
            }
        }
        return ["/bin/sh", "-c", trimmed];
    }

    /// <summary>
    /// The simple commands of a shell line, split at the unquoted operators `&amp;&amp;`, `||`, `|`,
    /// `;`, `&amp;` and newlines, so `"-p:A=1;B=2"` stays one argument of one command. Quotes and
    /// backslash escapes are read the way <see cref="Tokenize"/> reads them; a redirect's `&amp;`
    /// (`2>&amp;1`) is not a separator. Subshells and command substitution are not understood: their
    /// parentheses and backticks stay in the text.
    /// </summary>
    internal static List<string> SplitShellCommands(string script) {
        var commands = new List<string>();
        var current = new System.Text.StringBuilder();
        var quote = '\0';

        void Flush() {
            var command = current.ToString().Trim();
            if (command.Length > 0) commands.Add(command);
            current.Clear();
        }

        for (var i = 0; i < script.Length; i++) {
            var c = script[i];
            if (quote != '\0') {
                current.Append(c);
                if (c == '\\' && quote == '"' && i + 1 < script.Length) { current.Append(script[++i]); }
                else if (c == quote) quote = '\0';
                continue;
            }
            switch (c) {
                case '"' or '\'':
                    quote = c;
                    current.Append(c);
                    break;
                case '\\' when i + 1 < script.Length:
                    current.Append(c).Append(script[++i]);
                    break;
                case '&' when i > 0 && script[i - 1] is '>' or '<':
                    current.Append(c);
                    break;
                case '&' or '|' or ';' or '\n':
                    Flush();
                    if (c is '&' or '|' && i + 1 < script.Length && script[i + 1] == c) i++;
                    break;
                default:
                    current.Append(c);
                    break;
            }
        }
        Flush();
        return commands;
    }

    /// <summary>
    /// Tokenizes on whitespace, keeping quoted spans (with their quotes) together. A backslash escapes
    /// the next character outside quotes and inside double quotes; inside single quotes it is literal,
    /// as in the shell, so `'a\'` is closed.
    /// </summary>
    internal static List<string> Tokenize(string text) {
        var tokens = new List<string>();
        var current = new System.Text.StringBuilder();
        var quote = '\0';

        for (var i = 0; i < text.Length; i++) {
            var c = text[i];
            if (quote != '\0') {
                current.Append(c);
                if (c == '\\' && quote == '"' && i + 1 < text.Length) { current.Append(text[++i]); }
                else if (c == quote) quote = '\0';
                continue;
            }
            if (c is '"' or '\'') { quote = c; current.Append(c); continue; }
            if (c == '\\' && i + 1 < text.Length) { current.Append(text[++i]); continue; }
            if (char.IsWhiteSpace(c)) {
                if (current.Length > 0) { tokens.Add(current.ToString()); current.Clear(); }
                continue;
            }
            current.Append(c);
        }
        if (current.Length > 0) tokens.Add(current.ToString());
        return tokens;
    }

    internal static string Unquote(string value) {
        if (value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[^1] == value[0]) {
            value = value[1..^1];
        }
        return value.Replace("\\\"", "\"").Replace("\\ ", " ");
    }

    /// <summary>
    /// Expands `$NAME`, `${NAME}`, `${NAME:-default}` and `${NAME:+alternative}`. Names without a value
    /// stay as written and are reported through <paramref name="unresolved"/>, so the caller can say
    /// which build args the migrated project no longer sees.
    /// </summary>
    internal static string Substitute(string text, IReadOnlyDictionary<string, string> values, ISet<string>? unresolved = null) {
        if (!text.Contains('$')) return text;

        var sb = new System.Text.StringBuilder();
        for (var i = 0; i < text.Length; i++) {
            var c = text[i];
            if (c == '\\' && i + 1 < text.Length && text[i + 1] == '$') { sb.Append('$'); i++; continue; }
            if (c != '$' || i + 1 >= text.Length) { sb.Append(c); continue; }

            string name;
            string? fallback = null;
            var alternative = false;
            int end;
            if (text[i + 1] == '{') {
                end = text.IndexOf('}', i + 2);
                if (end < 0) { sb.Append(c); continue; }
                var inner = text[(i + 2)..end];
                var modifier = inner.IndexOf(":-", StringComparison.Ordinal);
                if (modifier < 0) modifier = inner.IndexOf(":+", StringComparison.Ordinal);
                if (modifier >= 0) {
                    alternative = inner[modifier + 1] == '+';
                    fallback = inner[(modifier + 2)..];
                    name = inner[..modifier];
                }
                else {
                    name = inner;
                }
            }
            else {
                end = i + 1;
                while (end < text.Length && (char.IsLetterOrDigit(text[end]) || text[end] == '_')) end++;
                if (end == i + 1) { sb.Append(c); continue; }
                name = text[(i + 1)..end];
                end--;
            }

            if (values.TryGetValue(name, out var value)) {
                sb.Append(alternative ? fallback : value);
            }
            else if (fallback is { } && !alternative) {
                sb.Append(fallback);
            }
            else if (!alternative) {
                unresolved?.Add(name);
                sb.Append(text, i, end - i + 1);
            }
            i = end;
        }
        return sb.ToString();
    }
}
