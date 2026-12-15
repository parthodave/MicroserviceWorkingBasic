# ASP.NET Core Microservices Learning Lab

This solution follows the practical architecture in the linked tutorial: independent ASP.NET Core services, a gateway, service-owned SQL Server databases, HTTP-based service-to-service calls, and JWT authentication/authorization.

## Architecture

```text
Client
  |
  v
Ocelot API Gateway :7000
  |-- /auth/*   -> AuthService   :6004 (public login)
  |-- /users/*  -> UserService   :6001 -> UserDb
  |-- /products/* -> ProductService :6002 -> ProductDb
  `-- /orders/* -> OrderService  :6003 -> OrderDb
                         |-- HTTP + caller JWT -> UserService
                         `-- HTTP + caller JWT -> ProductService
```

Each business service only accesses its own database. OrderService checks UserService and ProductService over HTTP before saving an order; it does not join across their databases. The gateway validates JWTs, and the business services validate them again. Deleting users is limited to the `Admin` role.

## Requirements and one-time setup

- .NET 11 SDK and runtime (this solution targets `net11.0`). This matches the .NET 11.0.100 SDK and 11.0.0 runtime available on the development machine.
- SQL Server LocalDB, or change each service's `ConnectionStrings:DefaultConnection` to your SQL Server instance. The included connection strings use Windows LocalDB.
- PowerShell, from the solution root, create a strong local JWT signing secret and save it outside the source tree with .NET user-secrets:

```powershell
$bytes = New-Object byte[] 48
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($bytes)
$jwtSecret = [Convert]::ToBase64String($bytes)
$projects = @('AuthService', 'UserService', 'ProductService', 'OrderService', 'ApiGateway')
foreach ($project in $projects) {
    dotnet user-secrets init --project $project
    dotnet user-secrets set 'Jwt:Secret' $jwtSecret --project $project
}
$rng.Dispose()
```

A local secret has already been created for this workspace. The secret itself is not stored in this repository. If you clone/copy this solution elsewhere, run the snippet above there too. Keep one identical secret across all five projects so they can sign/validate the same tokens.

## Create the databases

The three EF Core migrations are included. From the solution root:

```powershell
dotnet tool restore
dotnet ef database update --project UserService --startup-project UserService
dotnet ef database update --project ProductService --startup-project ProductService
dotnet ef database update --project OrderService --startup-project OrderService
```

Each command creates/updates only that service's database (`UserDb`, `ProductDb`, or `OrderDb`). To change a model later, run `dotnet ef migrations add <MigrationName> --project <Service> --startup-project <Service>` and then `dotnet ef database update` for that service.

## Run the services

Open five terminals in the solution root. Start the services in any order; start the gateway after the services if you want to test immediately.

```powershell
dotnet run --project AuthService --launch-profile http
```

```powershell
dotnet run --project UserService --launch-profile http
```

```powershell
dotnet run --project ProductService --launch-profile http
```

```powershell
dotnet run --project OrderService --launch-profile http
```

```powershell
dotnet run --project ApiGateway --launch-profile http
```

OpenAPI JSON is available at `/openapi/v1.json` for AuthService, UserService, ProductService, and OrderService. Health endpoints are `/health`. The gateway intentionally exposes the routed APIs rather than a separate Swagger UI.

## Try the APIs with PowerShell

Login as the normal user and use the returned JWT for protected requests:

```powershell
$login = Invoke-RestMethod 'http://localhost:7000/auth/login' -Method Post -ContentType 'application/json' -Body '{"username":"rahul","password":"rahul123"}'
$headers = @{ Authorization = "Bearer $($login.token)" }
```

Create a user and product, then create an order. The order total is calculated from ProductService's price, not trusted from the request.

```powershell
$user = Invoke-RestMethod 'http://localhost:7000/users' -Method Post -Headers $headers -ContentType 'application/json' -Body '{"name":"Rahul","email":"rahul@example.com"}'
$product = Invoke-RestMethod 'http://localhost:7000/products' -Method Post -Headers $headers -ContentType 'application/json' -Body '{"name":"Laptop","price":55000,"stockQuantity":10}'
$orderBody = @{ userId = $user.id; productId = $product.id; quantity = 2 } | ConvertTo-Json
$order = Invoke-RestMethod 'http://localhost:7000/orders' -Method Post -Headers $headers -ContentType 'application/json' -Body $orderBody
$order
```

The order response should show `totalAmount` of `110000`. OrderService forwarded the caller's JWT to both dependent services.

Authentication/authorization exercises:

- Call `GET http://localhost:7000/users` with `$headers`: success.
- Call that endpoint without a bearer token: `401 Unauthorized`.
- Try deleting a user with Rahul's token: `403 Forbidden`.
- Login as admin using `admin` / `admin123`, then retry the delete: allowed.
- Try a bad login: `401 Unauthorized`.

## What is deliberately classroom-only / still for you to do

- AuthService uses the tutorial's hardcoded demo identities (`admin/admin123` and `rahul/rahul123`). Do not use these credentials or this login implementation in production. A real auth system needs a user store, password hashing, account lifecycle, refresh/revocation strategy, rate limiting, and careful key rotation.
- SQL Server must be available locally; if LocalDB is not installed, install it or update the three connection strings before applying migrations.
- The tutorial's final working example is User/Product/Order plus Auth and Gateway. PaymentService and InventoryService appear in an architecture diagram but are not implemented here.
- This exercise demonstrates synchronous HTTP calls and independent databases; it does not implement a message broker, distributed transactions/saga, service discovery, container orchestration, centralized tracing/metrics, or production deployment. These are natural next lessons after the happy path works.
- HTTP is used for local learning. Use HTTPS and a managed identity/secret store for a real deployment.

## Error handling

All five HTTP hosts use the shared `Microservices.Shared` exception handler. Unhandled exceptions are logged server-side with the endpoint and trace ID, while clients receive a generic `500` Problem Details response without exception messages or stack traces. Expected errors can use `ServiceApiException` to return a safe status, stable error code, and public message. Empty `4xx`/`5xx` responses (including route-not-found and authorization responses) are formatted as Problem Details; existing controller response bodies are left intact.

Problem Details include a `traceId`. Use it to correlate a client response with the server logs. Caller-aborted requests are not converted into `500` responses. OrderService maps downstream connection failures to `502`, an open circuit to `503`, and resilience timeouts to `504`.

To try this in Postman, request a nonexistent path on a service and inspect the `application/problem+json` response and `traceId`. For downstream handling, submit a valid order while UserService or ProductService is stopped; inspect the `502` response, then send repeated requests to exercise the circuit breaker and observe `503`. A dependency that accepts a request but does not respond before the configured timeout should produce `504`.


