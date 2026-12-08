using System.ClientModel;
using Microsoft.Extensions.AI;
using OpenAI;

var builder = WebApplication.CreateBuilder(args);

// A chat answer is a bursty, quiet stream: Kestrel's minimum request/response data
// rates (240 B/s windows) would abort the connection mid-answer without these.
builder.WebHost.ConfigureKestrel(serverOptions =>
{
    serverOptions.Limits.MinRequestBodyDataRate = null;
    serverOptions.Limits.MinResponseDataRate = null;
});

// The LLM endpoint and model are configurable; the defaults point at a local
// llama.cpp server (it requires an API key value but ignores it).
var llm = builder.Configuration.GetSection("Llm");
var endpoint = llm["Endpoint"] ?? "http://localhost:8080/";
var modelId = llm["Model"] ?? "dummy";
var apiKey = llm["ApiKey"] ?? "dummy";

builder.Services.AddSingleton<IChatClient>(
    new OpenAIClient(
        new ApiKeyCredential(apiKey),
        new OpenAIClientOptions { Endpoint = new Uri(endpoint) })
    .GetChatClient(modelId)
    .AsIChatClient());

var app = builder.Build();
app.MapAiChatEndpoints();
app.Run();