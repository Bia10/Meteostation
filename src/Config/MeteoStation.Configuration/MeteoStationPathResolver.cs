using System;
using System.Collections.Generic;
using System.IO;

namespace MeteoStation.Configuration;

public static class MeteoStationPathResolver
{
    private const string ContentRootOption = "--contentRoot";
    private const string DataRootOption = "--dataRoot";

    public static string ResolveContentRoot(string applicationBaseDirectory, IReadOnlyList<string>? args)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationBaseDirectory);

        string normalizedApplicationBaseDirectory = Path.GetFullPath(applicationBaseDirectory);
        if (
            !TryResolvePathArgument(
                args,
                ContentRootOption,
                normalizedApplicationBaseDirectory,
                out string? contentRootPath
            )
        )
        {
            return normalizedApplicationBaseDirectory;
        }

        return contentRootPath!;
    }

    public static string ResolveDataRoot(IReadOnlyList<string>? args, string? currentDirectory = null)
    {
        string normalizedCurrentDirectory = Path.GetFullPath(
            string.IsNullOrWhiteSpace(currentDirectory) ? Directory.GetCurrentDirectory() : currentDirectory
        );

        if (!TryResolvePathArgument(args, DataRootOption, normalizedCurrentDirectory, out string? dataRootPath))
        {
            return normalizedCurrentDirectory;
        }

        return dataRootPath!;
    }

    public static string ResolvePath(string path, string contentRootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentRootPath);

        if (IsSpecialPath(path))
        {
            return path;
        }

        string normalizedContentRootPath = Path.GetFullPath(contentRootPath);
        return Path.IsPathRooted(path) ? Path.GetFullPath(path) : Path.GetFullPath(path, normalizedContentRootPath);
    }

    private static bool TryResolvePathArgument(
        IReadOnlyList<string>? args,
        string optionName,
        string basePath,
        out string? resolvedPath
    )
    {
        resolvedPath = null;
        if (args is null)
        {
            return false;
        }

        for (int argIndex = 0; argIndex < args.Count; argIndex++)
        {
            string argument = args[argIndex];
            if (argument.StartsWith($"{optionName}=", StringComparison.OrdinalIgnoreCase))
            {
                string candidate = argument[(optionName.Length + 1)..];
                if (string.IsNullOrWhiteSpace(candidate))
                {
                    return false;
                }

                resolvedPath = ResolvePath(candidate, basePath);
                return true;
            }

            if (!string.Equals(argument, optionName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (argIndex + 1 >= args.Count)
            {
                return false;
            }

            string candidatePath = args[argIndex + 1];
            if (string.IsNullOrWhiteSpace(candidatePath))
            {
                return false;
            }

            resolvedPath = ResolvePath(candidatePath, basePath);
            return true;
        }

        return false;
    }

    private static bool IsSpecialPath(string path) =>
        string.Equals(path, ":memory:", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("file:", StringComparison.OrdinalIgnoreCase);
}
