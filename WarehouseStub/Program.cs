// Заглушка внешнего склада для локальной проверки (по контракту GET /v1/parts/{sku}/availability).
// Артикулы:  P-42 — на складе 10 шт.,  P-7 — 1 шт.,  P-SLOW — отвечает через 10 с
// P-DOWN — всегда 503,  остальные — 404.

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var stock = new Dictionary<string, int> { ["P-42"] = 10, ["P-7"] = 1, ["P-SLOW"] = 10 };

app.MapGet("/v1/parts/{sku}/availability", async Task<IResult> (string sku, int quantity, CancellationToken ct) =>
{
    if (quantity <= 0) return Results.BadRequest();
    if (sku == "P-DOWN") return Results.StatusCode(503);
    if (sku == "P-SLOW") await Task.Delay(TimeSpan.FromSeconds(10), ct);
    if (!stock.TryGetValue(sku, out var available)) return Results.NotFound();

    return Results.Ok(new { sku, quantity, available = quantity <= available });
});

app.Run("http://localhost:5100");
