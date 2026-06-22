namespace MeteoStation.Configuration.Tests;

public sealed class MeteoStationPathResolverTests
{
    [Test]
    public async Task ResolveContentRoot_ShouldUseApplicationBaseDirectory_WhenNoArgumentProvided(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        string applicationBaseDirectory = CreateApplicationBaseDirectory();
        string resolvedContentRoot = MeteoStationPathResolver.ResolveContentRoot(applicationBaseDirectory, []);

        await Assert.That(resolvedContentRoot).IsEqualTo(Path.GetFullPath(applicationBaseDirectory));
    }

    [Test]
    public async Task ResolveContentRoot_ShouldHonorSeparatedContentRootArgument(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string applicationBaseDirectory = CreateApplicationBaseDirectory();
        string resolvedContentRoot = MeteoStationPathResolver.ResolveContentRoot(
            applicationBaseDirectory,
            ["--contentRoot", "runtime-data"]
        );

        await Assert
            .That(resolvedContentRoot)
            .IsEqualTo(Path.GetFullPath("runtime-data", Path.GetFullPath(applicationBaseDirectory)));
    }

    [Test]
    public async Task ResolveContentRoot_ShouldHonorInlineContentRootArgument_IgnoringCase(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        string applicationBaseDirectory = CreateApplicationBaseDirectory();
        string resolvedContentRoot = MeteoStationPathResolver.ResolveContentRoot(
            applicationBaseDirectory,
            ["--CONTENTROOT=runtime-data/inner"]
        );

        await Assert
            .That(resolvedContentRoot)
            .IsEqualTo(Path.GetFullPath("runtime-data/inner", Path.GetFullPath(applicationBaseDirectory)));
    }

    [Test]
    public async Task ResolvePath_ShouldAnchorRelativePathsAndPreserveSqliteSpecialPaths(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        string contentRootPath = CreateApplicationBaseDirectory();
        string resolvedRelativePath = MeteoStationPathResolver.ResolvePath("storage/meteostation.db", contentRootPath);
        string resolvedInMemoryPath = MeteoStationPathResolver.ResolvePath(":memory:", contentRootPath);

        await Assert
            .That(resolvedRelativePath)
            .IsEqualTo(Path.GetFullPath("storage/meteostation.db", Path.GetFullPath(contentRootPath)));
        await Assert.That(resolvedInMemoryPath).IsEqualTo(":memory:");
    }

    [Test]
    public async Task ResolveDataRoot_ShouldUseCurrentDirectory_WhenNoArgumentProvided(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        string currentDirectory = CreateApplicationBaseDirectory();
        string resolvedDataRoot = MeteoStationPathResolver.ResolveDataRoot([], currentDirectory);

        await Assert.That(resolvedDataRoot).IsEqualTo(Path.GetFullPath(currentDirectory));
    }

    [Test]
    public async Task ResolveDataRoot_ShouldHonorSeparatedAndInlineArguments(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string currentDirectory = CreateApplicationBaseDirectory();
        string separated = MeteoStationPathResolver.ResolveDataRoot(["--dataRoot", "runtime-data"], currentDirectory);
        string inline = MeteoStationPathResolver.ResolveDataRoot(["--DATAROOT=runtime-data/inner"], currentDirectory);

        await Assert.That(separated).IsEqualTo(Path.GetFullPath("runtime-data", Path.GetFullPath(currentDirectory)));
        await Assert.That(inline).IsEqualTo(Path.GetFullPath("runtime-data/inner", Path.GetFullPath(currentDirectory)));
    }

    private static string CreateApplicationBaseDirectory() =>
        Path.Combine(Path.GetTempPath(), "MeteoStationTests", Guid.NewGuid().ToString("N"));
}
