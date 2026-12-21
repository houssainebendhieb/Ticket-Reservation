namespace TickerReservation.Models
{
    public class Booking
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid SeatId { get; set; }
        public Guid EventId { get; set; }            
        public string UserId { get; set; } = default!;
        public BookingStatus Status { get; set; } = BookingStatus.Held;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime ExpiresAt { get; set; }      

        public Seat Seat { get; set; } = default!;
    }

}