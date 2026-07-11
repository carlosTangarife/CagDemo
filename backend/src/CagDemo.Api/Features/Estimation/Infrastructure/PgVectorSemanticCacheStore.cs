using System.Text.Json;
using CagDemo.Features.Estimation.Domain;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;
using Pgvector;

namespace CagDemo.Features.Estimation.Infrastructure;

/// <summary>
/// pgvector-backed <see cref="ISemanticCacheStore"/>. Rows are scoped by exact-equality bucket
/// columns; the nearest neighbor within a bucket is found by cosine distance (<c>&lt;=&gt;</c>).
/// Chosen over Redis Stack for SQL introspectability during threshold calibration (D3).
/// </summary>
public class PgVectorSemanticCacheStore : ISemanticCacheStore
{
    // OpenAI text-embedding-3-small dimensionality; MUST match the column definition.
    public const int EmbeddingDimensions = 1536;

    private readonly NpgsqlDataSource _dataSource;
    private readonly ILogger<PgVectorSemanticCacheStore> _logger;

    public PgVectorSemanticCacheStore(NpgsqlDataSource dataSource, ILogger<PgVectorSemanticCacheStore> logger)
    {
        _dataSource = dataSource;
        _logger = logger;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using NpgsqlConnection connection = await _dataSource.OpenConnectionAsync(cancellationToken);

        // Idempotent — safe on every boot (D migration step 2).
        await Execute(connection, "CREATE EXTENSION IF NOT EXISTS vector;", cancellationToken);

        // On a FRESH database the data source loaded its type catalog on this very connection —
        // before the CREATE EXTENSION above ran — so the client-side 'vector' type (registered via
        // UseVector) is unresolvable and every Vector parameter throws "Cannot resolve 'vector' to a
        // fully qualified datatype name", making L2 silently fail open. Reload the types now that the
        // extension exists so all subsequent connections from this data source can bind vectors.
        await connection.ReloadTypesAsync();

        await Execute(connection,
            $"""
            CREATE TABLE IF NOT EXISTS semantic_cache (
                id                BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                project_type      INT NOT NULL,
                detail_level      INT NOT NULL,
                output_format     INT NOT NULL,
                context_hash      TEXT NOT NULL,
                model_fingerprint TEXT NOT NULL,
                embedding         vector({EmbeddingDimensions}) NOT NULL,
                result            JSONB NOT NULL,
                expires_at        TIMESTAMPTZ NOT NULL,
                created_at        TIMESTAMPTZ NOT NULL DEFAULT now()
            );
            """, cancellationToken);
        await Execute(connection,
            "CREATE INDEX IF NOT EXISTS ix_semantic_cache_bucket ON semantic_cache " +
            "(project_type, detail_level, output_format, context_hash, model_fingerprint);", cancellationToken);
        await Execute(connection,
            "CREATE INDEX IF NOT EXISTS ix_semantic_cache_embedding ON semantic_cache " +
            "USING ivfflat (embedding vector_cosine_ops) WITH (lists = 100);", cancellationToken);

        _logger.LogInformation("[SemanticCache] pgvector schema ready");
    }

    public async Task<SemanticCacheHit?> FindNearestAsync(
        SemanticBucket bucket,
        ReadOnlyMemory<float> embedding,
        CancellationToken cancellationToken = default)
    {
        const string sql =
            """
            SELECT result, 1 - (embedding <=> @q) AS score
            FROM semantic_cache
            WHERE project_type = @pt AND detail_level = @dl AND output_format = @of
              AND context_hash = @ch AND model_fingerprint = @mf
              AND expires_at > now()
            ORDER BY embedding <=> @q
            LIMIT 1;
            """;

        await using NpgsqlConnection connection = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using NpgsqlCommand command = new(sql, connection);
        AddBucketParameters(command, bucket);
        command.Parameters.AddWithValue("q", new Vector(embedding));

        await using NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        string json = reader.GetString(0);
        double score = reader.GetDouble(1);
        EstimationResult? result = JsonSerializer.Deserialize<EstimationResult>(json);
        if (result is null)
        {
            return null;
        }

        return new SemanticCacheHit(result, score);
    }

    public async Task WriteAsync(
        SemanticBucket bucket,
        ReadOnlyMemory<float> embedding,
        EstimationResult result,
        int ttlSeconds,
        CancellationToken cancellationToken = default)
    {
        const string sql =
            """
            INSERT INTO semantic_cache
                (project_type, detail_level, output_format, context_hash, model_fingerprint, embedding, result, expires_at)
            VALUES
                (@pt, @dl, @of, @ch, @mf, @emb, @result, @exp);
            """;

        await using NpgsqlConnection connection = await _dataSource.OpenConnectionAsync(cancellationToken);
        await using NpgsqlCommand command = new(sql, connection);
        AddBucketParameters(command, bucket);
        command.Parameters.AddWithValue("emb", new Vector(embedding));
        command.Parameters.Add(new NpgsqlParameter("result", NpgsqlDbType.Jsonb)
        {
            Value = JsonSerializer.Serialize(result)
        });
        command.Parameters.AddWithValue("exp", DateTime.UtcNow.AddSeconds(ttlSeconds));

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static void AddBucketParameters(NpgsqlCommand command, SemanticBucket bucket)
    {
        command.Parameters.AddWithValue("pt", (int)bucket.ProjectType);
        command.Parameters.AddWithValue("dl", (int)bucket.DetailLevel);
        command.Parameters.AddWithValue("of", (int)bucket.OutputFormat);
        command.Parameters.AddWithValue("ch", bucket.ContextHash);
        command.Parameters.AddWithValue("mf", bucket.ModelFingerprint);
    }

    private static async Task Execute(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using NpgsqlCommand command = new(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }
}
