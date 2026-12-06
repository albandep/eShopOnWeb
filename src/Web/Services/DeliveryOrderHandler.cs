using System.Net.Http.Json;
using Mediator;
using Microsoft.eShopWeb.ApplicationCore.Entities.OrderAggregate.Events;

namespace Microsoft.eShopWeb.Web.Services;

public class DeliveryOrderHandler(
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ILogger<DeliveryOrderHandler> logger) : INotificationHandler<OrderCreatedEvent>
{
    public async ValueTask Handle(OrderCreatedEvent notification, CancellationToken cancellationToken)
    {
        var endpoint = configuration["DeliveryOrders:Endpoint"];
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return;
        }

        var order = notification.Order;
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && !(uri.IsLoopback && uri.Scheme == Uri.UriSchemeHttp)))
        {
            logger.LogError("The delivery endpoint is invalid. Order {OrderId} was saved in SQL.", order.Id);
            return;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, uri)
        {
            Content = JsonContent.Create(new
            {
                orderId = order.Id,
                shippingAddress = order.ShipToAddress,
                items = order.OrderItems.Select(item => new
                {
                    itemId = item.ItemOrdered.CatalogItemId,
                    name = item.ItemOrdered.ProductName,
                    quantity = item.Units,
                    unitPrice = item.UnitPrice
                }),
                finalPrice = order.Total()
            })
        };

        var functionKey = configuration["DeliveryOrders:FunctionKey"];
        if (!string.IsNullOrWhiteSpace(functionKey))
        {
            request.Headers.TryAddWithoutValidation("x-functions-key", functionKey);
        }

        try
        {
            using var client = httpClientFactory.CreateClient("DeliveryOrders");
            using var response = await client.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or Polly.Timeout.TimeoutRejectedException)
        {
            // The order is already committed. A failed delivery request must not cause another checkout.
            logger.LogError(exception, "Order {OrderId} was saved in SQL but delivery could not be confirmed.", order.Id);
        }
    }
}
