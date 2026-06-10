using System.Reflection;
using CagDemo.Abstractions;
using CagDemo.Extensions;
using CagDemo.Infrastructure.Cache;
using CagDemo.Infrastructure.Gemini;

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
builder.Services.Configure<GeminiSettings>(
    builder.Configuration.GetSection(GeminiSettings.SectionName));
builder.Services.AddSingleton<ICacheService, LocalFileCacheService>();
builder.Services.AddSingleton<IEstimationService, GeminiEstimationService>();
builder.Services.AddEndpoints(Assembly.GetExecutingAssembly());

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors();
app.MapEndpoints();
app.Run();
