namespace TickerReservation.Messages
{
    public interface IMessagePublisher
    {
        Task PublishBookingCreatedAsync(BookingCreatedMessage message);

    }
}
