using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Mediator;
using Microsoft.eShopWeb.Web.Interfaces;
using Microsoft.eShopWeb.Web.Services;

namespace Microsoft.eShopWeb.Web.Configuration;

public static class ConfigureWebServices
{
    public static IServiceCollection AddWebServices(this IServiceCollection services, IConfiguration configuration)
    {
        // Add Mediator support for the services
        services.AddMediator(options => options.ServiceLifetime = ServiceLifetime.Scoped);
        var serviceBusNamespace = configuration["OrderReservation:ServiceBusNamespace"];
        var queueName = configuration["OrderReservation:QueueName"];
        if (!string.IsNullOrWhiteSpace(serviceBusNamespace) && !string.IsNullOrWhiteSpace(queueName))
        {
            services.AddSingleton(_ => new ServiceBusClient(serviceBusNamespace, new DefaultAzureCredential(),
                new ServiceBusClientOptions
                {
                    TransportType = ServiceBusTransportType.AmqpWebSockets,
                    RetryOptions = { MaxRetries = 2, TryTimeout = TimeSpan.FromSeconds(10) }
                }));
            services.AddSingleton(provider => provider.GetRequiredService<ServiceBusClient>().CreateSender(queueName));
        }

        services.AddHttpClient("DeliveryOrders", client => client.Timeout = TimeSpan.FromSeconds(20));
        services.AddScoped<IBasketViewModelService, BasketViewModelService>();
        services.AddScoped<IEmailVerificationService, EmailVerificationService>();
        services.AddScoped<CatalogViewModelService>();
        services.AddScoped<ICatalogItemViewModelService, CatalogItemViewModelService>();
        services.Configure<CatalogSettings>(configuration);
        services.AddScoped<ICatalogViewModelService, CachedCatalogViewModelService>();

        return services;
    }
}
