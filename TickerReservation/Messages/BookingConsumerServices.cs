namespace TickerReservation.Messages
{
    using global::TickerReservation.Data;
    using MailKit.Security;
    using Microsoft.EntityFrameworkCore;
    using MimeKit;
    using RabbitMQ.Client;
    using RabbitMQ.Client.Events;
    using System.Text;
    using System.Text.Json;
    using MailKit.Net.Smtp;
    using MailKit;

    public class BookingConsumerService : BackgroundService
    {
        private const string QueueName = "booking.created";
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<BookingConsumerService> _logger;
        private readonly IDbContextFactory<AppDbContext> _dbFactory;
        private readonly IConfiguration _config;

        public BookingConsumerService(
            IServiceScopeFactory scopeFactory,
            ILogger<BookingConsumerService> logger, IDbContextFactory<AppDbContext> db, IConfiguration config)
        {
            _dbFactory = db;
            _scopeFactory = scopeFactory;
            _logger = logger;
            _config = config;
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



        private async Task SendConfirmationEmailAsync(BookingCreatedMessage message, CancellationToken ct)
        {
            // 1. Load the user / event / seat by Id
            if (!Guid.TryParse(message.UserId, out var userGuid))
            {
                _logger.LogWarning("Invalid UserId '{UserId}' — cannot send email", message.UserId);
                return;
            }

            await using var db = await _dbFactory.CreateDbContextAsync(ct);

            var user = await db.Users.FindAsync(new object[] { userGuid }, ct);
            if (user is null)
            {
                _logger.LogWarning("User {UserId} not found — cannot send email", message.UserId);
                return;
            }

            var ev = await db.Events.FindAsync(new object[] { message.EventId }, ct);
            if (ev is null)
            {
                _logger.LogWarning("Event {EventId} not found — cannot send email", message.EventId);
                return;
            }

            var seat = await db.Seats.FindAsync(new object[] { message.SeatId }, ct);
            if (seat is null)
            {
                _logger.LogWarning("Seat {SeatId} not found — cannot send email", message.SeatId);
                return;
            }

            // 2. Build the recipient from the username
            var toEmail = $"{user.Username}@gmail.com";

           
            var email = new MimeMessage();
            email.From.Add(new MailboxAddress("Ticket Reservation", "your-sender@gmail.com"));
            email.To.Add(MailboxAddress.Parse(toEmail));
            email.Subject = "Booking Confirmation";

           
           

            email.Body = new TextPart("plain")
            {
                Text = $"Hello {user.Username},\n\n" +
                       $"Your booking has been confirmed.\n" +
                       $"Booking ID: {message.BookingId}\n" +
                       $"Event Name: {ev.Name}\n" +
                       $"Seat Number: {seat.SeatNumber}\n" +
                       $"Expires at: {message.ExpiresAt:u}\n\n" +
                       $"Thank you for using our service."
            };

            // 5. Send
            using var client = new SmtpClient();
            client.CheckCertificateRevocation = false;   // fixes the CRL/revocation handshake error

            await client.ConnectAsync("smtp.gmail.com", 587, SecureSocketOptions.StartTls, ct);
            await client.AuthenticateAsync("bendhiebhoussaine35@gmail.com", "uidz cjvc kxns qxjw", ct);
            await client.SendAsync(email, ct);
            await client.DisconnectAsync(true, ct);

            _logger.LogInformation("Confirmation email sent to {Email}", toEmail);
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
            await SendConfirmationEmailAsync(message, ct);

        }
    }
}
