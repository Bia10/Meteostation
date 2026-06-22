using System.IO;
using CsSqlite;
using MeteoStation.Configuration;
using Microsoft.Extensions.Options;

namespace MeteoStation.Storage.Sqlite.Tests;

public sealed class SqliteConnectionFactoryTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"meteostation_factory_{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        DeleteIfExists(_dbPath);
        DeleteIfExists($"{_dbPath}-wal");
        DeleteIfExists($"{_dbPath}-shm");
        GC.SuppressFinalize(this);
    }

    [Test]
    public async Task CreateOpen_ShouldApplySupportedConnectionStringPragmas(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var factory = new SqliteConnectionFactory(
            Options.Create(
                new StorageOptions
                {
                    ConnectionString = $"""Data Source="{_dbPath}";Journal Mode=WAL;Busy Timeout=2500""",
                }
            )
        );

        using var connection = factory.CreateOpen();

        await Assert.That(ReadSingleInt(connection, "PRAGMA busy_timeout;")).IsEqualTo(2_500);
        await Assert.That(ReadSingleString(connection, "PRAGMA journal_mode;")).IsEqualTo("wal");
    }

    [Test]
    public async Task CreateOpen_ShouldNotReapplyJournalModeAfterFirstSuccessfulOpen(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var walOptions = Options.Create(
            new StorageOptions { ConnectionString = $"""Data Source="{_dbPath}";Journal Mode=WAL;Busy Timeout=1000""" }
        );
        var walFactory = new SqliteConnectionFactory(walOptions);

        using (var firstConnection = walFactory.CreateOpen())
        {
            firstConnection.ExecuteNonQuery("CREATE TABLE IF NOT EXISTS smoke_test (id INTEGER);");
            await Assert.That(ReadSingleString(firstConnection, "PRAGMA journal_mode;")).IsEqualTo("wal");
        }

        var deleteFactory = new SqliteConnectionFactory(
            Options.Create(
                new StorageOptions
                {
                    ConnectionString = $"""Data Source="{_dbPath}";Journal Mode=DELETE;Busy Timeout=1000""",
                }
            )
        );

        using (var deleteConnection = deleteFactory.CreateOpen())
        {
            await Assert.That(ReadSingleString(deleteConnection, "PRAGMA journal_mode;")).IsEqualTo("delete");
        }

        using var reopenedConnection = walFactory.CreateOpen();
        await Assert.That(ReadSingleString(reopenedConnection, "PRAGMA journal_mode;")).IsEqualTo("delete");
    }

    [Test]
    public async Task Constructor_ShouldAcceptBarePaths_AndRejectKeyValueStringsWithoutDataSource(
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var factory = new SqliteConnectionFactory(
            Options.Create(new StorageOptions { ConnectionString = $"  {_dbPath}  " })
        );

        using (var connection = factory.CreateOpen())
        {
            connection.ExecuteNonQuery("CREATE TABLE IF NOT EXISTS smoke_test (id INTEGER);");
        }

        await Assert.That(File.Exists(_dbPath)).IsTrue();

        await Assert
            .That(() =>
                new SqliteConnectionFactory(
                    Options.Create(new StorageOptions { ConnectionString = "Busy Timeout=5000;Journal Mode=WAL" })
                )
            )
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task CreateOpen_ShouldResolveRelativePathsAgainstDataRoot(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string dataRootPath = Path.Combine(Path.GetTempPath(), "MeteoStationTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataRootPath);

        string relativeDatabasePath = Path.Combine("data", "meteostation.db");
        string expectedDatabasePath = Path.Combine(dataRootPath, relativeDatabasePath);

        try
        {
            var factory = new SqliteConnectionFactory(
                Options.Create(
                    new StorageOptions
                    {
                        ConnectionString =
                            $"""Data Source="{relativeDatabasePath}";Journal Mode=WAL;Busy Timeout=1000""",
                    }
                ),
                CreatePathContext(dataRootPath)
            );

            using (var connection = factory.CreateOpen())
            {
                connection.ExecuteNonQuery("CREATE TABLE IF NOT EXISTS smoke_test (id INTEGER);");
            }

            await Assert.That(File.Exists(expectedDatabasePath)).IsTrue();
        }
        finally
        {
            DeleteDirectoryIfExists(dataRootPath);
        }
    }

    [Test]
    public async Task CreateOpen_ShouldHonorQuotedPathsContainingSemicolons(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string root = Path.Combine(Path.GetTempPath(), "MeteoStationTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string databasePath = Path.Combine(root, "station;archive.db");

        try
        {
            var factory = new SqliteConnectionFactory(
                Options.Create(
                    new StorageOptions
                    {
                        ConnectionString = $"""Data Source="{databasePath}";Journal Mode=WAL;Busy Timeout=1500""",
                    }
                )
            );

            using var connection = factory.CreateOpen();

            connection.ExecuteNonQuery("CREATE TABLE IF NOT EXISTS smoke_test (id INTEGER);");

            await Assert.That(File.Exists(databasePath)).IsTrue();
            await Assert.That(ReadSingleInt(connection, "PRAGMA busy_timeout;")).IsEqualTo(1_500);
        }
        finally
        {
            DeleteDirectoryIfExists(root);
        }
    }

    private static int ReadSingleInt(SqliteConnection connection, string sql)
    {
        using var reader = connection.ExecuteReader(sql);
        return reader.Read() ? reader.GetInt(0) : throw new InvalidOperationException($"No row returned for '{sql}'.");
    }

    private static string ReadSingleString(SqliteConnection connection, string sql)
    {
        using var reader = connection.ExecuteReader(sql);
        return reader.Read()
            ? reader.GetString(0)
            : throw new InvalidOperationException($"No row returned for '{sql}'.");
    }

    private static void DeleteIfExists(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void DeleteDirectoryIfExists(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static MeteoStationPathContext CreatePathContext(string dataRootPath) => new(dataRootPath, dataRootPath);
}
