namespace TickerReservation.Models
{
    public class Seat
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid EventId { get; set; }
        public string SeatNumber { get; set; } = default!;   
        public SeatStatus Status { get; set; } = SeatStatus.Available;

        // For optimistic locking later (Task 6)
        public int Version { get; set; } = 0;

        public Event Event { get; set; } = default!;
        public ICollection<Booking> Bookings { get; set; } = new List<Booking>();
    }

}
