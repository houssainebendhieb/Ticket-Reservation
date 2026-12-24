namespace TickerReservation.Models
{
    public class IdempotencyRecord
    {
        public string Key { get; set; } = default!;          // PK
        public string RequestHash { get; set; } = default!;  // to detect key reuse with different body
        public string ResponseJson { get; set; } = default!; // the original response
        public int StatusCode { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
