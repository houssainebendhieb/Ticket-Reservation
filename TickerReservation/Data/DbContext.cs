using System.Reflection.Emit;
using TickerReservation.Models;
using Microsoft.EntityFrameworkCore;


namespace TickerReservation.Data
{
   
        public class AppDbContext : DbContext
        {
            public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

            public DbSet<Event> Events => Set<Event>();
            public DbSet<Seat> Seats => Set<Seat>();
            public DbSet<Booking> Bookings => Set<Booking>();
            public DbSet<User> Users => Set<User>();
            public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
            public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();


            protected override void OnModelCreating(ModelBuilder modelBuilder)
            {
                base.OnModelCreating(modelBuilder);

                // ---------- Event ----------
                modelBuilder.Entity<Event>(e =>
                {
                    e.HasKey(x => x.Id);
                    e.Property(x => x.Name).IsRequired().HasMaxLength(200);
                    e.Property(x => x.Venue).IsRequired().HasMaxLength(200);
                });

                // ---------- Seat ----------
                modelBuilder.Entity<Seat>(e =>
                {
                    e.HasKey(x => x.Id);
                    e.Property(x => x.SeatNumber).IsRequired().HasMaxLength(10);

                    // One seat number is unique *within an event*
                    e.HasIndex(x => new { x.EventId, x.SeatNumber }).IsUnique();

                    e.HasOne(x => x.Event)
                     .WithMany(ev => ev.Seats)
                     .HasForeignKey(x => x.EventId)
                     .OnDelete(DeleteBehavior.Cascade);
                });

                // ---------- Booking ----------
                modelBuilder.Entity<Booking>(e =>
                {
                    e.HasKey(x => x.Id);
                    e.Property(x => x.UserId).IsRequired().HasMaxLength(100);

                    // 🎯 THE CRITICAL RULE:
                    // A seat can have at most ONE active booking (Held or Paid).
                    // Expired/Cancelled bookings are ignored → seat can be re-booked.
                    e.HasIndex(x => x.SeatId)
                     .IsUnique()
                     .HasFilter("[Status] IN (0, 1)");   // Held = 0, Paid = 1

                    e.HasOne(x => x.Seat)
                     .WithMany(s => s.Bookings)
                     .HasForeignKey(x => x.SeatId)
                     .OnDelete(DeleteBehavior.Restrict); 
                });

            // ---------- IdempotencyRecord ----------
            modelBuilder.Entity<IdempotencyRecord>(e =>
                {
                    e.HasKey(x => x.Key);
                    e.Property(x => x.RequestHash).IsRequired();
                    e.Property(x => x.ResponseJson).IsRequired();
                    e.Property(x => x.StatusCode).IsRequired();
                    e.Property(x => x.CreatedAt).IsRequired();
                });
        }
    }
    
}
