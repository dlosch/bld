# bld

## dotnet tool available on nuget.org
The code is published as a .NET tool on NuGet.org: https://www.nuget.org/packages/dotnet-bld

### Installation

```
dotnet tool install --global dotnet-bld
```

### Run
```
dotnet bld
```

# bld
`bld` is a utility for working with .NET/MSBuild project files and solutions. It does rely on the Microsoft Build system (Microsoft.Build and NuGet assemblies) for proper property evaluation of msbuild project files (*.csproj ...). It is intentionally small and focuses on repository hygiene:
- Clean build output safely.
- Inspect cleaning statistics without touching the disk.
- List NuGet package references.
- List and update TFMs (target frameworks of your projects).
- Enable Central Package Management.
- Scan and update outdated NuGet package versions.
- Scan for Docker base image references.

This is especially handy when working with agentic coding tools or large repos where TFMs, CPM, package references, and build outputs can drift.

> Note on the target framework: the tool targets `net10.0` (`<TargetFramework>net10.0</TargetFramework>` in `bld/bld.csproj`) and sets `<RollForward>LatestMajor</RollForward>`, so it runs on the newest installed runtime. That matters because it can only load a .NET SDK that is not newer than the runtime it runs on. (Earlier 0.2.x builds multi-targeted `net8.0;net10.0`; `net8.0` support was dropped.)

## Microsoft.Build & Visual Studio integration

bld leverages the existing dotnet SDK msbuild targets as well as msbuild targets from a Visual Studio installation on the machine, if available. It transparantly locates and uses msbuild assemblies as well as msbuild .targets. It can process project files in current SDK style format as well as old style framework format (it does support processing projects targeting .net Framework even in old project file format). It can also process both recent and old solution file formats (.sln, .slnx, .slnf).

bld fully evaluates project file properties using the Microsoft build system. It *never guesses* where the build output *might* go, it evaluates the project files just as a build would. It extracts the actual artifact and intermediate output paths, package directories ...

## Targeting common dotnet clean pain points ...

**bld clean** is a tool to clean build output folders for (especially .net) MSBuild projects. It can either generate clean scripts (.cmd or .sh) or delete build outputs directly. It is very defensive in what it actually deletes, and never touches any files without explicit consent.

### common pain points 

Your output folders can grow big easily. Even with tooling from the dotnet SDK or msbuild itself, it is not always straightforward to clean (outdated) build output or publishing folders. Creating small proof of concept projects, having agentic coding tools create small projects, or even upgrading the target framework of your projects from .net8.0 to .net10.0 can leave you with obsolete build artifacts which are either not straightforward to delete or which msbuild or dotnet clean won't delete anymore.  

### what does it do?

It cleans build output, publishing and intermediate folders.

Yes, you can use **dotnet clean** or **msbuild /t:clean** to clean build output from your solutions ... 

However, these tools ... well these
- don't clean old build targets (after migrating from net8.0 to net9.0, net8.0 output doesn't get cleaned)
- don't delete default publishing folders (which can be huge)
- don't delete intermediate build folders (obj)
- dotnet clean can have limitations cleaning older framework-style projects

Yes, you can just use git/source control to nuke anything not under source control
- not all projects are under git/source control
- if the build output isn't below the repo, this doesn't work (dotnet\runtime)

### what this tool does
- traverse directories looking for .sln, .slnx, .slnf
- process all configurations from the solution files
- in process evaluation of properties for each project and configuration using the Microsoft build assemblies and target files, just as a build would (note: the Microsoft.Build evaluation is *not* instant)
- automatically resolves default msbuild install (typically .NET SDK) and resolves VSToolsPath for additional target files provided by Visual Studio installations (if available, not required)
- enables you to delete only non-current build output (TagetFramework(s) no longer referenced in proj file), esp. useful after upgrading projects to a recent target framework
- supports both the classic `bin/<Configuration>/<tfm>[/<rid>]` layout and the SDK artifacts layout (`UseArtifactsOutput=true`, `artifacts/bin/<project>/<config>_<tfm>`)
- cleans publish and pack output (`PublishDir`, `PackageOutputPath`, `artifacts/publish`, `artifacts/package`) when `--publish` is given
- validates tfms for .net projects to make sure the correct stuff gets cleaned
- by default doesn't delete, only dumps stats and the command line to delete folders. Nothing gets touched unless you specify --delete
- support for linux
- defensive approach in determining what to delete
- never deletes or changes files without explicit consent

Note:
- global.json ... due to the consistent /s way msbuild, dotnet msbuild, and dotnet build handle global.json ... 

## Quick Start

```powershell
dotnet build bld.sln
dotnet run --project bld -- clean --root <root-or-sln>
```

`clean` opens a picker and deletes only what you check after one confirmation. Add `-o` to write a deletion script to review instead, and use `--delete` (no picker) only after you have reviewed that script or the statistics.

## Command Overview

| Command | Stability | Purpose |
| --- | --- | --- |
| `clean` | Stable | Evaluate projects and pick build output to delete; `--output-file` emits an OS-specific deletion script instead. |
| `stats` | Stable | Print cleaning statistics only; never writes scripts or deletes files. |
| `nuget` | Beta | Inspect NuGet dependencies and optionally aggregate package usage; `nuget keep` keeps the packages from private feeds inside the repo. |
| `tfm` | Beta | Migrate project target frameworks. |
| `cpm` | Beta | Convert a solution to Central Package Management. |
| `outdated` | Beta | Check (and optionally update) NuGet packages to newer versions. |
| `containerize` | Beta | Discover Dockerfiles and projects using SDK container build properties; migrate Dockerfiles, validate the properties, or enable container publishing for apps that have none. |
| `build-props` | Beta | Trace `Directory.Build.props` files and MSBuild property provenance across projects. |

Commands marked **Beta** may change behavior, arguments, or output formatting.

## Global Options

All commands accept the following shared options unless stated otherwise. `outdated undo` only takes `--root` and `--log`: it reads bld's own record of a run, not the projects.

- `--root`, `-r`, or trailing argument — Directory, `.sln`/`.slnx`/`.slnf`, or project file to scan. Defaults to the current working directory.
- `--depth`, `-d` — Directory recursion depth when `--root` is a folder. Default: `3` (max `32`).
- `--log`, `-v`, `--verbosity` — `Debug`, `Verbose`, `Info`, `Warning`, or `Error`. Default: `Warning`.
- `--concurrency` — Degree of parallelism for project evaluation; use `1` for sequential. Default: `max(1, processorCount / 2)`.
- `--markdown`, `-md` — Emit markdown table output. Offered by `stats`, `nuget`, `containerize`, `outdated`, `tfm` and `build-props`, the commands that print tables. Default: `false`.
- `--vstoolspath`, `-vs` — Explicit `VSToolsPath` for MSBuild evaluation.
- `--novstoolspath`, `-novs` — Skip automatic `VSToolsPath` resolution.

### Dry run, `--apply`, `--interactive`

The commands that change files share one model. Without a flag they report what they would do: `tfm`, `cpm`, `containerize --migrate` and `containerize --validate` write nothing. `--apply` writes it. `--interactive`/`-i` shows the plan as a list to pick from and then writes the selection, so it implies `--apply`; it needs an interactive terminal and fails with a hint when stdin is redirected. `clean` and `outdated` are the exceptions because picking is what they are for: their pickers are on by default in a terminal. `clean` deletes what is checked after one question, `--delete` deletes without the picker, and `--output-file` writes a script instead of deleting; `stats` is the dry run with the same options. `outdated` updates what is checked; `--apply` updates without the picker and `--markdown` prints the report, and without a terminal (CI, a pipe) the report is printed as before. Where a command asks a question, a missing terminal counts as "no"; `--force` (`clean`) and `--yes` (`outdated undo`) answer yes unattended.

### Exit codes

| Code | Meaning |
| --- | --- |
| `0` | The command did what was asked. A dry run that found work to do, a held-back package, or a validation finding is still `0`. |
| `1` | Something failed: a solution or project could not be loaded or evaluated, a package lookup or a file write failed, a guard refused the command line (`--force` without an explicit root, `--interactive` without a terminal), or `--verify-restore` reported NuGet errors. |
| `130` | Cancelled with Ctrl+C; nothing after the cancellation point was written. |

Argument errors are reported by the command-line parser with its own non-zero code. No command returns `2`; the exit code does not say whether there was anything to update or delete.

## Stable Commands (Clean & Stats Focus)

### clean

Purpose: enumerate build output, let you pick what to delete (default), or delete it directly or emit a deletion script.

**Options**
- `--non-current`, `--noncurrent`, `-nc` — Restrict deletion to target-framework-specific directories *not* listed in the project’s current TFMs. Applies to `bin` and, with `--obj`, to `obj/<Configuration>/<tfm>` the same way; the current output and the restore artifacts are kept, so it implies `--keep-assets`. Publish, package and `TestResults` have no TFM to be stale by and are left alone under this flag. Default: `false`.
- `--obj`, `-obj` — Include `obj` / `BaseIntermediateOutputPath` directories. Default: `false` (bin-only).
- `--keep-assets` — When cleaning `obj`, preserve NuGet restore artifacts (`project.assets.json`, etc.) and only delete build-output subdirectories. Default: `false`.
- `--publish` — Also clean publish output (`PublishDir`) and pack output (`PackageOutputPath`). Covers explicitly configured publish directories and, in the artifacts layout, `artifacts/publish/<project>/` and `artifacts/package/`. Default: `false`, because publish output is often kept on purpose for a deployment. A package output directory is never deleted as a whole: it is usually shared (a local feed, `artifacts/package/<config>/`), so only the project's own `<PackageId>.<version>.nupkg`/`.snupkg` files directly in it are deleted, and only for projects that pack (`IsPackable` not `false`). The file name only makes a file a candidate; the id in the package's own `.nuspec` decides, because a NuGet id may end in a numeric segment and `Foo.1.2.0.nupkg` is `Foo.1` version `2.0` as readily as `Foo` version `1.2.0`. A file that cannot be read as a package is left alone.
- `--test-results` — Also clean `TestResults/` (what `dotnet test` writes: `.trx`, coverage) next to each project (`VSTestResultsDirectory` when the project sets it) and next to its solution. Default: `false`.
- `--interactive`, `-i` — Pick the directories from a list grouped by project before anything is written or deleted. Every category is marked; `--obj`, `--publish` and `--test-results` only decide what starts out checked (bin always does). Keys: `b`/`o`/`p`/`g`/`t` toggle bin, obj, publish, package and test results for every project on the top line, or for one project on its line or one of its rows; `space` toggles a directory (a whole project or everything on a header line); `left`/`right` (or `h`/`l`) collapse and expand a project, or every project on the top line; `a`/`n` all or none; `enter` confirms; `esc` cancels. Each header shows its categories as `[X]`, `[ ]` or `[-]` for a partly checked one, with the selected and total size. A list longer than the terminal starts with every project collapsed (`+`) and scrolls with the cursor; collapsed directories keep their checkmarks and are deleted like visible ones. Every directory row shows the fully qualified path that would be deleted — never a relative one — cut in the middle (`C:\...\MyApp\bin\Debug\net10.0`) when the terminal is too narrow for it. It deletes: after `enter` it asks once for the whole selection (`Delete 12 directories (340.2 MiB)?`, default no) and then removes it, without a question per directory unless `--confirm` is given explicitly; `--force` skips that question too. Passing `--output-file`/`-o` writes the deletion script for the selection instead of deleting it. On by default; an explicit `--delete` or `--output-file` turns it off unless `-i` is given as well. Needs an interactive terminal: without one, pass `--delete` or `--output-file`.
- `--keep-private-packages` — Before anything is cleaned, keep the packages the repo restored from a source other than nuget.org, so it still restores after the private feed is gone and `dotnet nuget locals all --clear` has emptied the caches. For every package in each project's `project.assets.json` (transitive ones included), the source restore recorded in the package's `.nupkg.metadata` decides: anything but nuget.org and the folders the SDK and Visual Studio ship packages in is copied as `.nupkg` from the packages folder into `.nuget-private/<source key>/` in the root directory. `nuget.offline.config` is written next to it: a cleared source list with nuget.org as configured and each private source's key pointing at its folder (relative path), credentials left out, and package source mapping carried over, with each kept package mapped to its folder. The existing `nuget.config` is not touched; restore with `dotnet restore --configfile nuget.offline.config`. Needs a prior restore; projects without `project.assets.json` and packages missing from the packages folder or restored by a NuGet too old to record the source are reported, not kept. A package restored through a company mirror of nuget.org (Artifactory remote, Azure Artifacts upstream) is not kept when the file carries nuget.org's repository signature: nuget.org signs every package it serves and a mirror passes the file through unchanged, so that exact file stays restorable from nuget.org. This needs no network. A package a feed republished under a nuget.org id and version is a different file without that signature, and is kept. Running it again after restoring from the folder feed keeps what is there. `bld nuget keep` is the same step without the cleaning.
- `--private-packages-dir` — Folder for `--keep-private-packages` instead of `.nuget-private` in the root directory; implies `--keep-private-packages`.
- `--output-file`, `-o` — Write a deletion script instead of deleting. The path is optional: a bare `-o` writes `clean.cmd` or `clean.sh` depending on OS. No script is written without it. Cannot be combined with `--delete`, which deletes immediately; `-i --delete -o` is fine, the picker then writes the script. `clean.sh` is created executable, starts with `#!/bin/sh`, removes everything it can even when one `rm` fails (a locked or root-owned directory) and then exits non-zero, and quotes every path so the shell cannot expand it; `clean.cmd` escapes `%` the same way. After the removals the script sweeps the parents the deletion emptied (`bin/Debug`, up to but not including `bin`/`obj`) with a `rmdir` that only removes an empty directory. Run it with `./clean.sh` or `clean.cmd` after reviewing it.
- `--delete` — Delete without the picker, asking per directory. Cannot be combined with `--output-file` unless `-i` is given as well. Default: `false`.
- `--force`, `--yes`, `-y` — Skip confirmation prompts (requires explicit `--root` to avoid accidental repo-wide deletes). In non-interactive contexts (CI / piped stdin) a missing confirmation is treated as "no" (skip), so `--force` is required to actually delete unattended.
- `--confirm` — Confirmation granularity for `--delete` (`None`, `Sln`, `Project`, `Directory`; default `Directory`). `Sln` and `Project` ask once per solution or project, `Directory` once per directory (and per package file), `None` not at all. `--force` skips every question regardless of the level.
- Global options (`--root`, `--depth`, `--log`, `--concurrency`, `--vstoolspath`, `--novstoolspath`) apply.

**Behavior**
1. Resolves the root (directory or solution) and recursion depth, then resolves `VSToolsPath` unless `--novstoolspath` is set.
2. Enumerates solutions/projects, evaluates MSBuild properties per configuration, and locates `bin`/`obj` output directories.
3. Marks candidate directories, honoring:
   - `--non-current` to only select TFM folders that are no longer referenced.
   - Safety checks that avoid touching project roots or nested solutions.
4. By default the picker opens; what is checked is deleted after one confirmation.
5. With `--output-file`, an OS-specific script is written (and printed) with sizes and file counts instead.
6. With `--delete`, the tool prompts per directory (or skips prompts with `--force`) and removes directories immediately.

**Example**

```powershell
bld clean --root C:\src\MyRepo                 # pick per project, then delete what is checked
bld clean --root C:\src\MyRepo --depth 4 --obj -o   # write clean.cmd / clean.sh instead
```

### stats

Purpose: compute what *would* be cleaned and show totals without generating scripts or deleting anything.

**Options**
- `--non-current`, `--noncurrent`, `-nc` — Only report TFM directories that no longer match current project TFMs, in `bin` and (with `--obj`) in `obj`; publish, package and `TestResults` are not reported under this flag. Default: `false`.
- `--obj`, `-obj` — Include `obj` directories in the statistics. Default: `false`.
- `--keep-assets` — With `--obj`, preserve NuGet restore artifacts and only count build-output subdirectories. Default: `false`.
- `--publish` — Include publish output (`PublishDir`) and pack output (`PackageOutputPath`) in the statistics. Default: `false`.
- `--test-results` — Include `TestResults/` directories next to projects and solutions. Default: `false`.
- Shares all global options (`--root`, `--depth`, `--log`, `--concurrency`, `--markdown`, `--vstoolspath`, `--novstoolspath`).

**Behavior**
1. Uses the same discovery and safety logic as `clean` but never writes files or deletes anything.
2. Produces a table with file counts, KiB/MiB sizes, and TFM hints for each marked directory plus a total row.
3. Reports “No directories marked for deletion” when nothing qualifies, making it safe to run in automation.

**Example**

```powershell
bld stats --root MySolution.sln --non-current
```

## Other Commands (Beta, short overviews)

### nuget
- What it does: analyzes NuGet `PackageReference` usage across projects; can aggregate to a solution-wide view.
- How it works: evaluates projects via MSBuild, parses package references, applies optional whitelist/blacklist categorization, and optionally aggregates with `--aggregate`/`--show-projects`. `GlobalPackageReference` and `PackageDownload` items are listed too, marked `(global)` and `(download)`. With `--transitive` the resolved dependency graph from `project.assets.json` is included.
- `nuget keep`: copies the packages restored from private feeds into a folder feed inside the repo and writes a `nuget.offline.config` that restores from it, so the projects still build after the feed is gone and the NuGet caches are cleared.

Helpful when your favorite agent creates your shiny new project but adds a lot of strange nuget package references. Or even your co-worker.

### tfm
- What it does: migrates target frameworks (e.g., `net6.0` → `net8.0`). With `--update-packages` it also updates the packages to versions that support the new target, through `outdated`.
- How it works: scans solutions/projects, infers current TFMs, optionally auto-detects target TFM, and rewrites the TFM when `--apply` is set. `--update-packages` then runs `outdated --apply` on the same input, so the compatibility check sees the new frameworks.

Helpful when your favorite agent creates your shiny new project targeting a old version of .NET.

### cpm
- What it does: converts a solution to Central Package Management by creating `Directory.Packages.props` and stripping per-project version attributes.
- How it works: aggregates package versions across projects, resolves conflicts, writes the props file, and updates project files when `--apply` (with optional `--overwrite`).

### outdated
- What it does: lists packages with newer versions and can update them, in whole or in part.
- How it works: queries NuGet feeds for newer versions, respects TFM compatibility unless `--skip-tfm-check`, and applies updates when `--apply` (with optional `--prerelease`). `--max-bump` caps how far a package may move, `--package`/`--exclude` narrow the set by wildcard, and the declared dependency ranges of the selected packages are checked before anything is written.
- (dotnet-outdated is another .NET tool which updates NuGet package versions)

### containerize
- What it does: finds Dockerfiles and SDK-style projects using container build properties, migrates Dockerfiles to those properties, validates and consolidates the properties projects already carry, and enables `dotnet publish /t:PublishContainer` for apps that have no container settings yet (`--enable`, with a picker for the image family and platform).
- How it works: scans the repo (or specific root) and reports Dockerfile paths, project names, or both depending on `--list`, `--projects`, or `--all`. `--migrate` reads each Dockerfile's runtime stage and writes the equivalent `Container*` properties and items into the project it builds (dry run unless `--apply`).

### build-props
- What it does: shows where MSBuild properties come from across your projects and lists imported `Directory.Build.props` files.
- How it works: evaluates each project and reports property provenance; `--list` shows just the props-file import tree, `--properties` filters to specific properties, and `--no-overridden` hides shadowed values.

## Beta Commands

### nuget (BETA)

- `--whitelist-blacklist-file`, `--wbf` — Path to categorization rules (format below).
- `--aggregate`, `--agg` — Collapse results across projects (aggregate view). Default: `true`. Pass `--aggregate false` for the per-project view.
- `--show-projects`, `--sp` — When aggregating, list referencing projects. Default: `true`.
- `--transitive` — Also list the packages restore resolved through other packages, read from each project's `project.assets.json` (under `MSBuildProjectExtensionsPath`, i.e. `obj/`). Requires a prior `dotnet restore`; a project without the file is reported with a warning and listed with its direct references only. Transitive packages are categorized and matched against the whitelist/blacklist like direct ones and show which packages pull them in. Default: `false`.

Every package shows its source next to its version, e.g. `Serilog (4.0.0, nuget.org)`. A restored package shows the source restore recorded in its `.nupkg.metadata` in the packages folder, by its `nuget.config` key. A package that is not restored yet shows the sources it would come from, e.g. `(1.2.0, not restored: nuget.org or Contoso)`: the ones `packageSourceMapping` assigns to it, or every enabled source. A package pulled into the shared packages folder by another repo may show a source no `nuget.config` here names; it appears by its host (or folder path). When any source other than nuget.org is involved, the output ends with a legend mapping each name to its URL or folder. The summary counts packages per source, and `--markdown` adds a `Source` column. nuget.config is read from the project directory; a project's `RestoreSources` replaces those sources and `RestoreAdditionalProjectSources` adds to them, as in restore. Sources passed to `dotnet restore --source` are not known to bld.

Example:

```powershell
bld nuget --root C:\src\MyRepo --aggregate false
bld nuget --root C:\src\MyRepo --transitive --wbf packages.rules
```

**`nuget keep`.** Keeps a cloned repo restorable after the access to its private feeds is gone: `bld nuget keep [<root>]` copies every package the projects restored from a source other than nuget.org into `.nuget-private/<source key>/` in the root directory and writes `nuget.offline.config` next to it. It is the step `clean --keep-private-packages` runs before cleaning (see there for what is kept and what the config contains), without the cleaning, and takes the same `--root`, `--depth`, `--log`, `--concurrency` and VSToolsPath options. The folder and the config live in the repo, not in the NuGet cache, so `dotnet nuget locals all --clear` leaves them alone. Needs a prior restore: the projects are evaluated to find their `project.assets.json`, and packages missing from the packages folder are reported, not kept. Exit code `1` when no project was found or one could not be evaluated.

- `--dir <folder>` — Folder feed to copy the packages into instead of `.nuget-private` in the root directory. The config is always written in the root directory, so a folder below it is referenced by a relative path.

```powershell
bld nuget keep C:\src\MyRepo
dotnet nuget locals all --clear
dotnet restore C:\src\MyRepo --configfile nuget.offline.config
```

**Rules file.** A plain text file with four optional sections, each opened by a header line; anything else starting with `#` is a comment. One pattern per line: a package id, or a prefix with `*` (`Serilog.*`), optionally followed by a comma and a version constraint using NuGet version ordering (`>=`, `<=` or `=`; a prerelease sorts below its release, so `>=2.0.0` does not admit `2.0.0-beta`).

```text
# blacklist
System.Data.SqlClient
Newtonsoft.*,<=12.0.3

# whitelist
Newtonsoft.Json

# microsoft
Microsoft.Identity.*

# trusted
Dapper,>=2.1.0
```

`# blacklist` makes a package its own category, **Blacklisted**, shown first in every view (and `Not trusted (blacklisted)` in `--markdown`), whatever its prefix; `# whitelist` wins over the blacklist for the same package and marks it trusted. `# microsoft` and `# trusted` move packages the built-in prefix rules would misfile into "Microsoft Non-Official" and "Known Trusted Packages". The most specific pattern wins (`Newtonsoft.Json` over `Newtonsoft.*`); a pattern with a version constraint only matches when the package's version is known and satisfies it.

### tfm (BETA)

- `--from` — Comma-separated source TFMs (auto-detected when possible).
- `--to` — Target TFM (auto-detected from installed SDKs when omitted).
- `--apply` — Persist changes instead of a dry-run.
- `--update-packages` — With `--apply`, run `outdated --apply` on the same input once the frameworks are written. That gives the migration everything `outdated` does: versions are checked for compatibility with the new target framework, capped by `--max-bump` and the saved package policies, checked for dependency conflicts, and written to `Directory.Packages.props` under central package management. Sources come from the `nuget.config` hierarchy. As in `outdated`, only the Release configuration is evaluated and references under a `Condition` are left alone. Without `--apply` the packages are not checked, because they would be tested against the frameworks the projects still have.
- `--max-bump <major|minor|patch>` — With `--update-packages`: the largest version step to propose, as in `outdated --max-bump`. Default: `major`.
- `--update-global-json` — With `--apply`, set `sdk.version` in the governing `global.json` to the highest installed SDK of the target's major (prereleases only when `allowPrerelease` is set). Without `--apply`, report what would change. Only the version line is rewritten; indentation, line endings and BOM are kept.

**End-of-life frameworks.** The command fetches the .NET release index and marks every framework whose channel is out of support with `(EOL)` in the table. An EOL framework is migrated even when it is not in `--from`, and in a `TargetFrameworks` list it is dropped (`net6.0;net8.0` with `--to net10.0` becomes `net8.0;net10.0`), never leaving the list empty. Without network the end-of-support dates built into this release (as of 2026-10-02) are compared against today's date: .NET Core 1.0 to 3.1 and .NET 5, 6 and 7 are out of support, .NET 8 and 9 both end on 2026-11-10 and .NET 10 on 2028-11-14. A warning names the list's date, so an offline run no longer looks as if nothing were out of support.

**What bld can rewrite.** Only an unconditioned `<TargetFramework>` or `<TargetFrameworks>` in the project file itself. A framework that comes from `Directory.Build.props`, an import or a conditional `PropertyGroup`, or a `TargetFrameworks` list that holds a property reference (`$(Tfms)`), is listed under *Not migratable by bld* with the reason, in the dry run and with `--apply` alike, and is not counted as a migration; edit it where it is defined. The exit code is 1 only when a project bld could rewrite was not written, or when none of the matching projects can be rewritten at all.

**global.json.** The command always looks for the `global.json` that governs the input (walking up from its directory, like the SDK does) and warns when its pin cannot build the target framework: a pinned major below the target with any `rollForward` other than `latestMajor` blocks the build, and `major` only rolls forward when the pinned SDK is not installed. Nothing is written without `--update-global-json`.

Example:

```powershell
bld tfm --root MySolution.sln --to net9.0 --apply
```

The command will scan for consistent TFMs, infer .NET SDK versions, and report conflicts before applying changes.

### cpm (BETA)

- `--apply` — Modify projects and create `Directory.Packages.props`. Default: dry-run.
- `--overwrite` — Merge into the `Directory.Packages.props` the projects already import: one next to the solution, or one inherited from a parent directory (MSBuild imports only the nearest, so creating a new one would shadow it). Entries already there are kept.

A literal version on an unconditional `PackageReference` moves to `Directory.Packages.props`. A version that has to stay with its reference becomes `VersionOverride`, since any inline `Version` fails restore under Central Package Management (NU1008): one inside a conditional `ItemGroup` (a per-framework pin), a property reference such as `$(FooVersion)` (it may be defined only in the project), and a range or floating version. Floating versions additionally need `CentralPackageFloatingVersionsEnabled`.

Example:

```powershell
bld cpm --root MySolution.sln --apply --overwrite
```

### outdated (BETA)

- `--apply` — Update packages in-place without the picker, for an unattended run. Default: the picker in an interactive terminal, the report without one.
- `--skip-tfm-check` — Ignore target framework compatibility checks.
- `--prerelease`, `--pre` — Consider prerelease package versions.
- `--orphaned` — List `PackageVersion` entries in `Directory.Packages.props` that have no matching `PackageReference` and have a newer version on NuGet. Report-only; works for project or solution input.
- `--comment-orphans` — With `--apply`, comment out outdated orphan entries. Only honored for solution input (`.sln`/`.slnx`/`.slnf`), since a single project can't see all CPM consumers. Implies `--orphaned`.
- `--interactive`, `-i` — Pick the packages to update from a grouped list before applying, and pick the target version per package; surfaces dependency version conflicts when you skip a needed package. Implies `--apply`. On by default in an interactive terminal: `bld outdated` opens the picker, `--apply` or `--markdown` turn it off (an explicit `-i` next to them brings it back, `--interactive false` turns it off). Without a terminal (CI, redirected input) a bare `bld outdated` prints the report, and an explicit `-i` fails instead of prompting into the void.

  Keys: **up/down** move, **space** toggles the row (or the whole family on a group line), **left/right** move the package between the versions the feeds offer for it — highest patch, highest minor, highest major — or, on a group line, cap the whole family at a bump class (the line shows the class and the arrows that still do something; a package with nothing at or below that class is unchecked, and checked again once the cap admits it), **a**/**n** select all or none, **p** sets or clears a persistent "no major" policy for the package (or the family's pattern on a prefix group line, see *Package policies* below), **enter** confirms, **esc** (or **q**, or Ctrl+C) cancels without writing anything. **k**/**j**/**h**/**l** work like the arrow keys. `--max-bump` only decides where each row *starts*; anything the cap held back is in the list too, unchecked, one keypress away.
- `--group-by <prefix|bump|none>` — How `--interactive` groups the list: `prefix` (longest common package id prefix, the default), `bump` (patch/minor/major) or `none` (one flat list). Toggling a group line takes its packages with it, so a patch day is one keystroke per family. Passing the option explicitly also groups the report table (and adds a `Group` column to `--markdown`); without it the report is unchanged.
- `--group-depth <n>` — Maximum prefix length in dot-separated segments for `--group-by prefix`. Default: `2`, so `Microsoft.Extensions.*` is a group but `Microsoft.Extensions.Logging.*` is not.
- `--group-min <n>` — Smallest number of packages a prefix group must have. Default: `2`. Packages left over land in `(other)`.
- `--preselect <all|no-major|patch|none>` — Which rows `--interactive` starts out with a check mark on. Default: `all`, as before. Each row shows its bump class colored (green `patch`, yellow `minor`, red `MAJOR`), so `no-major` makes "no breaking updates today" one keystroke per exception.
- `--max-bump <major|minor|patch>` — Largest version step to propose, relative to the version a package is pinned at now: `major` (no cap, the default), `minor` (same major, so no breaking change per SemVer) or `patch` (same major and minor).
- `--max-bump-for "<pattern>=<major|minor|patch>"` — Override `--max-bump` for the packages matching a pattern. Same wildcard syntax as `--package`, may be repeated, accepts `;`-separated lists; the most specific matching pattern wins and ties go to the one given last.
- `--package <pattern>`, `-p` — Only consider packages whose id matches one of these patterns. Supports `*` wildcards, is case-insensitive, may be repeated, and accepts `;`-separated lists. Default: all packages.
- `--exclude <pattern>` — Skip packages whose id matches one of these patterns. Same syntax as `--package` and applied after it.
- `--allow-conflicts` — Update packages even when a dependency they require stays at a version that does not satisfy their declared range. Without this, such packages are held back.
- `--verify-restore` — After `--apply`, run `dotnet restore` on the input and fail the command when NuGet reports errors.
- `--source <name|url>` — Package source(s) to query: the name of a source in `nuget.config` or a v3 feed URL. May be repeated. Overrides the configuration, including package source mapping.
- `--ignore-source-mapping` — Query every enabled source for every package instead of honoring the `packageSourceMapping` section.
- `--ignore-policy` — Do not apply the saved package policies for this run. `--max-bump-for` still applies, and policies set in the picker are still saved.
- `--eval-cache` — Skip the MSBuild evaluation of a project configuration when nothing that fed its last evaluation has changed. An entry stores the extracted package and project references together with a SHA-256 of the project file and every import outside the SDK (`Directory.Build.props`, `Directory.Packages.props`, restore-generated props, package build files); the key also covers the global properties, the MSBuild version and which `Directory.Build.*`/`Directory.Packages.props` files exist between the project and the root, so a newly added one invalidates the entry. Entries live under `$BLD_HOME/cache/eval` (default: `%LOCALAPPDATA%\bld` on Windows, `~/.local/share/bld` on Linux) and are safe to delete. Opt-in because of what it cannot see: MSBuild properties coming from environment variables, `Exists()` conditions on files that are not imported, and changes inside the SDK or a Visual Studio installation at the same version. The run reports how many configurations came from the cache.

**Item types.** Besides `PackageReference` (inline, `VersionOverride`, or centrally managed), `outdated` checks `GlobalPackageReference` entries in `Directory.Packages.props` (updated in place there) and `PackageDownload` items (compared by their highest bracketed version, updated as `[x.y.z]`, and exempt from the TFM check because a download is never referenced). A `PackageVersion` that only a `GlobalPackageReference` uses is not an orphan.

**Transitive pins.** With `CentralPackageTransitivePinningEnabled`, a `PackageVersion` without a `PackageReference` sets the version of a package the projects only get transitively, and restore fails with NU1109 when a dependency needs a newer one. Such entries are checked and updated like referenced packages (same caps, policies, `--package`/`--exclude`, and the TFM check against every project that sees the pin), so `OpenTelemetry.Api` moves together with the `OpenTelemetry.*` packages that require it. They are not orphans. Without the property an unreferenced entry has no effect on restore and stays an orphan.

**Package policies.** A policy is a persistent `--max-bump-for`: a rule like "MassTransit* at most minor" that every `outdated` run applies without further options, so a package you never want lifted across a major does not have to be excluded by hand each time. Rules live in `policy.json` under `$BLD_HOME` (default: `%LOCALAPPDATA%\bld` on Windows, `~/.local/share/bld` on Linux):

```json
{
  "Rules": [
    { "Match": "MassTransit*", "MaxBump": "minor", "Reason": "v9 changes license", "Since": "2026-09-18" }
  ]
}
```

`Match` uses the `--package` wildcard syntax; the most specific rule wins, ties go to the later one. A policy can only tighten a run, never loosen it: the effective cap is the more restrictive of the rule and `--max-bump`, so a saved "MassTransit* at most minor" still holds under `--max-bump major` but cannot lift a `--max-bump patch` run back to minor. `--max-bump-for` overrides both; `--max-bump-for "MassTransit*=major"` or `--ignore-policy` is the only way to loosen a policy. In `--interactive`, **p** on a package row saves a "no major" rule for that package id and moves the row down to its highest minor or patch (a package with nothing below its major leaves the selection); on a prefix group line the rule is the family's pattern, so it also covers members that are not outdated today. **p** on a row that already has a rule removes that rule, including from every other row the same pattern covered. The file is written as soon as the picker is confirmed. Held versions are reported with their source (`2 by --max-bump minor, 1 by policy`), and `-v Info` names the rule and reason per package. Rules for packages that are not outdated right now can be removed by editing the file.

**Undoing a run.** Every `--apply` (and `--interactive`, and `tfm --update-packages`) that changes a file records what it wrote — file, package, value before and after, one entry per element — under `$BLD_HOME/history/<hash of the input>/`, newest 20 runs per input. `bld outdated undo [<root>]` takes the newest run back: it prints a table of what it would revert, asks once, writes, and drops the reverted edits from the record so a second `undo` pops the run before it. A value that no longer reads as the run left it — changed by hand, or by a later run — is skipped and named, never overwritten; when a later recorded run wrote it, the message says which one to undo first. Only bld's own edits are covered: policies, the target framework change from `tfm`, and anything you changed yourself are out of scope, and there is no redo.

- `--list` — Show the recorded runs for this input, newest first, and exit.
- `--run <n>` — Revert run `n` from `--list` instead of the newest.
- `--package <pattern>`, `-p` / `--exclude <pattern>` — Revert only part of a run; same syntax as on `outdated`. What is not reverted stays recorded.
- `--interactive`, `-i` — Pick from a grouped list like the update picker: one row per package showing `now -> back to`, **space** toggles, **a**/**n** all or none, **enter** reverts, **esc** cancels. Packages that changed since are shown greyed and cannot be picked. Prints the `--yes` line that repeats the choice, with `-p` for each package when only part of the run was picked.
- `--yes`, `-y` — Skip the confirmation; required without an interactive terminal.
- `--verify-restore` — Run `dotnet restore` after reverting and fail on NuGet errors.

```powershell
bld outdated undo                       # revert the last run on the current directory
bld outdated undo MyRepo.slnx --list
bld outdated undo MyRepo.slnx -p "MassTransit*" --yes
bld outdated undo MyRepo.slnx -i
```

**Package sources.** `outdated` reads the `nuget.config` hierarchy as NuGet does, starting from the directory of the input (repo config, user config, machine config): enabled sources, `packageSourceMapping`, and `packageSourceCredentials` (clear-text or `%ENV_VAR%` references; credentials are sent as Basic auth, which is what Azure Artifacts and GitHub Packages expect for a PAT). Each source's service index is fetched once to find its registration endpoint. When several sources may serve a package, the highest version wins. A source that is unreachable, a v2 feed, or a local directory is skipped for the run with a warning. A package that source mapping assigns to no source is skipped with a warning and does not affect the exit code. Without any configured source, nuget.org is used.

Examples:

```powershell
bld outdated --root C:\src\MyRepo --prerelease
bld outdated --root C:\src\MyRepo --source internal --source nuget.org
bld outdated --root C:\src\MyRepo --max-bump minor --apply
bld outdated --root C:\src\MyRepo -p "Serilog.*" -p "xunit*" --exclude "Serilog.Sinks.Seq" --max-bump minor --apply
bld outdated MyRepo.slnx --apply --max-bump minor --max-bump-for "Microsoft.Extensions.*=patch" --max-bump-for "Serilog*=major"
```

The **held** column names the newest version that `--max-bump` refused, so a capped run does not read as "up to date". A package that has nothing but a held-back version is listed with `current` equal to `latest`, and `--apply` leaves it untouched. In `--interactive` it is a row like any other, unchecked, reachable with **left/right** — so capping the run at `minor` and still taking one specific major is a keypress, not a second run.

Every version the picker offers has passed the same listing, prerelease and target framework checks as the default target, because one lookup per package collects the highest compatible version in each bump class instead of stopping at the first usable one.

After the selection is settled, `--interactive` prints the command line that reproduces it without any prompt — a fully selected prefix group collapses into a single `-p "<prefix>.*"`, and any target above the cap becomes a `--max-bump-for <id>=<level>`. It reproduces the *selection*, not necessarily the result: a later run can see newer versions than this one did.

Before writing, the command checks the packages it is about to update in both directions: a package whose new version requires a dependency at a version it will not end up at is held back, and so is a package whose new version falls outside the range that another reference staying where it is declares on it (`A 9.0.1 breaks Q 3.1.0, which requires A [8.0.0, 9.0.0)`). In `--interactive` the second case offers to include the blocking package's own update instead. The check is a heuristic that sees **direct references only**: transitive chains are outside its reach, and a pinned version the feed no longer lists has no manifest to check, so `--verify-restore` is the only complete answer. Held-back packages are a normal outcome and do not change the exit code; failures to analyze a project, look up a package, or restore do.

### containerize (BETA)

- `--list`, `-l` — Show file paths only. Default: `false`.
- `--projects` — Scan for SDK-style container projects. Default: `false`.
- `--all`, `-a` — Scan Dockerfiles and container projects together.
- `--migrate`, `-m` — Migrate each Dockerfile to SDK container properties on the project it builds. Prints the `PropertyGroup`/`ItemGroup` it would add per Dockerfile; nothing is written without `--apply`. With a solution as the root, only the Dockerfiles below its directory that build one of its projects. Needs no MSBuild evaluation.
- `--apply` — With `--migrate`, write the properties into the project files. The file's indentation, line endings and BOM are kept; the new groups are appended before `</Project>` under a comment naming the Dockerfile.
- `--delete-dockerfile` — With `--migrate --apply`, delete the migrated Dockerfile and strip the Visual Studio container-tools leftovers from the project: the `Docker*` properties (`DockerDefaultTargetOS`, `DockerfileContext`, ...), the `Microsoft.VisualStudio.Azure.Containers.Tools.Targets` package reference and a `<None Include="Dockerfile" />` item. Without it the Dockerfile stays and those settings are only reported.
- `--allow-unsupported` (old name: `--force`, still accepted) — With `--migrate`, migrate a Dockerfile whose runtime image has instructions the SDK cannot express (see below). They are listed and dropped.
- `--run-as-root` — With `--migrate`, write `ContainerUser=root` for every Dockerfile without `USER` instead of asking (see the `USER` row below).
- `--validate` — Check the SDK container settings every project under the root carries (projects without any are not listed) and, with `--apply`, rewrite the findings that have an exact equivalent. See **Validation** below.
- `--enable`, `-e` — Enable SDK container publishing for the apps under the root that have no container settings yet, so `dotnet publish /t:PublishContainer` builds their image. See **Enabling** below. Dry run unless `--apply` is given.
- `--family <name>` — With `--enable`, the `ContainerFamily`: the variant of the image the SDK picks (`alpine`, `noble`, `noble-chiseled`, `noble-chiseled-extra`, `azurelinux3.0`, `azurelinux3.0-distroless`, `azurelinux3.0-distroless-extra`; another tag suffix is written as given, with a warning), or `default` for the SDK's Debian image.
- `--rid <rid>` — With `--enable`, the runtime identifier of the image: one (`linux-arm64`, `linux-musl-x64` for alpine) becomes `ContainerRuntimeIdentifier`; several, repeated or `;`-separated, become `ContainerRuntimeIdentifiers`, one multi-platform image, with `RuntimeIdentifiers` written into each app to cover them when it does not already.
- `--registry <host>` — With `--enable`, the `ContainerRegistry` to push to; an empty value means none, the image goes to the local daemon.
- `--image-tags <tags>` — With `--enable`, the `ContainerImageTags` (`;`-separated, `$(Version)` allowed); an empty value means the SDK's `latest`.
- `--build-props` — With `--enable`, write the shared settings (family, platform, registry, tags) into `Directory.Build.props` instead of each app: the one the projects import, or a new one in the root. Without `-i` the settings go into each app unless this is given; with `-i` it is asked.
- `--interactive`, `-i` — With `--migrate`, `--validate` or `--enable`, ask instead of `--apply`: each Dockerfile's plan is shown, then whether to migrate it anyway when it has instructions the SDK cannot express (default no), whether to write the settings (default yes) and whether to delete the Dockerfile and the Visual Studio container-tools settings (default no; `--delete-dockerfile` answers yes for all). Each fixable validation finding is asked for (default yes). With `--enable`, the settings all apps share are asked once up front, each starting at its default: the image family from a list, the platform from another (the SDK's default, one runtime identifier, or several for a multi-platform image), the registry and the image tags as text, and whether they go to `Directory.Build.props` (default yes for more than one app or an existing file); `--family`, `--rid`, `--registry`, `--image-tags` and `--build-props` answer those for all. The answers are saved as the defaults for the next run (see **Enabling**). Then each app is asked for (default yes). Answers are written immediately; a non-interactive terminal is an error, and so is combining it with `--markdown`. `--apply`, `--delete-dockerfile`, `--allow-unsupported`, `--run-as-root`, `--family`, `--rid`, `--registry`, `--image-tags` and `--build-props` given without their mode warn that they have no effect.

Examples:

```powershell
bld containerize --root C:\src\MyRepo --all --depth 5
bld containerize --migrate --root C:\src\MyRepo
bld containerize --migrate --apply --delete-dockerfile src\Api\Api.csproj
bld containerize --migrate -i src
bld containerize --validate --apply src\Api\Api.csproj
bld containerize --validate -i
bld containerize --enable src
bld containerize --enable -i src
bld containerize --enable --apply --build-props --family noble-chiseled --rid linux-x64 --rid linux-arm64 --registry ghcr.io src
```

**Enabling.** `--enable` is for the app that has never had a Dockerfile: the SDK can publish it as an image once `EnableSdkContainerSupport` is set, and derives the base image from the target framework, the ports from `ASPNETCORE_HTTP_PORTS`, the user and the entrypoint on its own. The settings every app in a repo shares have no default worth guessing, so they are what `--enable` takes or asks for: the image family (`ContainerFamily`: Debian by default, or Alpine, Ubuntu, Ubuntu chiseled, Azure Linux, each plain or distroless, with or without ICU), the platform (`ContainerRuntimeIdentifier`, or `ContainerRuntimeIdentifiers` for one multi-platform image), the registry (`ContainerRegistry`) and the tags (`ContainerImageTags`). Their defaults come from three places, each overriding the one before: your last interactive answers, saved in `container.json` under `$BLD_HOME` (default: `%LOCALAPPDATA%\bld` on Windows, `~/.local/share/bld` on Linux), then what the `Directory.Build.props` the projects import already sets, then the options. `-i` asks for each of them once, the default first in the list or filled in, and saves the answers as the new defaults. With `--build-props`, or on the question `-i` asks, the shared settings go into `Directory.Build.props` (the one the projects import, found upwards from the root, or a new one in the root; a value it already sets unconditioned is replaced in place, the rest are appended), and each app only gets `EnableSdkContainerSupport`; an app with a `Directory.Build.props` of its own that does not import the shared one gets the settings itself, as do all apps without `--build-props`. A value an app already inherits is not written again. A project is listed with the reason when it cannot be enabled: a library, a test project, a desktop app, a Blazor WebAssembly app, a project that already has container settings (`--validate` is for those) or one that targets .NET 5 or .NET Framework. The dry run shows what the props file and each app would get; `--apply` writes it under a comment before `</Project>` in the file's own layout, and `-i` asks per app; the props file is written before the first app that needs it, so a run that enables nothing leaves it alone. Notes point out what the choices imply: Alpine images need `linux-musl-*` runtime identifiers and the other families glibc ones, a multi-platform image needs `RuntimeIdentifiers` in the app (written when missing), a self-contained or AOT app needs `-r <rid>` at publish time (`ContainerRuntimeIdentifier` only picks the image's platform), a multi-targeting project needs `-f`, and a `.NET 6`/`7` target is out of support and needs the .NET 8 SDK to publish containers without the `Microsoft.NET.Build.Containers` package. A Dockerfile next to the project is noted too, since `--migrate` would carry its settings over instead.

**Validation.** The project file is read as XML, so a value that comes from `Directory.Build.props` or an import is unknown and left alone; a conditioned setting is reported but never rewritten. Findings with a fix are written by `--apply`; the rest need a decision.

| Finding | Fix with `--apply` |
|---|---|
| `ContainerBaseImage` is exactly the image the SDK computes for the project (`aspnet:8.0` on a Web SDK `net8.0` project) | removed — unless `ContainerFamily` is set too, since removing the pin would activate it |
| `ContainerBaseImage` is a family variant of that image (`runtime-deps:10.0-azurelinux3.0-distroless-extra` on an AOT `net10.0` project) | replaced by `ContainerFamily` (`azurelinux3.0-distroless-extra`); removed when `ContainerFamily` already says the same |
| either of those with a platform suffix (`-amd64`, `-arm64v8`, `-arm32v7`) | reported — `ContainerFamily` cannot carry the platform, so without the pin the image follows the `RuntimeIdentifier` (the building machine's architecture by default); `ContainerRuntimeIdentifier` pins it |
| `ContainerBaseImage` pins another repository or version than the SDK would pick; `ContainerFamily` next to a `ContainerBaseImage` (ignored by the SDK) | reported |
| `ContainerImageName` (obsolete, `CONTAINER003`) | renamed to `ContainerRepository`; removed when equal to an existing one; reported when it overrides a different one |
| `ContainerEntrypoint`/`ContainerEntrypointArgs` (deprecated since .NET 8) | renamed to `ContainerAppCommand`/`ContainerAppCommandArgs` with `ContainerAppCommandInstruction=Entrypoint` when the instruction is `None` (the same ENTRYPOINT and CMD); reported otherwise, since the SDK's app command is the CMD behind such an entrypoint and the rename would drop it |
| `ContainerWorkingDirectory` `/app` | removed (the SDK default) |
| an element with the `Container` prefix the SDK does not read (`ContainerImage`) | reported |
| `ContainerAppCommandInstruction`, `ContainerImageFormat`, `LocalRegistry` outside their allowed values; a tag or `ContainerRepository` the registry would reject; `ContainerImageTag` holding a list or set next to `ContainerImageTags`; a `ContainerPort` that is not a port or not `tcp`/`udp`; `ContainerRuntimeIdentifiers` not a subset of `RuntimeIdentifiers` | reported |

**Migration.** The runtime image is the last stage plus every stage it derives `FROM`, folded in order the way Docker layers them; the build stages are what `dotnet publish /t:PublishContainer` replaces. `ARG` defaults and `ENV` values are substituted (`$X`, `${X}`, `${X:-default}`); a build arg without a default is left as written and reported. The project is the one the Dockerfile publishes, failing that the one it builds, the one whose dll the `ENTRYPOINT` runs, the only `.csproj` it mentions, or the only `.csproj` next to it. A project that already has any SDK container setting (`ContainerBaseImage`, `ContainerFamily`, `ContainerRepository`, `ContainerImageTag(s)`, `ContainerRegistry`, `ContainerRuntimeIdentifier(s)`, `ContainerArchiveOutputPath`, `LocalRegistry`, `ContainerUser`, `ContainerPort` items, ...) is skipped.

| Dockerfile | Project |
|---|---|
| `FROM` of the runtime stage | `ContainerBaseImage` — omitted when it is exactly the image the SDK computes for the project (`aspnet` for the Web SDK, `runtime` otherwise, `runtime-deps` when self-contained or AOT, tagged with the target framework's version), so the image follows a later `tfm` migration instead of pinning the old runtime. A variant of that image (`aspnet:8.0-alpine`, `8.0-noble-chiseled`) becomes `ContainerFamily` (`alpine`, `noble-chiseled`), which the SDK appends to the tag it computes, so the variant stays and the version still follows the target framework. Windows tags (`nanoserver`, `windowsservercore`) stay an explicit `ContainerBaseImage` |
| `EXPOSE 8080`, `EXPOSE 53/udp` | `ContainerPort` (`Type` only for non-tcp) |
| `ENV`, `LABEL`, `MAINTAINER` | `ContainerEnvironmentVariable`, `ContainerLabel` |
| `WORKDIR` | `ContainerWorkingDirectory` — omitted for the SDK default `/app` |
| `USER` | `ContainerUser` |
| `USER $APP_UID` | nothing: `APP_UID` is an environment variable of the Microsoft base images, never set in the Dockerfile, and names the SDK's default non-root `app` user; a note says so |
| no `USER` | the image ran as root, while the SDK runs .NET 8+ Microsoft images as the non-root `app` user. A run that writes (`--apply`, `-i`) asks per Dockerfile whether to keep root (default no) and writes `ContainerUser=root` on yes; `--run-as-root` answers yes for all, and without a terminal the SDK default is kept and noted. A dry run asks nothing and notes that `--apply` would ask |
| `RUN`/`COPY`/`ADD` with a heredoc (`<<EOF`, `<<-EOF`, `<<"EOF"`) | the body up to the terminator is skipped, so nothing in it is read as an instruction; the instruction itself is treated as usual (a `RUN` heredoc is **not migrated**) |
| `ENTRYPOINT ["dotnet", "App.dll"]` or `["./App"]` | nothing: that is the SDK's default app command |
| other `ENTRYPOINT` | `ContainerAppCommand` items (shell form becomes `/bin/sh -c ...`) with `ContainerAppCommandInstruction=Entrypoint`, and `CMD` as `ContainerDefaultArgs`: the SDK makes the app command the `ENTRYPOINT` and the default args the `CMD`. The deprecated `ContainerEntrypoint` items are not written |
| `CMD` without `ENTRYPOINT` | `ContainerDefaultArgs` with `ContainerAppCommandInstruction=None`, unless it is the default app command: the image has no `ENTRYPOINT` and `CMD` stays overridable |
| `COPY --from=<build stage> <publish output> .` | nothing: the SDK publishes into the image itself |
| `RUN`, `ADD`, `VOLUME`, `HEALTHCHECK`, `SHELL`, `STOPSIGNAL`, `ONBUILD` in the runtime image, `COPY` from the build context, `COPY --from` of anything but a stage's `dotnet publish`/`build` output | **not migrated**: listed per Dockerfile and blocks it unless `--allow-unsupported` |

`EnableSdkContainerSupport=true` is always written (console projects on older SDKs need it). Extra `dotnet publish` arguments in the Dockerfile (`-r linux-musl-x64`, `/p:...`) and build-stage `RUN` lines that install tooling are reported as notes, since the SDK now builds on the host. Two Dockerfiles for one project migrate the first (alphabetically) and skip the second. The exit code is 1 only when a project file could not be written.

### build-props (BETA)

- `--list`, `-l` — Only list imported `Directory.Build.props` files as a tree, without property contents. Default: `false`.
- `--properties` — Comma-separated properties to trace (e.g. `TargetFramework,Nullable`); when set, only these are shown.
- `--no-overridden` — Hide properties that originate from `Directory.Build.props` but are overridden later in evaluation. Default: `false`.

Example:

```powershell
bld build-props --root C:\src\MyRepo --properties TargetFramework,LangVersion
```

## Typical Workflows

- Generate a deletion script for inspection:
	```powershell
	bld clean --root C:\src\MyRepo --depth 3 -o clean.cmd
	```
- Preview disk impact only:
	```powershell
	bld stats --root MySolution.sln --obj --non-current
	```
- Audit NuGet usage across solutions:
	```powershell
	bld nuget --root C:\src\MyRepo --aggregate --show-projects
	```
- List Dockerfiles without parsing:
	```powershell
	bld containerize --root . --list
	```

## Notes & Caveats

- MSBuild evaluation happens in-process; evaluation failures are reported but do not abort the run.
- Auto-resolving MSBuild toolsets may require Visual Studio or the .NET SDK to be installed.
- Beta commands surface rich diagnostics but are still evolving; file issues with exact command lines and logs when something looks off.

## Detailed internals (clean & stats)

- **Discovery pipeline**: `SlnScanner` finds solutions under `--root`/`--depth`, `SlnParser` enumerates project configs, and `ProjParser` evaluates MSBuild properties (OutDir, BaseIntermediateOutputPath, TFMs). `VSToolsPath` is resolved automatically unless `--novstoolspath` is specified.
- **Marking logic**: `MarkDeleteProcessor` collects bin/obj candidates, deduplicates directories shared across configurations, and refuses to touch paths that look like project roots or nested solutions. When `--non-current` is set, TFM directories matching the project’s declared TFMs are skipped, in `obj/<Configuration>/<tfm>` as well as `bin`, and publish, package and `TestResults` are not marked at all. A project built with `AppendTargetFrameworkToOutputPath=false` and a `RuntimeIdentifier` (`bin/<Configuration>/<rid>/`) is recognized as a RID directory under a configuration directory. After a marked directory is deleted, the parents it emptied are removed up to, not including, the `bin`/`obj` or `artifacts/<kind>/<project>` root; the project directory is never touched. Sizes are measured once, shared by the picker, the script preview and the stats table, and never follow symlinks or junctions. Projects with `UseArtifactsOutput=true` are handled through `artifacts/bin/<project>/`, where every subdirectory named `<config>[_<tfm>][_<rid>]` is a candidate. With `--publish`, `PublishDir` and `PackageOutputPath` are added in a second pass and dropped when they already sit inside a marked build-output directory (the default case). An `OutDir` that matches none of the known layouts is reported as a warning instead of being skipped silently.
- **Stats vs clean**:
  - `stats` hands results to `MarkDeleteResultStatsProcessor`, which enumerates files (depth-limited) to compute counts and KiB/MiB totals without creating any output files.
  - `clean` hands results to either `MarkDeleteResultDeleteProcessor` (the picker and `--delete`) or `MarkDeleteResultBatchFileProcessor` when only `--output-file` is set. The batch processor writes platform-specific scripts (respecting `--output-file`) and prints a table. The delete processor prompts per directory unless `--force` is used.
- **Safety rails**: depth defaults to 3, `--force` requires an explicit `--root`, and the tool stops silently when nothing is marked. Errors are aggregated via `ErrorSink` and printed after processing.
- **Other commands** reuse the same MSBuild initialization and scanning primitives, layering command-specific processors (NuGet analysis, TFM migration with NuGet metadata checks, CPM rewrite helpers, outdated package lookups, and Dockerfile/project scanners).

---

`bld` is developed for repositories that accumulate large volumes of build output. Review scripts before executing deletions, especially when using `--delete`.
