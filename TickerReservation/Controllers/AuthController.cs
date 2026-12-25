
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using TickerReservation.Data;
using TickerReservation.Models;
using TickerReservation.Services;


namespace TickerReservation.Controllers
{
    [ApiController]
    [Route("api/auth")]
    public class AuthController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly TokenService _tokens;

        public AuthController(AppDbContext db, TokenService tokens)
        {
            _db = db;
            _tokens = tokens;
        }

        [HttpPost("register")]
        public async Task<IActionResult> Register(Models.Dtos.RegisterRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Password))
                return BadRequest("Username and password are required");

            if (req.Password.Length < 6)
                return BadRequest("Password must be at least 6 characters");

            var exists = await _db.Users.AnyAsync(u => u.Username == req.Username);
            if (exists)
                return Conflict("Username already taken");

            var hasher = new PasswordHasher<object>();
            var user = new User
            {
                Username = req.Username,
                PasswordHash = hasher.HashPassword(null, req.Password),
                Role = "User"          // ← self-registration always creates a regular User
            };

            _db.Users.Add(user);
            await _db.SaveChangesAsync();

            return Created($"/api/users/{user.Id}", new
            {
                user.Id,
                user.Username,
                user.Role
            });
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login(Models.Dtos.LoginRequest req)
        {
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Username == req.Username);
            if (user is null || !VerifyPassword(req.Password, user.PasswordHash))
                return Unauthorized();

            var accessToken = _tokens.GenerateAccessToken(user);
            var (rawRefresh, refreshEntity) = _tokens.GenerateRefreshToken(user.Id);

            _db.RefreshTokens.Add(refreshEntity);
            await _db.SaveChangesAsync();

            // Refresh token in HttpOnly cookie — path restricted to /api/auth
            Response.Cookies.Append("refreshToken", rawRefresh, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,        // HTTPS only
                SameSite = SameSiteMode.Strict,
                Path = "/api/auth",
                Expires = DateTimeOffset.UtcNow.AddDays(7)
            });

            return Ok(new { accessToken, tokenType = "Bearer", expiresIn = 900 });
        }

        [HttpPost("refresh")]
        public async Task<IActionResult> Refresh()
        {
            if (!Request.Cookies.TryGetValue("refreshToken", out var rawRefresh))
                return Unauthorized();

            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawRefresh)));
            var stored = await _db.RefreshTokens
                .FirstOrDefaultAsync(t => t.TokenHash == hash && !t.IsRevoked && t.ExpiresAt > DateTime.UtcNow);

            if (stored is null)
            {
                // Reuse detection: if the token exists but is revoked, revoke the whole family
                var revoked = await _db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash);
                if (revoked is not null)
                {

                    var family = await _db.RefreshTokens.Where(t => t.FamilyId == revoked.FamilyId).ToListAsync();
                    family.ForEach(t => t.IsRevoked = true);
                    await _db.SaveChangesAsync();
                }
                return Unauthorized();
            }

            // Rotate: revoke old, issue new
            stored.IsRevoked = true;
            var user = await _db.Users.FindAsync(stored.UserId);
            var accessToken = _tokens.GenerateAccessToken(user!);
            var (newRaw, newEntity) = _tokens.GenerateRefreshToken(user!.Id, stored.FamilyId);

            _db.RefreshTokens.Add(newEntity);
            await _db.SaveChangesAsync();

            Response.Cookies.Append("refreshToken", newRaw, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Path = "/api/auth",
                Expires = DateTimeOffset.UtcNow.AddDays(7)
            });

            return Ok(new { accessToken, tokenType = "Bearer", expiresIn = 900 });
        }
        private static bool VerifyPassword(string password, string storedHash)
        {
            var hasher = new PasswordHasher<object>();
            var result = hasher.VerifyHashedPassword(null, storedHash, password);
            return result == PasswordVerificationResult.Success;
        }
    }
}
