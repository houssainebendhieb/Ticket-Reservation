namespace TickerReservation.Messages
{
    using global::TickerReservation.Data;
    using Microsoft.EntityFrameworkCore;
    using RabbitMQ.Client;
    using RabbitMQ.Client.Events;
    using System.Text;
    using System.Text.Json;


    public class BookingConsumerService : BackgroundService
    {
        private const string QueueName = "booking.created";
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<BookingConsumerService> _logger;

        public BookingConsumerService(
            IServiceScopeFactory scopeFactory,
            ILogger<BookingConsumerService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var factory = new ConnectionFactory { HostName = "localhost" };
            await using var connection = await factory.CreateConnectionAsync(stoppingToken);
            await using var channel = await connection.CreateChannelAsync(
                cancellationToken: stoppingToken);

            await channel.QueueDeclareAsync(
                queue: QueueName,
                durable: true,
                exclusive: false,
                autoDelete: false,
                cancellationToken: stoppingToken);

            // Process one message at a time (prefetch = 1)
            await channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false,
                cancellationToken: stoppingToken);

            var consumer = new AsyncEventingBasicConsumer(channel);

            consumer.ReceivedAsync += async (_, ea) =>
            {
                var body = ea.Body.ToArray();
                var json = Encoding.UTF8.GetString(body);

                try
                {
                    var message = JsonSerializer.Deserialize<BookingCreatedMessage>(json);
                    if (message is null)
                    {
                        _logger.LogWarning("Null message received, nacking");
                        await channel.BasicNackAsync(ea.DeliveryTag, false, requeue: false);
                        return;
                    }

                    // 🔑 Scope created INSIDE the callback — fresh DbContext per message
                    using var scope = _scopeFactory.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                    await ProcessBookingAsync(db, message, stoppingToken);

                    // ✅ Ack only after successful processing
                    await channel.BasicAckAsync(ea.DeliveryTag, false);
                    _logger.LogInformation("Processed booking {BookingId}", message.BookingId);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to process message: {Json}", json);
                    // Requeue for retry (Task 12 will add retry limits + DLQ)
                    await channel.BasicNackAsync(ea.DeliveryTag, false, requeue: true);
                }
            };

            await channel.BasicConsumeAsync(
                queue: QueueName,
                autoAck: false,          // manual ack — critical
                consumer: consumer,
                cancellationToken: stoppingToken);

            // ⚠️ Must keep running — otherwise channel is disposed and consumer dies
            await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
        }

        private async Task ProcessBookingAsync(
            AppDbContext db,
            BookingCreatedMessage message,
            CancellationToken ct)
        {
            // Stub 1: "charge payment" (simulate slow work)
            _logger.LogInformation("Charging payment for booking {BookingId}...", message.BookingId);
            await Task.Delay(500, ct);   // simulate payment gateway call

            // Stub 2: "send confirmation email"
            _logger.LogInformation("Sending confirmation email to {UserId}...", message.UserId);
            await Task.Delay(200, ct);   // simulate email service call

            // For now: just mark the booking as Paid (simulating payment success)
            var booking = await db.Bookings.FindAsync(new object[] { message.BookingId }, ct);
            if (booking is not null && booking.Status == BookingStatus.Held)
            {
                booking.Status = BookingStatus.Paid;
                await db.SaveChangesAsync(ct);
                _logger.LogInformation("Booking {BookingId} marked as Paid", message.BookingId);
            }
        }
    }
}
