using LB.PhotoGalleries.TagMigration;
using Microsoft.Azure.Cosmos;
using Newtonsoft.Json.Linq;
using System.Diagnostics;
using System.Net;
using System.Text.Json;

// Applies the tag clean-up mapping to every tagged image, storing the result in the Tags list and removing the old
// TagsCsv string. See tools/tag-cleanup/README.md for how and when to run it.
// With --suggestions it adds the tags found in photo titles instead. See tools/tag-suggest/README.md.

Options options;
try
{
    options = Options.Parse(args);
}
catch (ArgumentException ex)
{
    Console.Error.WriteLine(ex.Message);
    Console.Error.WriteLine();
    Console.Error.WriteLine(Options.Usage);
    return 2;
}

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    // stop after the photo in hand, so the log is complete and a rerun carries on from there
    e.Cancel = true;
    cancellation.Cancel();
    Console.WriteLine("Stopping after the current photo...");
};

// read the files before anything else, so a bad path or file stops here
Func<PhotoRow, (List<string> After, bool NeedsWrite)>? plan = null;
if (options.Mode != Mode.Undo && options.SuggestionsPath != null)
{
    var suggestions = TagSuggestions.Load(options.SuggestionsPath);
    Console.WriteLine($"Suggestions for {suggestions.Count} photos: {options.SuggestionsPath}");
    plan = row => row.Plan(suggestions);
}
else if (options.Mode != Mode.Undo)
{
    var mapping = TagMapping.Load(options.MappingPath);
    plan = row => row.Plan(mapping);
}

var key = AzureKeys.Get(readOnly: options.Mode == Mode.DryRun);
using var client = new CosmosClient(AzureKeys.Endpoint, key, new CosmosClientOptions
{
    ApplicationName = "LB.PhotoGalleries.TagMigration",
    MaxRetryAttemptsOnRateLimitedRequests = 20,
    MaxRetryWaitTimeOnRateLimitedRequests = TimeSpan.FromMinutes(2)
});
var container = client.GetContainer(options.DatabaseName, "Images");

Directory.CreateDirectory(Path.GetDirectoryName(options.OutputLogPath)!);
await using var log = new StreamWriter(options.OutputLogPath, append: false) { AutoFlush = true };
Console.WriteLine($"{options.Mode} on {options.Environment} ({options.DatabaseName}). Log: {options.OutputLogPath}");

var limiter = new RateLimiter(options.MaxRequestUnitsPerSecond);
var stats = plan == null
    ? await Migrator.UndoAsync(container, options, log, limiter, cancellation.Token)
    : await Migrator.MigrateAsync(container, plan, options, log, limiter, cancellation.Token);

stats.Print(options, limiter);
return stats.Errors > 0 ? 1 : 0;

namespace LB.PhotoGalleries.TagMigration
{
    public enum Mode { DryRun, Apply, Undo }

    public class Options
    {
        public const string Usage = """
            Usage: LB.PhotoGalleries.TagMigration <dev|test|prod> <dry-run|apply|undo> [options]

              dry-run          reads every tagged image and logs what would change. Uses the read-only key.
              apply            writes the changes, as a patch that only succeeds if the image hasn't changed since it was read.
              undo             puts back the tags recorded in an apply log (--log).

            Options:
              --mapping <path> the mapping CSV (default: tools/tag-cleanup/tag-cleanup-mapping.csv)
              --suggestions <path>
                               add tags found in photo titles, from this file, instead of applying the mapping
              --max-ru <n>     request units per second to stay under (default: 100; prod has 500 shared with the site)
              --limit <n>      stop after this many images that need changing, to try it out on a few
              --log <path>     undo: the apply log to undo
              --confirm prod   required to apply or undo on prod
            """;

        public string Environment { get; private init; } = "";
        public string DatabaseName { get; private init; } = "";
        public Mode Mode { get; private init; }
        public string MappingPath { get; private init; } = "";
        public string? SuggestionsPath { get; private init; }
        public double MaxRequestUnitsPerSecond { get; private init; } = 100;
        public int? Limit { get; private init; }
        public string? UndoLogPath { get; private init; }
        public string OutputLogPath { get; private init; } = "";

        public static Options Parse(string[] args)
        {
            if (args.Length < 2)
                throw new ArgumentException("Give the environment and the mode.");

            var databaseName = args[0] switch
            {
                "dev" => "PhotoGalleries",
                "test" => "PhotoGalleriesTest",
                "prod" => "PhotoGalleriesProd",
                _ => throw new ArgumentException($"Unknown environment '{args[0]}'.")
            };
            var mode = args[1] switch
            {
                "dry-run" => Mode.DryRun,
                "apply" => Mode.Apply,
                "undo" => Mode.Undo,
                _ => throw new ArgumentException($"Unknown mode '{args[1]}'.")
            };

            var named = new Dictionary<string, string>();
            for (var i = 2; i < args.Length; i += 2)
            {
                if (!args[i].StartsWith("--") || i + 1 >= args.Length)
                    throw new ArgumentException($"Expected an option and its value at '{args[i]}'.");
                named[args[i][2..]] = args[i + 1];
            }

            foreach (var name in named.Keys.Where(n => n is not ("mapping" or "suggestions" or "max-ru" or "limit" or "log" or "confirm")))
                throw new ArgumentException($"Unknown option '--{name}'.");

            if (mode != Mode.DryRun && args[0] == "prod" && named.GetValueOrDefault("confirm") != "prod")
                throw new ArgumentException("Writing to prod needs --confirm prod.");

            if (mode == Mode.Undo && !named.ContainsKey("log"))
                throw new ArgumentException("undo needs --log with the apply log to undo.");

            if (named.ContainsKey("mapping") && named.ContainsKey("suggestions"))
                throw new ArgumentException("Give --mapping or --suggestions, not both.");

            var root = RepositoryRoot();
            var job = named.ContainsKey("suggestions") ? "tag-suggestions" : "tag-migration";
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            return new Options
            {
                Environment = args[0],
                DatabaseName = databaseName,
                Mode = mode,
                MappingPath = named.GetValueOrDefault("mapping") ?? Path.Combine(root, "tools", "tag-cleanup", "tag-cleanup-mapping.csv"),
                SuggestionsPath = named.GetValueOrDefault("suggestions"),
                MaxRequestUnitsPerSecond = named.TryGetValue("max-ru", out var ru) ? double.Parse(ru) : 100,
                Limit = named.TryGetValue("limit", out var limit) ? int.Parse(limit) : null,
                UndoLogPath = named.GetValueOrDefault("log"),
                OutputLogPath = Path.Combine(root, "tools", "tag-cleanup", "logs", $"{job}-{args[0]}-{args[1]}-{stamp}.jsonl")
            };
        }

        private static string RepositoryRoot()
        {
            for (var dir = new DirectoryInfo(System.Environment.CurrentDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "LB.PhotoGalleries.sln")))
                    return dir.FullName;

            throw new ArgumentException("Run this from inside the repository, so it can find the mapping and the logs folder.");
        }
    }

    /// <summary>
    /// Fetches a Cosmos DB key with the Azure CLI when the tool runs, so no key is stored anywhere. Sign in first with
    /// `az login` (see README).
    /// </summary>
    public static class AzureKeys
    {
        public const string Endpoint = "https://lb-photogalleries-dev.documents.azure.com:443/";

        public static string Get(bool readOnly)
        {
            var arguments = "cosmosdb keys list -n lb-photogalleries-dev -g rg-londonbikers-photos-data " +
                            "--subscription sub-londonbikers-photos -o tsv " +
                            (readOnly ? "--type read-only-keys --query primaryReadonlyMasterKey" : "--type keys --query primaryMasterKey");
            using var process = Process.Start(new ProcessStartInfo("az", arguments)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true
            })!;
            var key = process.StandardOutput.ReadToEnd().Trim();
            var error = process.StandardError.ReadToEnd();
            process.WaitForExit();

            if (process.ExitCode != 0 || key.Length == 0)
                throw new InvalidOperationException("Couldn't get the Cosmos DB key. Are you signed in? Run `az login` (see README).\n" + error);

            return key;
        }
    }

    /// <summary>
    /// Keeps the job's average use of request units under a limit, so the live site keeps the rest of the throughput.
    /// </summary>
    public class RateLimiter(double maxPerSecond)
    {
        private readonly Stopwatch _stopwatch = Stopwatch.StartNew();

        public double TotalRequestUnits { get; private set; }
        public TimeSpan Elapsed => _stopwatch.Elapsed;

        public async Task SpendAsync(double requestUnits, CancellationToken cancellationToken)
        {
            TotalRequestUnits += requestUnits;
            var due = TimeSpan.FromSeconds(TotalRequestUnits / maxPerSecond);
            if (due > _stopwatch.Elapsed)
                await Task.Delay(due - _stopwatch.Elapsed, CancellationToken.None);
        }
    }

    /// <summary>
    /// One line of the log, for each image that needs changing.
    /// </summary>
    public record LogEntry(
        string Id,
        string GalleryId,
        string Status,
        List<string>? BeforeTags,
        bool HadTagsCsv,
        string? BeforeTagsCsv,
        List<string> After,
        double RequestCharge,
        string? Error = null);

    public class Stats
    {
        public int Scanned;
        public int Unchanged;
        public int NeedingChange;
        public int Written;
        public int Restored;
        public int Conflicts;
        public int Deleted;
        public int ChangedSince;
        public int Errors;
        public double WriteRequestUnits;
        public readonly HashSet<string> TagsBefore = [];
        public readonly HashSet<string> TagsAfter = [];

        public void Print(Options options, RateLimiter limiter)
        {
            Console.WriteLine();
            if (options.Mode == Mode.Undo)
                Console.WriteLine($"Restored {Restored}. Skipped {ChangedSince} whose tags have changed since, {Deleted} deleted. Errors: {Errors}.");
            else
            {
                Console.WriteLine($"Images scanned: {Scanned}. Unchanged: {Unchanged}. Needing change: {NeedingChange}.");
                Console.WriteLine($"Distinct tags: {TagsBefore.Count} before, {TagsAfter.Count} after.");
                if (options.Mode == Mode.Apply)
                {
                    Console.WriteLine($"Written: {Written}. Gave up after repeated conflicts: {Conflicts}. Deleted meanwhile: {Deleted}. Errors: {Errors}.");
                    if (Written > 0)
                        Console.WriteLine($"Request units per write: {WriteRequestUnits / Written:F1} on average.");
                }
            }

            Console.WriteLine($"Request units used: {limiter.TotalRequestUnits:F0}, in {limiter.Elapsed:hh\\:mm\\:ss}.");
            Console.WriteLine($"Log: {options.OutputLogPath}");
        }
    }

    public static class Migrator
    {
        private const string Query = "SELECT i.id, i.GalleryId, i.Tags, i.TagsCsv, i._etag FROM i " +
                                     "WHERE (IS_STRING(i.TagsCsv) AND LENGTH(i.TagsCsv) > 0) OR (IS_ARRAY(i.Tags) AND ARRAY_LENGTH(i.Tags) > 0)";

        // suggestions are also for photos without tags
        private const string QueryAll = "SELECT i.id, i.GalleryId, i.Tags, i.TagsCsv, i._etag FROM i";

        private const int MaxAttempts = 3;

        public static async Task<Stats> MigrateAsync(Container container, Func<PhotoRow, (List<string> After, bool NeedsWrite)> plan, Options options, StreamWriter log,
            RateLimiter limiter, CancellationToken cancellationToken)
        {
            var stats = new Stats();
            var iterator = container.GetItemQueryIterator<JObject>(new QueryDefinition(options.SuggestionsPath != null ? QueryAll : Query),
                requestOptions: new QueryRequestOptions { MaxItemCount = 200 });

            while (iterator.HasMoreResults && !cancellationToken.IsCancellationRequested)
            {
                var page = await iterator.ReadNextAsync(CancellationToken.None);
                await limiter.SpendAsync(page.RequestCharge, cancellationToken);

                foreach (var document in page)
                {
                    if (cancellationToken.IsCancellationRequested || (options.Limit.HasValue && stats.NeedingChange >= options.Limit))
                        return stats;

                    var row = PhotoRow.From(document);
                    var (after, needsWrite) = plan(row);
                    stats.Scanned++;
                    stats.TagsBefore.UnionWith(row.CurrentTags);
                    stats.TagsAfter.UnionWith(after);

                    if (!needsWrite)
                    {
                        stats.Unchanged++;
                        continue;
                    }

                    stats.NeedingChange++;
                    var entry = options.Mode == Mode.DryRun
                        ? new LogEntry(row.Id, row.GalleryId, "would-write", row.Tags, row.HasTagsCsv, row.TagsCsv, after, 0)
                        : await WriteAsync(container, plan, row, stats, limiter, cancellationToken);

                    await log.WriteLineAsync(JsonSerializer.Serialize(entry));
                    if (stats.NeedingChange % 500 == 0)
                        Console.WriteLine($"{stats.NeedingChange} needing change so far ({stats.Scanned} scanned, {limiter.TotalRequestUnits:F0} RU)...");
                }
            }

            return stats;
        }

        private static async Task<LogEntry> WriteAsync(Container container, Func<PhotoRow, (List<string> After, bool NeedsWrite)> plan, PhotoRow row, Stats stats,
            RateLimiter limiter, CancellationToken cancellationToken)
        {
            double charge = 0;
            for (var attempt = 1; attempt <= MaxAttempts; attempt++)
            {
                var (after, needsWrite) = plan(row);
                if (!needsWrite)
                    return new LogEntry(row.Id, row.GalleryId, "unchanged-on-reread", row.Tags, row.HasTagsCsv, row.TagsCsv, after, charge);

                var operations = new List<PatchOperation> { PatchOperation.Set("/Tags", after) };
                if (row.HasTagsCsv)
                    operations.Add(PatchOperation.Remove("/TagsCsv"));

                try
                {
                    var response = await container.PatchItemAsync<JObject>(row.Id, new PartitionKey(row.GalleryId), operations,
                        new PatchItemRequestOptions { IfMatchEtag = row.ETag, EnableContentResponseOnWrite = false }, CancellationToken.None);
                    charge += response.RequestCharge;
                    stats.Written++;
                    stats.WriteRequestUnits += response.RequestCharge;
                    await limiter.SpendAsync(response.RequestCharge, cancellationToken);
                    return new LogEntry(row.Id, row.GalleryId, "written", row.Tags, row.HasTagsCsv, row.TagsCsv, after, charge);
                }
                catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.PreconditionFailed)
                {
                    // the image changed since it was read, e.g. someone edited it: read it again and work it out afresh
                    charge += ex.RequestCharge;
                    var reread = await ReadAsync(container, row.Id, row.GalleryId);
                    if (reread == null)
                        break;

                    charge += reread.RequestCharge;
                    await limiter.SpendAsync(ex.RequestCharge + reread.RequestCharge, cancellationToken);
                    row = PhotoRow.From(reread.Resource);
                }
                catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
                {
                    break;
                }
                catch (CosmosException ex)
                {
                    stats.Errors++;
                    Console.Error.WriteLine($"Error writing {row.Id}: {ex.StatusCode} {ex.Message}");
                    return new LogEntry(row.Id, row.GalleryId, "error", row.Tags, row.HasTagsCsv, row.TagsCsv, [], charge, ex.Message);
                }
            }

            if (await ReadAsync(container, row.Id, row.GalleryId) == null)
            {
                stats.Deleted++;
                return new LogEntry(row.Id, row.GalleryId, "deleted", row.Tags, row.HasTagsCsv, row.TagsCsv, [], charge);
            }

            stats.Conflicts++;
            return new LogEntry(row.Id, row.GalleryId, "conflict", row.Tags, row.HasTagsCsv, row.TagsCsv, [], charge);
        }

        public static async Task<Stats> UndoAsync(Container container, Options options, StreamWriter log, RateLimiter limiter,
            CancellationToken cancellationToken)
        {
            var stats = new Stats();
            foreach (var line in File.ReadLines(options.UndoLogPath!))
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                var entry = JsonSerializer.Deserialize<LogEntry>(line)!;
                if (entry.Status != "written")
                    continue;

                var current = await ReadAsync(container, entry.Id, entry.GalleryId);
                if (current == null)
                {
                    stats.Deleted++;
                    continue;
                }

                await limiter.SpendAsync(current.RequestCharge, cancellationToken);
                var row = PhotoRow.From(current.Resource);

                // leave alone an image whose tags have been edited since the migration wrote them
                if (row.HasTagsCsv || row.Tags == null || !row.Tags.SequenceEqual(entry.After))
                {
                    stats.ChangedSince++;
                    await log.WriteLineAsync(JsonSerializer.Serialize(entry with { Status = "changed-since", RequestCharge = current.RequestCharge }));
                    continue;
                }

                var operations = new List<PatchOperation>();
                if (entry.HadTagsCsv)
                    operations.Add(PatchOperation.Set("/TagsCsv", entry.BeforeTagsCsv));
                operations.Add(entry.BeforeTags != null ? PatchOperation.Set("/Tags", entry.BeforeTags) : PatchOperation.Remove("/Tags"));

                try
                {
                    var response = await container.PatchItemAsync<JObject>(entry.Id, new PartitionKey(entry.GalleryId), operations,
                        new PatchItemRequestOptions { IfMatchEtag = row.ETag, EnableContentResponseOnWrite = false }, CancellationToken.None);
                    await limiter.SpendAsync(response.RequestCharge, cancellationToken);
                    stats.Restored++;
                    await log.WriteLineAsync(JsonSerializer.Serialize(entry with { Status = "restored", RequestCharge = response.RequestCharge }));
                }
                catch (CosmosException ex)
                {
                    stats.Errors++;
                    Console.Error.WriteLine($"Error restoring {entry.Id}: {ex.StatusCode} {ex.Message}");
                    await log.WriteLineAsync(JsonSerializer.Serialize(entry with { Status = "error", Error = ex.Message }));
                }
            }

            return stats;
        }

        private static async Task<ItemResponse<JObject>?> ReadAsync(Container container, string id, string galleryId)
        {
            try
            {
                return await container.ReadItemAsync<JObject>(id, new PartitionKey(galleryId));
            }
            catch (CosmosException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }
        }
    }
}
