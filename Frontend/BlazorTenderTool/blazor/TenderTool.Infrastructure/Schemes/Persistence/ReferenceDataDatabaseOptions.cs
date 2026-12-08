#nullable enable

namespace TenderTool.Infrastructure.Schemes.Persistence;

public static class ReferenceDataDatabaseOptions
{
    public const string EnvironmentVariable =
        "TENDERTOOL_REFERENCE_DB";

    public static string ResolveDatabasePath()
    {
        var configured = Environment.GetEnvironmentVariable(
            EnvironmentVariable);

        if (!string.IsNullOrWhiteSpace(configured))
        {
            return Path.GetFullPath(configured);
        }

        var localApplicationData =
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData);

        var directory = Path.Combine(
            localApplicationData,
            "TenderTool");

        Directory.CreateDirectory(directory);

        return Path.Combine(
            directory,
            "reference-data.db");
    }

    public static string CreateConnectionString()
    {
        var path = ResolveDatabasePath();

        return $"Data Source={path};"
            + "Mode=ReadWriteCreate;"
            + "Cache=Shared";
    }
}
