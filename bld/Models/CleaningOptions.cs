namespace bld.Models;

internal record CleaningOptions {

    internal string Filter => "*.sln?";

    // The record defaults mirror the command-line defaults in BaseCommand/CleanCommand, so code that
    // builds options without a ParseResult (tests, helpers) behaves like a bare command line.
    public bool CleanOnlyNonCurrentTfms { get; init; } = false;
    public bool CleanObjDirectory { get; init; } = false;
    public bool KeepRestoreArtifacts { get; init; } = false;
    /// <summary>Also mark PublishDir and PackageOutputPath (and artifacts/publish, artifacts/package).</summary>
    public bool CleanPublishDirectory { get; init; } = false;
    /// <summary>Also mark TestResults/ next to each project and its solution.</summary>
    public bool CleanTestResults { get; init; } = false;
    /// <summary>
    /// Mark every category and let the user pick from a list. The Clean* flags then only decide what
    /// starts out checked.
    /// </summary>
    public bool Interactive { get; init; } = false;
    /// <summary>
    /// Copy the packages restored from a source other than nuget.org here, before anything is deleted, and
    /// write <see cref="OfflineConfigPath"/> pointing at them. Null leaves packages alone.
    /// </summary>
    public string? PrivatePackagesDirectory { get; init; }
    public string? OfflineConfigPath { get; init; }
    public bool Force { get; init; } = false;
    public LogLevel LogLevel { get; init; } = LogLevel.Warning;
    public int Depth { get; init; } = 3;
    public bool Delete { get; internal set; }


    internal Predicate<string> FileNameFilter { get; init; } = FilterSupportedSlnFileFormats;
    public string? OutputFile { get; internal set; }
    public string? VSToolsPath { get; internal set; }
    public string? VSRootPath { get; internal set; }
    public bool NoResolveVSToolsPath { get; internal set; } = false;
    public ConfirmLevel? ConfirmLevel { get; internal set; }

    public int MaxDegreeOfParallelism { get; init; } = Math.Max(1, Environment.ProcessorCount >> 1);
    public bool MarkdownOutput { get; init; } = false;

    internal static bool FilterSupportedSlnFileFormats(string file) =>
        file.EndsWith(".sln", StringComparison.OrdinalIgnoreCase)
        || file.EndsWith(".slnf", StringComparison.OrdinalIgnoreCase)
        || file.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase);
}

internal enum LogLevel {
    Debug,
    Verbose,
    Info,
    Warning,
    Error
}

internal enum ConfirmLevel {
    None, // none

    Sln,
    Project,
    Directory,
}