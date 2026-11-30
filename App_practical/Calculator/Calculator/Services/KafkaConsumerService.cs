using System.Globalization;
using System.Text.Json;
using Calculator.Controllers;
using Confluent.Kafka;
using Microsoft.Extensions.Options;

namespace Calculator.Services;

public sealed class KafkaConsumerService : BackgroundService
{
    private readonly KafkaSettings _settings;
    private readonly IHttpClientFactory _clients;
    private readonly ILogger<KafkaConsumerService> _logger;

    public KafkaConsumerService(IOptions<KafkaSettings> options, IHttpClientFactory clients, ILogger<KafkaConsumerService> logger)
    {
        _settings = options.Value;
        _clients = clients;
        _logger = logger;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.Run(() => ConsumeAsync(stoppingToken), stoppingToken);

    private async Task ConsumeAsync(CancellationToken stoppingToken)
    {
        var config = new ConsumerConfig
        {
            BootstrapServers = _settings.BootstrapServers,
            GroupId = _settings.GroupId,
            AutoOffsetReset = AutoOffsetReset.Earliest,
            EnableAutoCommit = false
        };

        using var consumer = new ConsumerBuilder<string, string>(config).Build();
        using var client = _clients.CreateClient("KafkaCallback");
        consumer.Subscribe(_settings.Topic);
        _logger.LogInformation("Kafka consumer подписан на топик {Topic}", _settings.Topic);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var record = consumer.Consume(stoppingToken);
                CalculationRequest? request;
                try
                {
                    request = JsonSerializer.Deserialize<CalculationRequest>(record.Message.Value);
                }
                catch (JsonException ex)
                {
                    _logger.LogWarning(ex, "Некорректный JSON по смещению {Offset}", record.Offset.Value);
                    consumer.Commit(record);
                    continue;
                }

                if (request is null || request.RequestId == Guid.Empty ||
                    !Enum.IsDefined(request.Operation) || !double.IsFinite(request.Num1) ||
                    !double.IsFinite(request.Num2) || (request.Operation == Operation.Divide && request.Num2 == 0))
                {
                    _logger.LogWarning("Пропущено сообщение без корректного запроса по смещению {Offset}", record.Offset.Value);
                    consumer.Commit(record);
                    continue;
                }

                var result = request.Operation switch
                {
                    Operation.Add => request.Num1 + request.Num2,
                    Operation.Subtract => request.Num1 - request.Num2,
                    Operation.Multiply => request.Num1 * request.Num2,
                    Operation.Divide => request.Num1 / request.Num2,
                    _ => throw new ArgumentOutOfRangeException(nameof(request.Operation))
                };

                var response = new CalculationResult(request, result.ToString(CultureInfo.InvariantCulture));
                try
                {
                    using var stored = await client.PostAsJsonAsync(_settings.CallbackUrl, response, stoppingToken);
                    stored.EnsureSuccessStatusCode();
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !stoppingToken.IsCancellationRequested)
                {
                    _logger.LogWarning(ex, "Повтор сохранения запроса {Id}", request.RequestId);
                    consumer.Seek(record.TopicPartitionOffset);
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                    continue;
                }

                consumer.Commit(record);
                _logger.LogInformation(
                    "Kafka consumer получил расчёт #{Id}: {Operand1} {Operation} {Operand2} = {Result}; partition {Partition}, offset {Offset}",
                    request.RequestId,
                    request.Num1,
                    request.Operation,
                    request.Num2,
                    response.Result,
                    record.Partition.Value,
                    record.Offset.Value);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (ConsumeException ex)
            {
                if (ex.Error.IsFatal)
                    throw;
                _logger.LogError(ex, "Ошибка получения сообщения из Kafka");
            }
        }

        consumer.Close();
    }
}
