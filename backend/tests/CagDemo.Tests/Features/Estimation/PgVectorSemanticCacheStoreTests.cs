using CagDemo.Features.Estimation.Domain;
using CagDemo.Features.Estimation.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Xunit;

namespace CagDemo.Tests.Features.Estimation;

/// <summary>
/// Integration tests for the pgvector store. They require a reachable Postgres+pgvector
/// (docker compose service <c>postgres</c>). When no database is reachable the tests early-return
/// so the unit suite stays green in DB-less environments; the real coverage runs under `./run.sh test`
/// and locally once `docker compose up -d` is running. Override the connection string with
/// the <c>CAGDEMO_PG_TEST</c> environment variable.
/// </summary>
public class PgVectorSemanticCacheStoreTests
{
    private const string DefaultConnectionString =
        "Host=localhost;Port=5432;Username=cagdemo;Password=cagdemo;Database=cagdemo;Timeout=2;Command Timeout=5";

    private static string ConnectionString =>
        Environment.GetEnvironmentVariable("CAGDEMO_PG_TEST") ?? DefaultConnectionString;

    private static async Task<NpgsqlDataSource?> TryOpenAsync()
    {
        try
        {
            var builder = new NpgsqlDataSourceBuilder(ConnectionString);
            builder.UseVector();
            NpgsqlDataSource dataSource = builder.Build();
            await using NpgsqlConnection probe = await dataSource.OpenConnectionAsync();
            return dataSource;
        }
        catch
        {
            return null; // No DB reachable — skip (see class remarks).
        }
    }

    private static ReadOnlyMemory<float> Vector(float seed)
    {
        var v = new float[PgVectorSemanticCacheStore.EmbeddingDimensions];
        for (int i = 0; i < v.Length; i++)
        {
            v[i] = seed + (i % 7) * 0.001f;
        }
        return v;
    }

    private static EstimationResult Estimated() => new(
        Summary: "round-trip", TotalDurationWeeks: 10, TotalCostEur: 12_000, ConfidencePct: 80,
        Phases: [new Phase("Build", 10, 12_000, 80, ["a"])])
    { Status = EstimationStatus.Estimated };

    [Fact]
    public async Task Write_Then_FindNearest_Returns_Same_Bucket_With_High_Score()
    {
        NpgsqlDataSource? dataSource = await TryOpenAsync();
        if (dataSource is null) { return; }
        await using var _ = dataSource;

        var store = new PgVectorSemanticCacheStore(dataSource, NullLogger<PgVectorSemanticCacheStore>.Instance);
        await store.InitializeAsync();

        // Unique bucket per run so repeated runs do not contaminate each other.
        string fingerprint = "test-" + Guid.NewGuid().ToString("N");
        var bucket = new SemanticBucket(ProjectType.MobileApp, DetailLevel.Medium, OutputFormat.PhasesTable, "ctx", fingerprint);

        await store.WriteAsync(bucket, Vector(0.5f), Estimated(), ttlSeconds: 3600);

        SemanticCacheHit? hit = await store.FindNearestAsync(bucket, Vector(0.5f));

        Assert.NotNull(hit);
        Assert.Equal("round-trip", hit!.Result.Summary);
        Assert.True(hit.Score > 0.99, $"expected near-identical cosine similarity, got {hit.Score}");
    }

    [Fact]
    public async Task FindNearest_Different_Bucket_Returns_Null()
    {
        NpgsqlDataSource? dataSource = await TryOpenAsync();
        if (dataSource is null) { return; }
        await using var _ = dataSource;

        var store = new PgVectorSemanticCacheStore(dataSource, NullLogger<PgVectorSemanticCacheStore>.Instance);
        await store.InitializeAsync();

        string fingerprint = "test-" + Guid.NewGuid().ToString("N");
        var writeBucket = new SemanticBucket(ProjectType.MobileApp, DetailLevel.Medium, OutputFormat.PhasesTable, "ctx", fingerprint);
        await store.WriteAsync(writeBucket, Vector(0.5f), Estimated(), ttlSeconds: 3600);

        // Same vector, different ProjectType → different bucket → no match.
        var otherBucket = writeBucket with { ProjectType = ProjectType.WebSaaS };
        SemanticCacheHit? hit = await store.FindNearestAsync(otherBucket, Vector(0.5f));

        Assert.Null(hit);
    }
}
