using Microsoft.Extensions.Options;
using Google.GenAI;
using Google.GenAI.Types;
using CagDemo.Abstractions;
using IOFile = System.IO.File;

namespace CagDemo.Infrastructure.Gemini;

public class GeminiEstimationService : IEstimationService
{
    private readonly GeminiSettings _settings;
    private readonly Client _client;
    private readonly string _promptTemplatePath;

    public GeminiEstimationService(IOptions<GeminiSettings> options)
    {
        _settings = options.Value ?? throw new ArgumentNullException(nameof(options));
        _client = new Client(apiKey: _settings.ApiKey);
        _promptTemplatePath = Path.Combine(AppContext.BaseDirectory, "Templates", "system_prompt.md");
    }

    public async IAsyncEnumerable<string> EstimateProjectStreamAsync(string meetingSummary, string cacheContext)
    {
        if (string.IsNullOrWhiteSpace(meetingSummary))
        {
            throw new ArgumentException("Meeting summary cannot be null or empty.", nameof(meetingSummary));
        }

        if (!IOFile.Exists(_promptTemplatePath))
        {
            throw new FileNotFoundException($"System prompt template file was not found at: {_promptTemplatePath}");
        }

        string promptTemplate = await IOFile.ReadAllTextAsync(_promptTemplatePath);
        string systemInstructions = promptTemplate.Replace("{cacheContext}", cacheContext);
        string userPrompt = $"Analyze the following client meeting summary and estimate the project: \n\n{meetingSummary}";

        Content systemInstructionContent = new()
        {
            Parts =
            [
                new Part { Text = systemInstructions }
            ]
        };

        GenerateContentConfig config = new()
        {
            SystemInstruction = systemInstructionContent
        };

        IAsyncEnumerable<GenerateContentResponse> responseStream = _client.Models.GenerateContentStreamAsync(
            model: _settings.Model,
            contents: userPrompt,
            config: config
        );

        await foreach (GenerateContentResponse chunk in responseStream)
        {
            string? chunkText = chunk.Text;
            if (!string.IsNullOrEmpty(chunkText))
            {
                yield return chunkText;
            }
        }
    }
}
