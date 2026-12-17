using System.Text.Json.Serialization;
using AvaloniaApplication2.Services;
using PaymentApi.Endpoints;
using PaymentApi.Middleware;
using PaymentApi.Services;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.UseUrls(
    builder.Configuration["ASPNETCORE_URLS"] ??
    "http://127.0.0.1:5001");

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<PaymentApiExceptionHandler>();
builder.Services.AddSingleton<PaymentSessionStore>();
builder.Services.AddSingleton<PhonePeService>();
builder.Services.AddHttpClient<IRazorpayService, RazorpayService>();
builder.Services.AddScoped<IPaymentService, PaymentService>();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapGet("/health", () => TypedResults.Ok(new { status = "ok" }))
    .WithName("GetHealth")
    .WithSummary("Check payment API health")
    .Produces(StatusCodes.Status200OK);

app.MapPaymentEndpoints();

app.Run();
