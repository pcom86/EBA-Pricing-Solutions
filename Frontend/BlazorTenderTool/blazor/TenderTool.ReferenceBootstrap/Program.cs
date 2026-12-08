#nullable enable

using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using TenderTool.Application.Schemes.Import;
using TenderTool.Infrastructure.Schemes.Import;
using TenderTool.ReferenceBootstrap;

if (args.Length != 4)
{
    Console.Error.WriteLine("Usage: TenderTool.ReferenceBootstrap <snapshot.json> <snapshot.sha256> <new-database> <reason>");
    return 2;
}

try
{
    var actor = $@"{Environment.UserDomainName}\{Environment.UserName}";
    var result = await ReferenceBootstrap.ImportAsync(
        new BootstrapRequest(args[0], args[1], args[2], actor, args[3]), CancellationToken.None);
    Console.WriteLine($"Reference data published as version {result.Version} ({result.Outcome}).");
    return 0;
}
catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
    or ArgumentException or InvalidOperationException or DbException
    or DbUpdateException or SchemeReferenceSnapshotException or ReferenceDataImportRejectedException)
{
    Console.Error.WriteLine($"Reference-data bootstrap failed: {exception.Message}");
    Console.Error.WriteLine("If the target database was created, inspect it before removing or replacing it.");
    return 1;
}
