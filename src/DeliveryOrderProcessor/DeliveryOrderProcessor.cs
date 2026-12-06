using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Cosmos;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Logging;

namespace DeliveryOrderProcessor;

public class DeliveryOrderProcessor(Container container, ILogger<DeliveryOrderProcessor> logger)
{
    [Function(nameof(DeliveryOrderProcessor))]
    public async Task<IActionResult> Run(
        [HttpTrigger(AuthorizationLevel.Function, "post")] HttpRequest request,
        CancellationToken cancellationToken)
    {
        if (!request.HasJsonContentType())
        {
            return new StatusCodeResult(StatusCodes.Status415UnsupportedMediaType);
        }

        DeliveryOrder? order;
        try
        {
            order = await request.ReadFromJsonAsync<DeliveryOrder>(cancellationToken);
        }
        catch (JsonException)
        {
            return new BadRequestObjectResult("Invalid order JSON.");
        }

        if (order is null || order.OrderId <= 0 || order.ShippingAddress is not { } address ||
            string.IsNullOrWhiteSpace(address.Street) || string.IsNullOrWhiteSpace(address.City) ||
            string.IsNullOrWhiteSpace(address.Country) || string.IsNullOrWhiteSpace(address.ZipCode) ||
            order.Items is not { Length: > 0 } || order.FinalPrice is not >= 0m ||
            order.Items.Any(item => item is null || item.ItemId <= 0 || item.Quantity <= 0 ||
                string.IsNullOrWhiteSpace(item.Name) || item.UnitPrice is not >= 0m))
        {
            return new BadRequestObjectResult("A valid order ID, shipping address, items, and final price are required.");
        }

        var id = order.OrderId.ToString(CultureInfo.InvariantCulture);
        try
        {
            await container.CreateItemAsync(new
            {
                id,
                order.OrderId,
                order.ShippingAddress,
                order.Items,
                order.FinalPrice
            }, new PartitionKey(id), cancellationToken: cancellationToken);
        }
        catch (CosmosException exception) when (exception.StatusCode == HttpStatusCode.Conflict)
        {
            // The same SQL order ID already has a delivery record.
            return new OkObjectResult(new { id });
        }
        catch (CosmosException exception)
        {
            logger.LogError("Cosmos DB rejected order {OrderId} with status {CosmosStatusCode}.", order.OrderId, exception.StatusCode);
            return new StatusCodeResult(StatusCodes.Status503ServiceUnavailable);
        }

        return new ObjectResult(new { id }) { StatusCode = StatusCodes.Status201Created };
    }

    private sealed record DeliveryOrder(int OrderId, ShippingAddress? ShippingAddress, LineItem?[]? Items, decimal? FinalPrice);
    private sealed record ShippingAddress(string? Street, string? City, string? State, string? Country, string? ZipCode);
    private sealed record LineItem(int ItemId, string? Name, int Quantity, decimal? UnitPrice);
}
