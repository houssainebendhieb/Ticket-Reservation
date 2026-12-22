namespace TickerReservation.Messages
{
    public record BookingCreatedMessage(
    Guid BookingId,
    Guid SeatId,
    Guid EventId,
    string UserId,
    DateTime ExpiresAt);
}
