namespace TickerReservation.UTtest
{
    using System.Net.Http.Json;
    using TickerReservation.Models.Dtos;
    using Xunit;
    using Microsoft.AspNetCore.Mvc.Testing;
    public class ConcurrencyTests : IClassFixture<WebApplicationFactory<Program>>
    {
        private readonly HttpClient _client;
        public ConcurrencyTests(WebApplicationFactory<Program> f) => _client = f.CreateClient();

        [Fact]
        public async Task Only_One_Booking_Wins()
        {
            // 1. create event with 1 seat
            var evResp = await _client.PostAsJsonAsync("/api/events",
                new { name = "Race", venue = "Arena", eventDate = DateTime.UtcNow.AddDays(1), seatCount = 1 });
            var ev = await evResp.Content.ReadFromJsonAsync<EventResponse>();

            var seats = await _client.GetFromJsonAsync<List<SeatResponse>>($"/api/events/{ev!.Id}/seats");
            var seatId = seats!.Single().Id;

            // 2. fire 20 parallel bookings
            var tasks = Enumerable.Range(1, 20).Select(i =>
                _client.PostAsJsonAsync("/api/bookings", new { seatId, userId = $"user{i}" }));

            var responses = await Task.WhenAll(tasks);

            var ok = responses.Count(r => r.StatusCode == System.Net.HttpStatusCode.OK);
            var conflict = responses.Count(r => r.StatusCode == System.Net.HttpStatusCode.Conflict);
            var serverError = responses.Count(r => r.StatusCode == System.Net.HttpStatusCode.InternalServerError);

            // 3. EXPECTED (naive): either multiple 200s (double-booking) OR 500s (unique index crash)
            // This assert will FAIL on the naive code — that's the point of Task 2!
            Assert.True(ok == 1, $"Expected exactly 1 success, got {ok} (conflict={conflict}, 500={serverError})");
            // 🔍 visible even when the test passes
            Console.WriteLine($"RESULT => ok={ok}, conflict={conflict}, 500={serverError}");

            // ✅ strict: Layer 2 must produce exactly 1 OK, 19 Conflict, 0 server errors
            Assert.Equal(1, ok);
            Assert.Equal(19, conflict);
            Assert.Equal(0, serverError);

        }
    }
}
