using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TickerReservation.Data;
using TickerReservation.Messages;
using TickerReservation.Models;
using TickerReservation.Models.Dtos;

namespace TickerReservation.Controllers
{
    [ApiController]
    [Route("api/bookings")]
    public class BookingsController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly IMessagePublisher _publisher;

        public BookingsController(AppDbContext db, IMessagePublisher publisher)
        {
            _db = db;
            _publisher = publisher;
        }

        [HttpPost]
        public async Task<ActionResult<BookingResponse>> Book(BookSeatRequest req)
        {
            // 🔒 Start a transaction — the lock lives until commit/rollback.
            await using var tx = await _db.Database.BeginTransactionAsync();

            // 🔒 Locked read: other transactions trying to lock this row will WAIT here.
            var seat = await _db.Seats
                .FromSqlRaw(
                    "SELECT * FROM Seats WITH (UPDLOCK, ROWLOCK) WHERE Id = {0}",
                    req.SeatId)
                .FirstOrDefaultAsync();

            if (seat is null)
            {
                await tx.RollbackAsync();
                return NotFound("seat not found");
            }

            // ✅ This check is now SAFE — the row is locked, no one can change it.
            if (seat.Status != SeatStatus.Available)
            {
                await tx.RollbackAsync();
                return Conflict("seat not available");
            }

            var booking = new Booking
            {
                SeatId = seat.Id,
                EventId = seat.EventId,
                UserId = req.UserId,
                Status = BookingStatus.Held,
                ExpiresAt = DateTime.UtcNow.AddMinutes(10)
            };
            seat.Status = SeatStatus.Held;

            _db.Bookings.Add(booking);

            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (IsUniqueViolation(ex))
            {
                // 🛡️ Safety net — should rarely fire now, but keeps the guarantee
                // even if the lock is somehow bypassed (bug, missing transaction, etc.)
                await tx.RollbackAsync();
                return Conflict("seat already taken");
            }

            await tx.CommitAsync();   // 🔓 lock released here → next waiter proceeds
            await _publisher.PublishBookingCreatedAsync(new BookingCreatedMessage(
    booking.Id,
    seat.Id,
    seat.EventId,
    req.UserId,
    booking.ExpiresAt));

            return Ok(new BookingResponse(booking.Id, seat.Id, "Held", booking.ExpiresAt));

        }

        private static bool IsUniqueViolation(DbUpdateException ex) =>
            ex.InnerException is SqlException sql &&
            (sql.Number == 2601 || sql.Number == 2627);
    }
}
    
    
