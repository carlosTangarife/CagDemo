using System.ClientModel;
using System.Reflection;
using Anthropic;
using CagDemo.Abstractions;
using CagDemo.Extensions;
using CagDemo.Infrastructure.Ai;
using CagDemo.Infrastructure.Cache;
using CagDemo.Infrastructure.Resilience;
using Google.GenAI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;
using OpenAI;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.WithOrigins("http://localhost:3000")
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

IConfigurationSection llmSection = builder.Configuration.GetSection(LlmSettings.SectionName);
LlmSettings llmConfig = llmSection.Get<LlmSettings>() ?? new LlmSettings();

builder.Services.Configure<LlmSettings>(llmSection);

builder.Services.AddSingleton<ICacheService, LocalFileCacheService>();

if (llmConfig.Gemini.Enabled && !string.IsNullOrEmpty(llmConfig.Gemini.ApiKey))
{
    builder.Services.AddKeyedSingleton<IEstimationService>("gemini", (sp, _) =>
    {
        ProviderSettings settings = sp.GetRequiredService<IOptions<LlmSettings>>().Value.Gemini;
        IChatClient client = new Client(apiKey: settings.ApiKey).AsIChatClient(settings.Model);
        ChatOptions options = new() { Reasoning = new ReasoningOptions { Effort = ReasoningEffort.None } };
        return (IEstimationService)new AiEstimationService(client, options);
    });
}

if (llmConfig.Anthropic.Enabled && !string.IsNullOrEmpty(llmConfig.Anthropic.ApiKey))
{
    builder.Services.AddKeyedSingleton<IEstimationService>("anthropic", (sp, _) =>
    {
        ProviderSettings settings = sp.GetRequiredService<IOptions<LlmSettings>>().Value.Anthropic;
        IChatClient client = new AnthropicClient { ApiKey = settings.ApiKey }
            .AsIChatClient(settings.Model);
        return (IEstimationService)new AiEstimationService(client);
    });
}

if (llmConfig.OpenAI.Enabled && !string.IsNullOrEmpty(llmConfig.OpenAI.ApiKey))
{
    builder.Services.AddKeyedSingleton<IEstimationService>("openai", (sp, _) =>
    {
        ProviderSettings settings = sp.GetRequiredService<IOptions<LlmSettings>>().Value.OpenAI;
        IChatClient client = new OpenAIClient(new ApiKeyCredential(settings.ApiKey))
            .GetChatClient(settings.Model)
            .AsIChatClient();
        return (IEstimationService)new AiEstimationService(client);
    });
}

builder.Services.AddSingleton<IEstimationService, ResilientEstimationService>();

builder.Services.AddEndpoints(Assembly.GetExecutingAssembly());

var app = builder.Build();

// Fail fast: validate LLM wiring at startup, not on first request
_ = app.Services.GetRequiredService<IEstimationService>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors();
app.MapEndpoints();
app.Run();
