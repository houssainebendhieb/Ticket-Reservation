namespace TickerReservation.Models
{
    public class RefreshToken
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string TokenHash { get; set; } = default!; // SHA-256 hash of the raw token
        public Guid UserId { get; set; }
        public DateTime ExpiresAt { get; set; }
        public bool IsRevoked { get; set; }
        public Guid FamilyId { get; set; } // groups tokens from one login session
    }
}
