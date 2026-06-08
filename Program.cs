using CagDemo.Abstractions;
using CagDemo.Models;
using CagDemo.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CagDemo;

class Program
{
    static async Task Main(string[] args)
    {
        // 1. Build configuration from appsettings.json file
        IConfiguration configuration = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
            .Build();

        // 2. Set up dependency injection
        ServiceCollection services = new();
        ConfigureServices(services, configuration);

        //3. Build the service provider and run the estimation process
        ServiceProvider serviceProvider = services.BuildServiceProvider();

        try
        {
            // 4. Resolve core system services

            ICacheService cacheService = serviceProvider.GetRequiredService<ICacheService>();
            IEstimationService estimationService = serviceProvider.GetRequiredService<IEstimationService>();

            Console.WriteLine("=== AI-Powered Software Estimation Service (CAG) ===");
            Console.WriteLine("Loading context cache, please wait...\n");

            // 5. Load and consolidate Markdown files (CAG approach)
            string cacheContext = await cacheService.GetConsolidatedCacheAsync();

            if (string.IsNullOrWhiteSpace(cacheContext))
            {
                Console.WriteLine("Warning: Knowledge cache is empty. Gemini will run without reference templates.");
            }
            else
            {
                Console.WriteLine("Cache successfully loaded into the prompt context.");
            }

            // 6. Accept user input
            Console.WriteLine("\nPlease enter the meeting summary or project requirements:");
            Console.ForegroundColor = ConsoleColor.Cyan;
            string? meetingSummary = Console.ReadLine();
            Console.ResetColor();

            if (string.IsNullOrWhiteSpace(meetingSummary))
            {
                Console.WriteLine("Error: Project requirements cannot be empty. Exiting.");
                return;
            }

            Console.WriteLine("\nProcessing request and generating estimation. Please stand by...");

            // 7. Invoke Gemini model using CAG
            Console.WriteLine("\nProcessing request and generating estimation. Please stand by...");

            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("\n--- GENERATED ESTIMATION (STREAMING) ---\n");

            // Consume the asynchronous stream using await foreach
            await foreach (string chunk in estimationService.EstimateProjectStreamAsync(meetingSummary, cacheContext))
            {
                // Print each chunk to the console in real-time without adding line breaks
                Console.Write(chunk);
            }

            Console.ResetColor();
            Console.WriteLine("\n\n----------------------------");
        }
        catch (Exception ex)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine($"\nCritical Error: {ex.Message}");
            if (ex.InnerException != null)
            {
                Console.WriteLine($"Details: {ex.InnerException.Message}");
            }
            Console.ResetColor();
        }
        finally
        {
            if (serviceProvider is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
    }

    private static void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        // Bind appsettings.json section directly to the GeminiSettings model
        services.Configure<GeminiSettings>(configuration.GetSection(GeminiSettings.SectionName));

        // Singleton: The cache loader does not need to be instantiated multiple times
        services.AddSingleton<ICacheService, LocalFileCacheService>();

        // Transient: The API client state should be fresh per estimation process
        services.AddSingleton<IEstimationService, GeminiEstimationService>();

    }
}