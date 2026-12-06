using System.Text.Json;
using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Mediator;
using Microsoft.eShopWeb.ApplicationCore.Entities.OrderAggregate.Events;

namespace Microsoft.eShopWeb.Web.Services;

public class OrderReservationHandler(
    ILogger<OrderReservationHandler> logger,
    ServiceBusSender? sender = null) : INotificationHandler<OrderCreatedEvent>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async ValueTask Handle(OrderCreatedEvent notification, CancellationToken cancellationToken)
    {
        var order = notification.Order;
        if (sender is null)
        {
            logger.LogWarning("The reservation queue is not configured for order {OrderId}.", order.Id);
            return;
        }

        var message = new ServiceBusMessage(BinaryData.FromObjectAsJson(new
        {
            orderId = order.Id,
            items = order.OrderItems.Select(item => new
            {
                itemId = item.ItemOrdered.CatalogItemId,
                quantity = item.Units
            })
        }, JsonOptions))
        {
            MessageId = $"order-{order.Id}",
            ContentType = "application/json"
        };

        try
        {
            await sender.SendMessageAsync(message, cancellationToken);
            logger.LogInformation("Queued reservation request for order {OrderId}.", order.Id);
        }
        catch (Exception exception) when (exception is ServiceBusException or AuthenticationFailedException
            or TimeoutException or OperationCanceledException)
        {
            // The checkout has already saved the order. Failing it here could create a duplicate.
            logger.LogError(exception, "Order {OrderId} was saved, but its reservation could not be queued.", order.Id);
        }
    }
}
