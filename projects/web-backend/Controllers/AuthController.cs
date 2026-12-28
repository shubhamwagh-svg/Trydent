using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using SlitsWebApi.Models;
using SlitsWebApi.Helpers;
using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using System.Linq;

namespace SlitsWebApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        private readonly SlitsDbContext _db;
        private readonly IConfiguration _config;

        public AuthController(SlitsDbContext db, IConfiguration config)
        {
            _db = db;
            _config = config;
        }

        public class LoginRequest
        {
            public string Email { get; set; } = string.Empty;
            public string Password { get; set; } = string.Empty;
            public int? SiteId { get; set; }
        }

        public class RegisterRequest
        {
            public string Email { get; set; } = string.Empty;
            public string Password { get; set; } = string.Empty;
            public string UserName { get; set; } = string.Empty;
            public int SiteId { get; set; }
            public int RoleId { get; set; }
        }

        [HttpGet("sites")]
        public async Task<IActionResult> GetSites()
        {
            // Retrieve list of all sites (Sites is not scoped to a specific site, so global query filters do not apply to it)
            var sites = await _db.Sites.OrderBy(s => s.Id).ToListAsync();
            return Ok(sites);
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginRequest request)
        {
            if (string.IsNullOrEmpty(request.Email) || string.IsNullOrEmpty(request.Password))
                return BadRequest(new { Message = "Email and Password are required." });

            string hashed = SlitsDbContext.HashPassword(request.Password);
            
            // Bypass global query filters during login to find the user in the database
            var user = await _db.Users
                .IgnoreQueryFilters()
                .Include(u => u.Role)
                .FirstOrDefaultAsync(u => u.Email.ToLower() == request.Email.ToLower() && u.PasswordHash == hashed);

            if (user == null)
                return Unauthorized(new { Message = "Invalid email or password." });

            int activeSiteId = user.SiteId;

            var token = GenerateJwtToken(user, activeSiteId);
            await AuditHelper.LogAsync(_db, user.Email, "Login", "Users", "", $"Logged in to site ID {activeSiteId}", "Login Screen");

            return Ok(new
            {
                Message = "Login successful",
                Token = token,
                User = new
                {
                    UserId = user.Id.ToString(),
                    UserName = user.UserName,
                    Email = user.Email,
                    SiteId = activeSiteId,
                    RoleId = user.RoleId.ToString(),
                    RoleName = user.Role?.Name ?? "User"
                }
            });
        }

        [HttpPost("register")]
        public async Task<IActionResult> Register([FromBody] RegisterRequest request)
        {
            if (string.IsNullOrEmpty(request.Email) || string.IsNullOrEmpty(request.Password))
                return BadRequest(new { Message = "Email and Password are required." });

            var exists = await _db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email.ToLower() == request.Email.ToLower());
            if (exists)
                return BadRequest(new { Message = "User already exists." });

            var role = await _db.Roles.FindAsync(request.RoleId);
            if (role == null)
                return BadRequest(new { Message = "Invalid Role ID." });

            var siteExists = await _db.Sites.AnyAsync(s => s.Id == request.SiteId);
            if (!siteExists)
                return BadRequest(new { Message = "Invalid Site ID." });

            var user = new User
            {
                Email = request.Email,
                PasswordHash = SlitsDbContext.HashPassword(request.Password),
                UserName = request.UserName,
                SiteId = request.SiteId,
                RoleId = request.RoleId
            };

            // Temporarily bypass filters if saving context, but for user registration it's explicitly assigned anyway
            _db.Users.Add(user);
            await _db.SaveChangesAsync();

            await AuditHelper.LogAsync(_db, "System", "Register User", "Users", "", $"Created user {user.Email}", "User Setup");

            return Ok(new { Message = "User registered successfully." });
        }

        private string GenerateJwtToken(User user, int activeSiteId)
        {
            var tokenHandler = new JwtSecurityTokenHandler();
            var jwtSecret = _config["Jwt:Key"] ?? "super_secret_slits_key_2026_rfid_logistics_system_9999";
            var key = Encoding.ASCII.GetBytes(jwtSecret);

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Email, user.Email),
                new Claim(ClaimTypes.Role, user.Role?.Name ?? "User"),
                new Claim("SiteId", activeSiteId.ToString())
            };

            var tokenDescriptor = new SecurityTokenDescriptor
            {
                Subject = new ClaimsIdentity(claims),
                Expires = DateTime.UtcNow.AddDays(7),
                SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256Signature),
                Issuer = _config["Jwt:Issuer"] ?? "SlitsIssuer",
                Audience = _config["Jwt:Audience"] ?? "SlitsAudience"
            };

            var token = tokenHandler.CreateToken(tokenDescriptor);
            return tokenHandler.WriteToken(token);
        }
    }
}
