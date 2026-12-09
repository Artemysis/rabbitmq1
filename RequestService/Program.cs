using System.Text.Json.Serialization;
using RequestService;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<WarehouseOptions>(builder.Configuration.GetSection("Warehouse"));
builder.Services.AddSingleton<WarehouseClient>();   // singleton: состояние выключателя и bulkhead общее для всех запросов
builder.Services.AddSingleton<RequestStore>();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

// Операция 1. Проверка наличия запчастей: артикул и количество - хватает ли запчастей.
// GET /api/parts/P-42/availability?quantity=3
app.MapGet("/api/parts/{sku}/availability", async (string sku, int? quantity, WarehouseClient warehouse, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(sku) || quantity is null or <= 0)
        return Results.BadRequest(new { error = "Укажите артикул и количество больше нуля." });

    var result = await warehouse.CheckAsync(sku, quantity.Value, ct);

    return result.Status == AvailabilityStatus.UnknownSku
        ? Results.NotFound(result)
        : Results.Ok(result);   // в том числе Unknown: пользователь получает понятный результат, а не ошибку
});

// Операция 2. Просмотр заявки по номеру. Склад не используется вообще.
// GET /api/requests/REQ-1001
app.MapGet("/api/requests/{number}", (string number, RequestStore store) =>
    store.Find(number) is { } request
        ? Results.Ok(request)
        : Results.NotFound(new { error = $"Заявка {number} не найдена." }));

app.Run();
