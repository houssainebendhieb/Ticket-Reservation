using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TickerReservation.Data;
using TickerReservation.Messages;

using TickerReservation.Models;
using TickerReservation.Models.Dtos;

namespace TickerReservation.Controllers;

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
    [Authorize]
    [HttpPost]
    public async Task<ActionResult<BookingResponse>> Book(
        BookSeatRequest req,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey)
    {
        // 1. Idempotency check — if the key was already processed, replay the stored response
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            var existing = await _db.IdempotencyRecords.FindAsync(idempotencyKey);
            if (existing is not null)
            {
                if (existing.RequestHash != ComputeHash(req))
                    return UnprocessableEntity("Idempotency-Key reused with a different request body");

                return StatusCode(existing.StatusCode,
                    JsonSerializer.Deserialize<BookingResponse>(existing.ResponseJson));
            }
        }

        // 2. Pessimistic locking — serialize concurrent requests for the same seat
        await using var tx = await _db.Database.BeginTransactionAsync();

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

        if (seat.Status != SeatStatus.Available)
        {
            await tx.RollbackAsync();
            return Conflict("seat not available");
        }
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;   // ← the Guid from the JWT

        var booking = new Booking
        {
            SeatId = seat.Id,
            EventId = seat.EventId,
            UserId = userId,
            Status = BookingStatus.Held,
            ExpiresAt = DateTime.UtcNow.AddMinutes(10)
        };
        seat.Status = SeatStatus.Held;
        _db.Bookings.Add(booking);

        var response = new BookingResponse(booking.Id, seat.Id, "Held", booking.ExpiresAt);

        // 3. Store the idempotency record in the SAME transaction (atomic with the booking)
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            _db.IdempotencyRecords.Add(new IdempotencyRecord
            {
                Key = idempotencyKey,
                RequestHash = ComputeHash(req),
                ResponseJson = JsonSerializer.Serialize(response),
                StatusCode = 200
            });
        }

        try
        {
            await _db.SaveChangesAsync();   // saves booking + idempotency record atomically
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            await tx.RollbackAsync();
            return Conflict("seat already taken");
        }

        await tx.CommitAsync();   // lock released here

        // 4. Publish after commit — booking is safely saved
        await _publisher.PublishBookingCreatedAsync(new BookingCreatedMessage(
            booking.Id, seat.Id, seat.EventId, userId, booking.ExpiresAt));

        return Ok(response);
    }

    [Authorize]
    [HttpDelete("{bookingId:guid}")]
    public async Task<IActionResult> DeleteBooking(Guid bookingId)
    {
        var booking = await _db.Bookings
            .Include(b => b.Seat)
            .FirstOrDefaultAsync(b => b.Id == bookingId);

        if (booking is null)
            return NotFound("booking not found");

        // Release the seat
        booking.Seat.Status = SeatStatus.Available;

        // Remove the booking row entirely
        _db.Bookings.Remove(booking);

        await _db.SaveChangesAsync();   // both changes saved in ONE transaction

        return NoContent();   // 204
    }
    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException sql &&
        (sql.Number == 2601 || sql.Number == 2627);

    private static string ComputeHash(BookSeatRequest req)
    {
        var json = JsonSerializer.Serialize(req);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(json));
        return Convert.ToHexString(bytes);
    }
}
