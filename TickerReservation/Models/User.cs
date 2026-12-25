namespace TickerReservation.Models
{
    public class User
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Username { get; set; } = default!;
        public string PasswordHash { get; set; } = default!; // store hashed, never plaintext
        public string Role { get; set; } = "User"; // "Admin" or "User"
    }
}
