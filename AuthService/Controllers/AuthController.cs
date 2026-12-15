using System.ComponentModel.DataAnnotations;
using AuthService.Services;
using Microsoft.AspNetCore.Mvc;

namespace AuthService.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(JwtTokenService tokenService) : ControllerBase
{
    [HttpPost("login")]
    public IActionResult Login(LoginRequest request) 
    {
        if (request.Username == "admin" && request.Password == "admin123")
        {
            return Ok(new { token = tokenService.GenerateToken(1, "admin", "Admin") });
        }

        if (request.Username == "rahul" && request.Password == "rahul123")
        {
            return Ok(new { token = tokenService.GenerateToken(2, "rahul", "User") });
        }

        return Unauthorized(new { message = "Invalid username or password." });
    }
}

public sealed class LoginRequest
{
    [Required]
    public string Username { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;
}
