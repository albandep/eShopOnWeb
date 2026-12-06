using System.Text.Json;
using Microsoft.Azure.Cosmos;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = FunctionsApplication.CreateBuilder(args);
builder.ConfigureFunctionsWebApplication();

var connectionString = builder.Configuration["CosmosConnectionString"]
    ?? throw new InvalidOperationException("CosmosConnectionString is required.");

builder.Services.AddSingleton(_ => new CosmosClient(connectionString, new CosmosClientOptions
{
    UseSystemTextJsonSerializerWithOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
}));
builder.Services.AddSingleton(services => services.GetRequiredService<CosmosClient>().GetContainer("delivery", "orders"));

builder.Build().Run();
