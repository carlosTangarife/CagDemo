using System.Reflection;
using System.Text.Json.Serialization;
using CagDemo.Extensions;
using CagDemo.Features.Estimation;
using CagDemo.Features.Estimation.Application;
using CagDemo.Features.Estimation.Domain;
using CagDemo.Infrastructure;
using FluentValidation;

var builder = WebApplication.CreateBuilder(args);

// Bind/serialize enums as strings (e.g. "WebSaaS") in request bodies and responses.
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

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
builder.AddObservability();
builder.Services.AddSharedInfrastructure(builder.Configuration);
builder.Services.AddEstimationFeature(builder.Configuration);
builder.Services.AddValidatorsFromAssemblyContaining<EstimationRequestValidator>();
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
