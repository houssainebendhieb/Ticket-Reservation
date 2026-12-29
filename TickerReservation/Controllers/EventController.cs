using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TickerReservation.Data;
using TickerReservation.Models;
using TickerReservation.Models.Dtos;
using Microsoft.EntityFrameworkCore;

namespace TickerReservation.Controllers
{
    [ApiController]
    [Route("api/events")]
    public class EventsController : ControllerBase
    {
        private readonly AppDbContext _db;
        public EventsController(AppDbContext db) => _db = db;

        // POST /api/events
        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<ActionResult<EventResponse>> Create(CreateEventRequest req)
        {
            if (req.SeatCount <= 0) return BadRequest("SeatCount must be > 0");

            var ev = new Event
            {
                Name = req.Name,
                Venue = req.Venue,
                EventDate = req.EventDate
            };
            for (int i = 1; i <= req.SeatCount; i++)
                ev.Seats.Add(new Seat { SeatNumber = $"A{i}" });

            _db.Events.Add(ev);
            await _db.SaveChangesAsync();

            return CreatedAtAction(nameof(GetSeats), new { eventId = ev.Id },
                new EventResponse(ev.Id, ev.Name, ev.Venue, ev.EventDate, req.SeatCount));
        }

        // GET /api/events/{eventId}/seats
        [HttpGet("{eventId:guid}/seats")]
        public async Task<ActionResult<List<SeatResponse>>> GetSeats(Guid eventId)
        {
            var seats =  _db.Seats
                .Where(s => s.EventId == eventId)
                .OrderBy(s => s.SeatNumber)
                .Select(s => new SeatResponse(s.Id, s.SeatNumber, s.Status.ToString()))
                .ToList();

            return seats.Count == 0 ? NotFound("event not found") : Ok(seats);
        }

        [HttpGet]
        public async Task<ActionResult<List<EventResponse>>> List()
        {
            var events = await _db.Events
                .Select(e => new EventResponse(e.Id, e.Name, e.Venue, e.EventDate, e.Seats.Count))
                .ToListAsync();
            return Ok(events);
        }

        [Authorize(Roles = "Admin")]
        [HttpDelete("{eventId:guid}")]
        public async Task<IActionResult> DeleteEvent(Guid eventId)
        {
            var ev = await _db.Events.FindAsync(eventId);
            if (ev is null)
                return NotFound("event not found");

            try
            {
                _db.Events.Remove(ev);
                await _db.SaveChangesAsync();
                return NoContent();
            }
            catch (DbUpdateException)
            {
                return Conflict("event has bookings and cannot be deleted");
            }
        }
        [Authorize(Roles = "Admin")]
        [HttpGet("{eventId:guid}/bookings")]
        public async Task<IActionResult> GetEventBookings(Guid eventId)
        {
            var bookings = await _db.Bookings
                .Where(b => b.EventId == eventId)
                .Include(b => b.Seat)
                .OrderBy(b => b.Seat.SeatNumber)
                .Select(b => new
                {
                    BookingId = b.Id,
                    SeatNumber = b.Seat.SeatNumber,
                    b.UserId,
                    Status = b.Status.ToString(),
                    b.CreatedAt,
                    b.ExpiresAt
                })
                .ToListAsync();

            return Ok(bookings);
        }

        
    }
}
