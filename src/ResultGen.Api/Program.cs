using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
// Built-in OpenAPI document generation (Microsoft.AspNetCore.OpenApi).
builder.Services.AddOpenApi();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    // OpenAPI JSON at /openapi/v1.json and the Scalar API explorer at /scalar.
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();

// Makes the compiler-generated Program class visible to WebApplicationFactory<Program> in integration tests.
public partial class Program { }
