using System.Text.Json;
using Azure;
using Azure.Messaging.ServiceBus;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace OrderItemsReserver;

public class OrderItemsReserver(
    IConfiguration configuration,
    ILogger<OrderItemsReserver> logger)
{
    private const int MaxUploadAttempts = 3;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    [Function(nameof(OrderItemsReserver))]
    public async Task Run(
        [ServiceBusTrigger("%OrdersQueueName%", Connection = "OrdersServiceBus", AutoCompleteMessages = false)]
        ServiceBusReceivedMessage message,
        ServiceBusMessageActions messageActions,
        CancellationToken cancellationToken)
    {
        try
        {
            var order = message.Body.ToObjectFromJson<OrderRequest>(JsonOptions);
            if (order is null || order.OrderId <= 0 || order.Items is not { Length: > 0 } ||
                order.Items.Any(item => item is null || item.ItemId <= 0 || item.Quantity <= 0))
            {
                throw new JsonException("A valid order ID and at least one valid item are required.");
            }

            await UploadOrderAsync(order, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException ||
            !cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Reservation request {MessageId} failed.", message.MessageId);
            await messageActions.DeadLetterMessageAsync(
                message,
                deadLetterReason: "ReservationFailed",
                deadLetterErrorDescription: exception.GetType().Name,
                cancellationToken: cancellationToken);
            return;
        }

        await messageActions.CompleteMessageAsync(message, cancellationToken);
    }

    private async Task UploadOrderAsync(OrderRequest order, CancellationToken cancellationToken)
    {
        var storageConnectionString = configuration["OrdersStorageConnectionString"]
            ?? throw new InvalidOperationException("OrdersStorageConnectionString is required.");
        var containerName = configuration["OrdersContainerName"]
            ?? throw new InvalidOperationException("OrdersContainerName is required.");
        var clientOptions = new BlobClientOptions
        {
            Retry = { MaxRetries = 0, NetworkTimeout = TimeSpan.FromSeconds(15) }
        };
        var container = new BlobContainerClient(storageConnectionString, containerName, clientOptions);
        var blob = container.GetBlobClient($"order-{order.OrderId}.json");
        var content = BinaryData.FromObjectAsJson(order, JsonOptions);
        var uploadOptions = new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = "application/json" },
            Conditions = new BlobRequestConditions { IfNoneMatch = ETag.All }
        };

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await blob.UploadAsync(content, uploadOptions, cancellationToken);
                logger.LogInformation("Stored reservation request in {BlobName}.", blob.Name);
                return;
            }
            catch (RequestFailedException exception) when (exception.ErrorCode is "BlobAlreadyExists" or "ConditionNotMet")
            {
                logger.LogInformation("Reservation request already exists in {BlobName}.", blob.Name);
                return;
            }
            catch (Exception exception) when (attempt < MaxUploadAttempts && !cancellationToken.IsCancellationRequested &&
                exception is RequestFailedException or OperationCanceledException or TimeoutException)
            {
                logger.LogWarning(exception, "Upload attempt {Attempt} of {MaxAttempts} failed for order {OrderId}.",
                    attempt, MaxUploadAttempts, order.OrderId);
                await Task.Delay(TimeSpan.FromSeconds(attempt), cancellationToken);
            }
        }
    }
}

public record OrderRequest(int OrderId, OrderRequestItem?[]? Items);
public record OrderRequestItem(int ItemId, int Quantity);
