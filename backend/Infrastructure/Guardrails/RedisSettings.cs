namespace CagDemo.Infrastructure.Guardrails;

public class RedisSettings
{
    public const string SectionName = "Redis";
    public string ConnectionString { get; init; } = "localhost:6379";
    public int TtlSeconds { get; init; } = 3600;
}
