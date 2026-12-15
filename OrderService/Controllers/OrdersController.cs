using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microservices.Shared;
using OrderService.Data;
using OrderService.Models;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace OrderService.Controllers;

[ApiController]
[Route("api/orders")]
[Authorize]
public sealed class OrdersController(OrderDbContext context, IHttpClientFactory httpClientFactory) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<Order>>> GetOrders(CancellationToken cancellationToken)
    {
        return Ok(await context.Orders.AsNoTracking().ToListAsync(cancellationToken));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<Order>> GetOrder(int id, CancellationToken cancellationToken)
    {
        var order = await context.Orders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        return order is null ? NotFound() : Ok(order);
    }

    [HttpPost]
    public async Task<ActionResult<Order>> CreateOrder(CreateOrderRequest request, CancellationToken cancellationToken)
    {
        var userClient = httpClientFactory.CreateClient("UserService");
        using var userRequest = CreateAuthenticatedRequest($"/api/users/{request.UserId}");
        using var userResponse = await SendDependencyRequestAsync(userClient, userRequest, cancellationToken);
        if (userResponse.StatusCode == HttpStatusCode.NotFound)
        {
            return BadRequest(new { message = "User does not exist." });
        }

        if (!userResponse.IsSuccessStatusCode)
        {
            return Problem(statusCode: StatusCodes.Status502BadGateway, title: "UserService could not validate the user.");
        }

        var productClient = httpClientFactory.CreateClient("ProductService");
        using var productRequest = CreateAuthenticatedRequest($"/api/products/{request.ProductId}");
        using var productResponse = await SendDependencyRequestAsync(productClient, productRequest, cancellationToken);
        if (productResponse.StatusCode == HttpStatusCode.NotFound)
        {
            return BadRequest(new { message = "Product does not exist." });
        }

        if (!productResponse.IsSuccessStatusCode)
        {
            return Problem(statusCode: StatusCodes.Status502BadGateway, title: "ProductService could not provide product details.");
        }

        var product = await productResponse.Content.ReadFromJsonAsync<ProductResponse>(cancellationToken: cancellationToken);
        if (product is null)
        {
            return Problem(statusCode: StatusCodes.Status502BadGateway, title: "ProductService returned an invalid product response.");
        }

        var order = new Order
        {
            UserId = request.UserId,
            ProductId = request.ProductId,
            Quantity = request.Quantity,
            TotalAmount = product.Price * request.Quantity,
            OrderDate = DateTime.UtcNow
        };
        context.Orders.Add(order);
        await context.SaveChangesAsync(cancellationToken);

        return CreatedAtAction(nameof(GetOrder), new { id = order.Id }, order);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> DeleteOrder(int id, CancellationToken cancellationToken)
    {
        var order = await context.Orders.FindAsync([id], cancellationToken);
        if (order is null)
        {
            return NotFound();
        }

        context.Orders.Remove(order);
        await context.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    private HttpRequestMessage CreateAuthenticatedRequest(string path)
    {
        var message = new HttpRequestMessage(HttpMethod.Get, path);
        if (Request.Headers.TryGetValue("Authorization", out var authorization))
        {
            message.Headers.TryAddWithoutValidation("Authorization", authorization.ToString());
        }

        return message;
    }

    private static async Task<HttpResponseMessage> SendDependencyRequestAsync(
        HttpClient client,
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        try
        {
            return await client.SendAsync(request, cancellationToken);
        }
        catch (TimeoutRejectedException exception)
        {
            throw ServiceApiException.DependencyTimedOut(exception);
        }
        catch (BrokenCircuitException exception)
        {
            throw ServiceApiException.DependencyCircuitOpen(exception);
        }
        catch (HttpRequestException exception)
        {
            throw ServiceApiException.DependencyUnavailable(exception);
        }
    }

    private sealed class ProductResponse
    {
        public decimal Price { get; init; }
    }
}

public sealed class CreateOrderRequest
{
    [Range(1, int.MaxValue)]
    public int UserId { get; set; }

    [Range(1, int.MaxValue)]
    public int ProductId { get; set; }

    [Range(1, int.MaxValue)]
    public int Quantity { get; set; }
}
