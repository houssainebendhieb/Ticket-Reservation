namespace TickerReservation.Models.Dtos
{
    public record EventResponse(Guid Id, string Name, string Venue, DateTime EventDate, int SeatCount);
    public record SeatResponse(Guid Id, string SeatNumber, string Status);
    public record BookingResponse(Guid BookingId, Guid SeatId, string Status, DateTime ExpiresAt);
}
