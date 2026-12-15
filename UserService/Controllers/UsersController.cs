using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UserService.Data;
using UserService.Models;

namespace UserService.Controllers;

[ApiController]
[Route("api/users")]
[Authorize]
public sealed class UsersController(UserDbContext context) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<User>>> GetUsers(CancellationToken cancellationToken)
    {
        return Ok(await context.Users.AsNoTracking().ToListAsync(cancellationToken));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<User>> GetUser(int id, CancellationToken cancellationToken)
    {
        var user = await context.Users.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        return user is null ? NotFound() : Ok(user);
    }

    [HttpPost]
    public async Task<ActionResult<User>> CreateUser(UserRequest request, CancellationToken cancellationToken)
    {
        if (await context.Users.AnyAsync(x => x.Email == request.Email, cancellationToken))
        {
            return Conflict(new { message = "A user with this email already exists." });
        }

        var user = new User { Name = request.Name, Email = request.Email };
        context.Users.Add(user);
        await context.SaveChangesAsync(cancellationToken);

        return CreatedAtAction(nameof(GetUser), new { id = user.Id }, user);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<User>> UpdateUser(int id, UserRequest request, CancellationToken cancellationToken)
    {
        var user = await context.Users.FindAsync([id], cancellationToken);
        if (user is null)
        {
            return NotFound();
        }

        if (await context.Users.AnyAsync(x => x.Id != id && x.Email == request.Email, cancellationToken))
        {
            return Conflict(new { message = "A user with this email already exists." });
        }

        user.Name = request.Name;
        user.Email = request.Email;
        await context.SaveChangesAsync(cancellationToken);
        return Ok(user);
    }

    [HttpPatch("{id:int}")]
    public async Task<ActionResult<User>> PatchUser(int id, UserPatchRequest request, CancellationToken cancellationToken)
    {
        if (request.Name is null && request.Email is null)
        {
            return BadRequest(new { message = "Provide a name or email to update." });
        }

        var user = await context.Users.FindAsync([id], cancellationToken);
        if (user is null)
        {
            return NotFound();
        }

        if (request.Email is not null && await context.Users.AnyAsync(x => x.Id != id && x.Email == request.Email, cancellationToken))
        {
            return Conflict(new { message = "A user with this email already exists." });
        }

        if (request.Name is not null)
        {
            user.Name = request.Name;
        }

        if (request.Email is not null)
        {
            user.Email = request.Email;
        }

        await context.SaveChangesAsync(cancellationToken);
        return Ok(user);
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteUser(int id, CancellationToken cancellationToken)
    {
        var user = await context.Users.FindAsync([id], cancellationToken);
        if (user is null)
        {
            return NotFound();
        }

        context.Users.Remove(user);
        await context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }
}

public sealed class UserRequest
{
    [Required, StringLength(100, MinimumLength = 1)]
    public string Name { get; set; } = string.Empty;

    [Required, EmailAddress, StringLength(150)]
    public string Email { get; set; } = string.Empty;
}

public sealed class UserPatchRequest
{
    [StringLength(100, MinimumLength = 1)]
    public string? Name { get; set; }

    [EmailAddress, StringLength(150)]
    public string? Email { get; set; }
}
