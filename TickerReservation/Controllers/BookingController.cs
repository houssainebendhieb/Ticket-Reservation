using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TickerReservation.Data;
using TickerReservation.Models;
using TickerReservation.Models.Dtos;

namespace TickerReservation.Controllers
{
    [ApiController]
    [Route("api/bookings")]
    public class BookingsController : ControllerBase
    {
        private readonly AppDbContext _db;
        public BookingsController(AppDbContext db) => _db = db;

        // POST /api/bookings
        [HttpPost]
        public async Task<ActionResult<BookingResponse>> Book(BookSeatRequest req)
        {
            // 1. Load seat
            var seat = await _db.Seats.FindAsync(req.SeatId);
            if (seat is null) return NotFound("seat not found");

            // 2. RACY check in C# — two requests can both pass this line
            if (seat.Status != SeatStatus.Available)
                return Conflict("seat not available");

            // 3. Create booking + mark seat held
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
                return Conflict("seat already taken");
            }

            return Ok(new BookingResponse(booking.Id, seat.Id, "Held", booking.ExpiresAt));
        }
        private static bool IsUniqueViolation(DbUpdateException ex)
        {
            // SQL Server: error 2601 (unique index) or 2627 (unique constraint)
            return ex.InnerException is SqlException sql &&
                   (sql.Number == 2601 || sql.Number == 2627);
        }
    }
    }
    
    
