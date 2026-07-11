# semantic-caching Specification

## Purpose
TBD - created by archiving change add-semantic-cache-layer. Update Purpose after archive.
## Requirements
### Requirement: Semantic (L2) cache decorator in the estimation chain

The system SHALL insert a `SemanticCacheDecorator` implementing `IEstimationService` between the exact-match (L1) cache and the `ProviderFailoverPipeline`, producing the ordering `ExactMatchCacheDecorator → SemanticCacheDecorator → ProviderFailoverPipeline → AiEstimationService`. The semantic decorator MUST be reached only after the L1 exact-match cache misses, so an exact byte-match never incurs an embedding call.

#### Scenario: Exact match short-circuits before semantic lookup

- **WHEN** the L1 exact-match cache has an entry for the request key
- **THEN** the cached result is returned and the `SemanticCacheDecorator` is never invoked (no embedding is computed)

#### Scenario: Semantic decorator runs on L1 miss

- **WHEN** the L1 exact-match cache misses
- **THEN** control passes to the `SemanticCacheDecorator`, which computes the description embedding and performs a bucketed nearest-neighbour lookup

### Requirement: Composite key = deterministic bucket + description vector

The semantic cache SHALL scope every nearest-neighbour lookup to a deterministic bucket composed of `ProjectType`, `DetailLevel`, `OutputFormat`, `SHA256(cacheContext)`, and `modelFingerprint` — i.e. the exact-match key minus the `Description`. The vector similarity search MUST run only over rows matching the bucket via exact equality, and the vector MUST be the embedding of the `Description` only.

#### Scenario: Different bucket never matches

- **WHEN** a request shares a similar description with a stored row but differs in `ProjectType`, `DetailLevel`, `OutputFormat`, `cacheContext`, or `modelFingerprint`
- **THEN** the stored row is excluded from the candidate set and cannot be returned as a semantic hit

#### Scenario: Prompt promotion orphans old vectors

- **WHEN** the prompt version, template, provider, or model changes such that `modelFingerprint` changes
- **THEN** previously stored rows fall into a different bucket and are never matched, with no manual invalidation step

### Requirement: Description embeddings via MEAI embedding generator

The system SHALL generate description embeddings through the MEAI `IEmbeddingGenerator<string, Embedding<float>>` abstraction using the configured OpenAI `text-embedding-3-small` model (1536 dimensions), registered following the existing MEAI provider pattern in `Infrastructure/Ai`. The embedding dimensionality MUST match the pgvector column definition (`vector(1536)`).

#### Scenario: Embedding is generated for the description only

- **WHEN** the semantic decorator processes an L1 miss
- **THEN** it requests an embedding of the request `Description` (not the enums or context) from the injected `IEmbeddingGenerator`

### Requirement: pgvector-backed nearest-neighbour store

The system SHALL persist semantic cache entries in a Postgres database with the `pgvector` extension, storing the bucket columns, the `vector(1536)` embedding, the serialized `EstimationResult`, and a TTL. On startup the schema (extension, table, and vector index) MUST be created idempotently. Lookups MUST return the single nearest neighbour within the bucket and its cosine similarity score.

#### Scenario: Schema is provisioned idempotently on startup

- **WHEN** the application starts
- **THEN** the `vector` extension, the cache table, and the vector index are created if absent and left unchanged if present

#### Scenario: Nearest neighbour returned with score

- **WHEN** a bucketed lookup runs against a non-empty bucket
- **THEN** the top-1 neighbour and its cosine similarity score are returned to the decorator

### Requirement: Configurable similarity threshold

The semantic cache SHALL treat a neighbour as a candidate hit only when its cosine similarity score is greater than or equal to the configurable `SimilarityThreshold` (`SemanticCacheSettings`). The threshold MUST default to a conservative value in the 0.90–0.93 range.

#### Scenario: Below-threshold neighbour is not a hit

- **WHEN** the nearest neighbour's similarity score is below `SimilarityThreshold`
- **THEN** the lookup is treated as a miss and the request proceeds to the inner service

#### Scenario: At-or-above-threshold neighbour is a candidate hit

- **WHEN** the nearest neighbour's similarity score is greater than or equal to `SimilarityThreshold`
- **THEN** the neighbour qualifies as a semantic hit (subject to the shadow-mode gate)

### Requirement: Shadow mode ships dark and never bypasses the LLM

The semantic cache SHALL support a `ShadowMode` flag (default true) cloning the input-moderation "log first, block later" discipline. When `ShadowMode` is true, the decorator MUST compute the embedding, perform the lookup, log the input, the top-1 neighbour, the score, the threshold, and whether it would have hit, and MUST STILL call the inner service and STILL write the result to the cache — the LLM bypass MUST NOT occur. The bypass MUST occur only when `ShadowMode` is false and the score is at or above the threshold.

#### Scenario: Shadow mode logs but always calls the LLM

- **WHEN** `ShadowMode` is true and a neighbour scores at or above the threshold
- **THEN** the decorator logs the neighbour and score, calls the inner service, writes the fresh result, and returns the LLM result (not the cached neighbour)

#### Scenario: Enforcing mode serves the cached neighbour

- **WHEN** `ShadowMode` is false and a neighbour scores at or above the threshold
- **THEN** the cached neighbour's `EstimationResult` is returned without calling the inner service

#### Scenario: Write path active in shadow mode

- **WHEN** `ShadowMode` is true and the inner service returns an `Estimated` result
- **THEN** the embedding and result are written to the semantic store so future lookups have neighbours

### Requirement: Only `Estimated` results are cached

The semantic cache SHALL write an entry only when the inner service returns `EstimationResult.Status == Estimated`. Graceful declines (`OutOfScope`, `InsufficientInfo`) MUST NOT be written, and a semantic hit MUST never serve a declined result.

#### Scenario: Decline is not written

- **WHEN** the inner service returns a result with status `OutOfScope` or `InsufficientInfo`
- **THEN** no semantic cache entry is written and the request proceeds normally

#### Scenario: Rephrased request never inherits a cached decline

- **WHEN** a more-detailed rephrase of a previously-declined description is submitted
- **THEN** it is sent to the LLM (there is no stored decline to match) rather than served a cached `OutOfScope` / `InsufficientInfo`

### Requirement: Fail-open on semantic-cache infrastructure failure

The semantic cache SHALL fail open: any failure of the embedding generator or the pgvector store (lookup or write) MUST be caught, logged as a warning, and MUST cause the request to fall through to the inner service. A broken semantic layer MUST NOT fail the `/estimate` request.

#### Scenario: Embedding API unavailable

- **WHEN** the embedding generator throws
- **THEN** the decorator logs a warning and delegates to the inner service without a semantic lookup

#### Scenario: Postgres unavailable

- **WHEN** a pgvector query or write throws
- **THEN** the decorator logs a warning and continues, returning the inner service's result

### Requirement: Semantic lookup observability

The system SHALL record every semantic lookup (including shadow mode) through `IMetricsRecorder.RecordSemanticLookup(double score, bool used)`, backed by a dedicated `Telemetry` instrument. The `Telemetry.*` instrument MUST NOT be referenced outside `MetricsRecorder`.

#### Scenario: Lookup recorded with score and usage

- **WHEN** a semantic lookup completes
- **THEN** `RecordSemanticLookup` is called with the neighbour's score and whether the result was (or would be, in shadow) used

