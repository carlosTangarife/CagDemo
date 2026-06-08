using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Google.GenAI;
using Google.GenAI.Types;
using CagDemo.Abstractions;
using CagDemo.Models;

namespace CagDemo.Services;

public class GeminiEstimationService : IEstimationService
{
    private readonly GeminiSettings _settings;
    private readonly Client _client;

    private readonly string _promptTemplatePath;


    public GeminiEstimationService(IOptions<GeminiSettings> options)
    {
        _settings = options.Value ?? throw new ArgumentNullException(nameof(options));
        _client = new Client(apiKey: _settings.ApiKey);

        // Define the path to the system prompt template file
        _promptTemplatePath = Path.Combine(AppContext.BaseDirectory, "Templates", "system_prompt.md");
    }

    public async IAsyncEnumerable<string> EstimateProjectStreamAsync(string meetingSummary, string cacheContext)
    {
        if (string.IsNullOrWhiteSpace(meetingSummary))
        {
            throw new ArgumentException("Meeting summary cannot be null or empty.", nameof(meetingSummary));
        }

        // Good Practice: Ensure the system prompt template file exists before continuing
        if (!System.IO.File.Exists(_promptTemplatePath))
        {
            throw new FileNotFoundException($"System prompt template file was not found at: {_promptTemplatePath}");
        }

        // Read the prompt template asynchronously
        string promptTemplate = await System.IO.File.ReadAllTextAsync(_promptTemplatePath);


        // Inject the cache context into the template placeholder
        string systemInstructions = promptTemplate.Replace("{cacheContext}", cacheContext);

        // Define the prompt for the user instruction
        string userPrompt = $"Analyze the following client meeting summary and estimate the project: \n\n{meetingSummary}";

        // Good Practice: Create system instruction using Google SDK Types
        Content systemInstructionContent = new()
        {
            Parts =
            [
                new Part { Text = systemInstructions }
            ]
        };

        // Attach system instructions to the generation config
        GenerateContentConfig config = new()
        {
            SystemInstruction = systemInstructionContent
        };


        // Use GenerateContentStreamAsync to fetch chunks in real-time from Gemini API
        IAsyncEnumerable<GenerateContentResponse> responseStream = _client.Models.GenerateContentStreamAsync(
             model: _settings.Model,
             contents: userPrompt,
             config: config
         );

        // Yield each text chunk as soon as it arrives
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