#!/usr/bin/env dotnet
// Task runner for MeteoStation
// Usage: dotnet run Build.cs <command> [args]

#:property PublishAot=true

#nullable enable

using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

var repoRoot = RepoRoot();
var solutionPath = Path.Combine(repoRoot, "MeteoStation.slnx");
var coverageOutputDirectory = Path.Combine(repoRoot, "artifacts", "TestResults");
var appProject = Path.Combine("src", "App", "MeteoStation.Host", "MeteoStation.Host.csproj");
var command = args.FirstOrDefault()?.ToLowerInvariant() ?? "help";
var commandArgs = args.Skip(1).ToArray();

switch (command)
{
    case "build":
        var buildConfig = commandArgs.FirstOrDefault(a => !a.StartsWith('-')) ?? "Debug";
        await RunAsync("dotnet", ["build", solutionPath, "-c", buildConfig], repoRoot);
        return 0;

    case "test":
        await RunAsync("dotnet", ["test", solutionPath, .. commandArgs], repoRoot);
        return 0;

    case "coverage":
        Directory.CreateDirectory(coverageOutputDirectory);
        await RunAsync(
            "dotnet",
            [
                "test",
                solutionPath,
                "-c",
                "Release",
                "--coverage",
                "--coverage-output-format",
                "cobertura",
                "--coverage-output",
                "coverage.cobertura.xml",
                "--timeout",
                "10m",
            ],
            repoRoot
        );
        CopyCoverageFiles(repoRoot, coverageOutputDirectory);
        return 0;

    case "github-version":
        WriteGitHubVersion(commandArgs);
        return 0;

    case "run":
        var runConfig = commandArgs.Length > 0 && !commandArgs[0].StartsWith('-') ? commandArgs[0] : "Debug";
        var appArgs =
            commandArgs.Length > 0 && !commandArgs[0].StartsWith('-') ? commandArgs.Skip(1).ToArray() : commandArgs;
        await RunAsync("dotnet", ["run", "--project", appProject, "-c", runConfig, .. appArgs], repoRoot);
        return 0;

    case "start":
        var startRid = commandArgs.FirstOrDefault(a => !a.StartsWith('-')) ?? RuntimeInformation.RuntimeIdentifier;
        var startArgs = commandArgs.Where(a => a != startRid).ToArray();
        var publishDir = Path.Combine(repoRoot, "publish", startRid);
        var exeName = ExecutableNameForRid(startRid);
        var exePath = Path.Combine(publishDir, exeName);

        Console.WriteLine("Publishing Native AOT application before start...");
        await PublishAsync([startRid, "Release"]);

        if (!File.Exists(exePath))
        {
            throw new FileNotFoundException($"Published executable not found at '{exePath}'.");
        }

        Console.WriteLine($"Starting published application: {exePath}");
        await RunAsync(exePath, startArgs, publishDir);
        return 0;

    case "project":
        if (commandArgs.Length == 0)
            throw new InvalidOperationException("Specify a project path or project file name.");
        var projectPath = ResolveProject(commandArgs[0], repoRoot);
        await RunAsync("dotnet", ["run", "--project", projectPath, .. commandArgs.Skip(1)], repoRoot);
        return 0;

    case "publish":
        await PublishAsync(commandArgs);
        return 0;

    case "publishaot":
        await PublishAsync(commandArgs);
        return 0;

    case "format":
        await FormatAsync(commandArgs);
        return 0;

    case "create-release":
        await CreateReleaseAsync(commandArgs);
        return 0;

    case "clean":
        DeleteIfPresent(Path.Combine(repoRoot, "artifacts"));
        DeleteIfPresent(Path.Combine(repoRoot, "publish"));
        await RunAsync("dotnet", ["clean", solutionPath], repoRoot);
        return 0;

    default:
        Help();
        return 0;
}

async Task PublishAsync(string[] arguments)
{
    var nextArgumentIndex = 0;
    var rid =
        arguments.ElementAtOrDefault(nextArgumentIndex) is { } ridArg && !ridArg.StartsWith('-')
            ? arguments[nextArgumentIndex++]
            : RuntimeInformation.RuntimeIdentifier;
    var publishConfig =
        arguments.ElementAtOrDefault(nextArgumentIndex) is { } configArg && !configArg.StartsWith('-')
            ? arguments[nextArgumentIndex++]
            : "Release";
    var extraPublishArgs = arguments.Skip(nextArgumentIndex).ToArray();
    string outputDirectory = ResolvePublishOutputDirectory(extraPublishArgs, rid);
    CleanPublishOutputDirectory(outputDirectory);

    List<string> publishArgs = ["publish", appProject, "-c", publishConfig, "-r", rid];
    if (!HasExplicitOutput(extraPublishArgs))
    {
        publishArgs.Add("-o");
        publishArgs.Add(Path.Combine("publish", rid));
    }
    publishArgs.Add("-p:PublishAot=true");

    publishArgs.AddRange(extraPublishArgs);
    await RunAsync("dotnet", publishArgs, repoRoot);
}

string ResolvePublishOutputDirectory(string[] publishArguments, string rid)
{
    for (int argumentIndex = 0; argumentIndex < publishArguments.Length; argumentIndex++)
    {
        string argument = publishArguments[argumentIndex];
        if (
            string.Equals(argument, "-o", StringComparison.OrdinalIgnoreCase)
            || string.Equals(argument, "--output", StringComparison.OrdinalIgnoreCase)
        )
        {
            string? outputPath = publishArguments.ElementAtOrDefault(argumentIndex + 1);
            if (string.IsNullOrWhiteSpace(outputPath))
            {
                throw new InvalidOperationException($"Publish output argument '{argument}' requires a path.");
            }

            return ResolvePath(outputPath);
        }

        const string outputPrefix = "--output=";
        if (argument.StartsWith(outputPrefix, StringComparison.OrdinalIgnoreCase))
        {
            string outputPath = argument[outputPrefix.Length..];
            if (string.IsNullOrWhiteSpace(outputPath))
            {
                throw new InvalidOperationException("Publish output argument '--output=' requires a path.");
            }

            return ResolvePath(outputPath);
        }
    }

    return Path.Combine(repoRoot, "publish", rid);
}

static bool HasExplicitOutput(string[] publishArguments) =>
    publishArguments.Any(static argument =>
        string.Equals(argument, "-o", StringComparison.OrdinalIgnoreCase)
        || string.Equals(argument, "--output", StringComparison.OrdinalIgnoreCase)
        || argument.StartsWith("--output=", StringComparison.OrdinalIgnoreCase)
    );

static string ExecutableNameForRid(string rid) =>
    rid.StartsWith("win-", StringComparison.OrdinalIgnoreCase) ? "MeteoStation.Host.exe" : "MeteoStation.Host";

string ResolvePath(string path) => Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(repoRoot, path));

void CleanPublishOutputDirectory(string outputDirectory)
{
    if (
        !IsChildPathOf(outputDirectory, Path.Combine(repoRoot, "publish"))
        && !IsChildPathOf(outputDirectory, Path.Combine(repoRoot, "artifacts"))
    )
    {
        Console.WriteLine($"Skipping publish output cleanup outside repo publish/artifacts folders: {outputDirectory}");
        return;
    }

    DeleteIfPresent(outputDirectory);
}

void WriteGitHubVersion(string[] arguments)
{
    string requestedVersion = arguments.ElementAtOrDefault(0) ?? string.Empty;
    string runNumber = arguments.ElementAtOrDefault(1) ?? "0";
    string version = string.IsNullOrWhiteSpace(requestedVersion)
        ? string.Create(CultureInfo.InvariantCulture, $"0.0.0-ci.{runNumber}")
        : requestedVersion.Trim();

    string? outputPath = Environment.GetEnvironmentVariable("GITHUB_OUTPUT");
    if (!string.IsNullOrWhiteSpace(outputPath))
    {
        File.AppendAllText(outputPath, $"version={version}{Environment.NewLine}");
    }

    Console.WriteLine($"version={version}");
}

async Task CreateReleaseAsync(string[] arguments)
{
    string version =
        arguments.ElementAtOrDefault(0) ?? throw new InvalidOperationException("Specify a version for create-release.");
    string artifactRoot = ResolvePath(arguments.ElementAtOrDefault(1) ?? "release-artifacts");
    if (!Directory.Exists(artifactRoot))
    {
        throw new DirectoryNotFoundException($"Release artifact directory not found: {artifactRoot}");
    }

    string tag = version.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? version : $"v{version}";
    string[] zipFiles = PackageReleaseArtifacts(artifactRoot);
    if (zipFiles.Length == 0)
    {
        throw new InvalidOperationException($"No release artifact directories found under '{artifactRoot}'.");
    }

    await RunAsync("gh", ["release", "create", tag, .. zipFiles, "--title", tag, "--generate-notes"], repoRoot);
}

async Task FormatAsync(string[] arguments)
{
    var verify = arguments.Length > 0 && string.Equals(arguments[0], "check", StringComparison.OrdinalIgnoreCase);
    await RunAsync("dotnet", ["tool", "restore"], repoRoot);
    await RunAsync(
        "dotnet",
        verify ? ["tool", "run", "csharpier", "--", "check", "."] : ["tool", "run", "csharpier", "--", "format", "."],
        repoRoot
    );

    string[] extraFormatArgs = verify ? ["--no-restore", "--verify-no-changes"] : ["--no-restore"];
    var solutionRelativePath = NormalizeRelativePath(Path.GetRelativePath(repoRoot, solutionPath));
    await RunAsync("dotnet", ["format", "style", solutionRelativePath, .. extraFormatArgs], repoRoot);
    await RunAsync("dotnet", ["format", "analyzers", solutionRelativePath, .. extraFormatArgs], repoRoot);
}

void Help()
{
    Console.WriteLine(
        @"Usage: dotnet run Build.cs <command> [args]
       dotnet run Build.cs -- <command> [args]   (use -- when forwarding option-style args)

Commands:
    build [config]                  Build the solution (default: Debug)
    test [args]                     Run solution tests with forwarded dotnet test args
    coverage                        Collect Cobertura coverage into artifacts/TestResults/
    run [config] [-- args]          Run the application (default: Debug)
    project <csproj> [args]         Run any project by path or project file name
    publish [rid] [config] [args]   Publish the app with Native AOT enabled
    publishaot [rid] [config] [args] Alias for publish
    github-version [version] [run]   Write CI version to GITHUB_OUTPUT
    create-release <version> [dir]   Zip downloaded artifacts and create a GitHub release
    start [rid] [-- args]           Publish Native AOT, then start the application binary
    format [check]                  Run CSharpier plus dotnet format style/analyzers
    clean                           Delete artifacts and publish output, then clean the solution
    help                            Show this command list"
    );
}

static string ResolveProject(string projectArgument, string repoRoot)
{
    var directPath = Path.IsPathRooted(projectArgument)
        ? projectArgument
        : Path.GetFullPath(Path.Combine(repoRoot, projectArgument));

    if (File.Exists(directPath))
        return directPath;

    var matches = ProjectFiles(repoRoot)
        .Where(path => string.Equals(Path.GetFileName(path), projectArgument, StringComparison.OrdinalIgnoreCase))
        .Concat(
            ProjectFiles(repoRoot)
                .Where(path =>
                    string.Equals(
                        Path.GetFileNameWithoutExtension(path),
                        projectArgument,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
        )
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    return matches.Length switch
    {
        1 => matches[0],
        0 => throw new FileNotFoundException($"Could not find project '{projectArgument}'."),
        _ => throw new InvalidOperationException(
            $"Project '{projectArgument}' is ambiguous: {string.Join(", ", matches.Select(Path.GetFileName))}"
        ),
    };
}

static void DeleteIfPresent(string path)
{
    if (!Directory.Exists(path))
        return;

    Directory.Delete(path, recursive: true);
    Console.WriteLine($"Deleted {path}");
}

static string[] PackageReleaseArtifacts(string artifactRoot)
{
    var zipFiles = new List<string>();
    foreach (string directory in Directory.GetDirectories(artifactRoot).Order(StringComparer.OrdinalIgnoreCase))
    {
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(directory));
        if (string.IsNullOrWhiteSpace(name))
        {
            continue;
        }

        string zipPath = Path.Combine(artifactRoot, $"{name}.zip");
        if (File.Exists(zipPath))
        {
            File.Delete(zipPath);
        }

        ZipFile.CreateFromDirectory(directory, zipPath, CompressionLevel.SmallestSize, includeBaseDirectory: false);
        Console.WriteLine($"Created {zipPath}");
        zipFiles.Add(zipPath);
    }

    return [.. zipFiles];
}

static bool IsChildPathOf(string path, string parentPath)
{
    string fullPath = Path.GetFullPath(path);
    string fullParentPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(parentPath));
    return fullPath.StartsWith(
        string.Concat(fullParentPath, Path.DirectorySeparatorChar),
        StringComparison.OrdinalIgnoreCase
    );
}

static IEnumerable<string> ProjectFiles(string repoRoot) =>
    Directory
        .EnumerateFiles(repoRoot, "*.csproj", SearchOption.AllDirectories)
        .Where(path =>
            !path.Contains(
                $"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}",
                StringComparison.OrdinalIgnoreCase
            )
        )
        .Where(path =>
            !path.Contains(
                $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}",
                StringComparison.OrdinalIgnoreCase
            )
        );

static void CopyCoverageFiles(string repoRoot, string targetDirectory)
{
    var binDir = Path.Combine(repoRoot, "artifacts", "bin");
    if (!Directory.Exists(binDir))
        return;

    foreach (var dir in Directory.GetDirectories(binDir, "*Tests", SearchOption.AllDirectories))
    {
        var projectName = Path.GetFileName(dir);
        var testResultsDir = Path.Combine(dir, "release", "TestResults");
        if (!Directory.Exists(testResultsDir))
        {
            testResultsDir = Path.Combine(dir, "debug", "TestResults");
        }
        if (!Directory.Exists(testResultsDir))
            continue;

        foreach (var file in Directory.GetFiles(testResultsDir, "*.cobertura.xml"))
        {
            var destFile = Path.Combine(targetDirectory, $"{projectName}.coverage.cobertura.xml");
            File.Copy(file, destFile, overwrite: true);
            Console.WriteLine($"Copied coverage for {projectName} to {destFile}");
        }
    }
}

static async Task RunAsync(string executable, IEnumerable<string> arguments, string workingDirectory)
{
    var argumentList = arguments.ToArray();
    Console.WriteLine();
    Console.WriteLine($"> {executable} {string.Join(' ', argumentList.Select(EscapeArgument))}");

    var processStartInfo = new ProcessStartInfo(executable)
    {
        WorkingDirectory = workingDirectory,
        UseShellExecute = false,
    };

    foreach (var argument in argumentList)
    {
        processStartInfo.ArgumentList.Add(argument);
    }

    using var process =
        Process.Start(processStartInfo) ?? throw new InvalidOperationException($"Failed to start '{executable}'.");
    await process.WaitForExitAsync();
    if (process.ExitCode != 0)
    {
        throw new InvalidOperationException($"Command failed with exit code {process.ExitCode}: {executable}");
    }
}

static string EscapeArgument(string argument) =>
    argument.Contains(' ', StringComparison.Ordinal) || argument.Contains('"', StringComparison.Ordinal)
        ? $"\"{argument.Replace("\"", "\\\"", StringComparison.Ordinal)}\""
        : argument;

static string NormalizeRelativePath(string path) => path.Replace('\\', '/');

static string RepoRoot([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
