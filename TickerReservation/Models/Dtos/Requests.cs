namespace TickerReservation.Models.Dtos
{
    public record CreateEventRequest(string Name, string Venue, DateTime EventDate, int SeatCount);
    public record BookSeatRequest(Guid SeatId, string UserId);
    public record LoginRequest(string Username, string Password);
    public record RegisterRequest(string Username, string Password);


}
