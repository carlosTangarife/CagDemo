using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace CagDemo.Infrastructure;

public static class Telemetry
{
    public const string ActivitySourceName = "CagDemo";
    public const string MeterName = "CagDemo";

    public static readonly ActivitySource ActivitySource = new(ActivitySourceName, "1.0.0");
    private static readonly Meter _meter = new(MeterName, "1.0.0");

    public static readonly Counter<long> CacheHits = _meter.CreateCounter<long>(
        "cagdemo.cache.hits",
        description: "Cache hits served without calling the LLM");

    public static readonly Counter<long> CacheMisses = _meter.CreateCounter<long>(
        "cagdemo.cache.misses",
        description: "Cache misses that triggered an LLM call");

    public static readonly Counter<long> ProviderFailovers = _meter.CreateCounter<long>(
        "cagdemo.provider.failovers",
        description: "Times a provider failed and fallback was triggered");

    public static readonly Counter<long> LlmInputTokens = _meter.CreateCounter<long>(
        "cagdemo.llm.input_tokens",
        unit: "tokens",
        description: "Input tokens consumed per LLM call");

    public static readonly Counter<long> LlmOutputTokens = _meter.CreateCounter<long>(
        "cagdemo.llm.output_tokens",
        unit: "tokens",
        description: "Output tokens generated per LLM call");

    public static readonly Histogram<long> LlmDurationMs = _meter.CreateHistogram<long>(
        "cagdemo.llm.duration_ms",
        unit: "ms",
        description: "End-to-end LLM call duration");

    public static readonly Counter<long> LlmRetries = _meter.CreateCounter<long>(
        "cagdemo.llm.retries",
        description: "Rate-limit retries per provider before failover or success");

    public static readonly Counter<long> LlmFinishReasons = _meter.CreateCounter<long>(
        "cagdemo.llm.finish_reasons",
        description: "Distribution of LLM finish reasons (stop, length, content_filter)");

    public static readonly Counter<long> LlmErrors = _meter.CreateCounter<long>(
        "cagdemo.llm.errors",
        description: "LLM errors categorized by type");

    public static readonly Histogram<double> LlmCostUsd = _meter.CreateHistogram<double>(
        "cagdemo.llm.cost_usd",
        unit: "usd",
        description: "Estimated cost per LLM call in USD");

    public static readonly Counter<long> FallbackAttempts = _meter.CreateCounter<long>(
        "cagdemo.provider.fallbacks",
        description: "Fallback attempts with source and destination provider");

    public static readonly Counter<long> GuardrailTriggers = _meter.CreateCounter<long>(
        "cagdemo.guardrail.triggers",
        description: "Input/output guardrail triggers by type and action (shadow/enforce)");

    public static readonly Counter<long> ContentRetries = _meter.CreateCounter<long>(
        "cagdemo.llm.content_retries",
        description: "Content-level retries (output failed business validation, re-asked the model)");

    public static readonly Counter<long> SemanticLookups = _meter.CreateCounter<long>(
        "cagdemo.semantic.lookups",
        description: "Semantic (L2) cache lookups tagged by whether the neighbor was used and its score bucket");
}
