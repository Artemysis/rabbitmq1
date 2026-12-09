using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace RequestService;

// Клиент склада с защитой сервиса заявок от медленного склада
public class WarehouseClient
{
    private readonly HttpClient _http;
    private readonly TimeSpan _timeout;
    private readonly SemaphoreSlim _bulkhead;
    private readonly CircuitBreaker _breaker;
    private readonly ILogger<WarehouseClient> _log;

    public WarehouseClient(IOptions<WarehouseOptions> options, ILogger<WarehouseClient> log)
    {
        var o = options.Value;
        _log = log;
        _timeout = TimeSpan.FromMilliseconds(o.TimeoutMs);
        _bulkhead = new SemaphoreSlim(o.MaxConcurrentCalls, o.MaxConcurrentCalls);
        _breaker = new CircuitBreaker(o.FailureThreshold, TimeSpan.FromSeconds(o.OpenSeconds));

        _http = new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
        {
            BaseAddress = new Uri(o.BaseUrl),          // базовый адрес склада — из настроек
            Timeout = Timeout.InfiniteTimeSpan          // срок ожидания задаём сами (CancelAfter ниже)
        };
    }

    public async Task<AvailabilityResult> CheckAsync(string sku, int quantity, CancellationToken ct)
    {
        // 1. Автоматический выключатель: склад «лежит» — на него не ходим, отвечаем сразу
        if (!_breaker.TryAcquire())
        {
            _log.LogWarning("Склад: цепь разомкнута, запрос по {Sku} не отправлен", sku);
            return Unknown(sku, quantity, UnknownReason.CircuitOpen);
        }

        // 2. Bulkhead: к складу одновременно не больше MaxConcurrentCalls запросов, лишние не ждут в очереди
        if (!_bulkhead.Wait(0))
        {
            _breaker.Release();
            _log.LogWarning("Склад: достигнут предел параллельных запросов, {Sku} отклонён", sku);
            return Unknown(sku, quantity, UnknownReason.WarehouseBusy);
        }

        try
        {
            // 3. Таймаут: пользователь ждёт не дольше TimeoutMs (включая чтение тела ответа)
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(_timeout);

            var url = $"/v1/parts/{Uri.EscapeDataString(sku)}/availability?quantity={quantity}";
            using var response = await _http.GetAsync(url, cts.Token);

            // 4. Разбор ответа строго по контракту склада
            switch (response.StatusCode)
            {
                case HttpStatusCode.OK:
                {
                    var answer = await response.Content.ReadFromJsonAsync<WarehouseAnswer>(cts.Token);
                    if (answer?.Available is null)
                    {
                        _breaker.OnFailure();
                        return Unknown(sku, quantity, UnknownReason.InvalidResponse);
                    }

                    _breaker.OnSuccess();
                    return answer.Available.Value
                        ? new AvailabilityResult(sku, quantity, AvailabilityStatus.Available, UnknownReason.None, "Запчастей достаточно.")
                        : new AvailabilityResult(sku, quantity, AvailabilityStatus.Insufficient, UnknownReason.None, "Запчастей не хватает.");
                }

                case HttpStatusCode.NotFound:      // 404: склад ответил, артикул неизвестен — это не сбой склада
                    _breaker.OnSuccess();
                    return new AvailabilityResult(sku, quantity, AvailabilityStatus.UnknownSku, UnknownReason.None, "Артикул не найден на складе.");

                case HttpStatusCode.BadRequest:    // 400: склад жив, но наш запрос ему не подошёл
                    _breaker.OnSuccess();
                    _log.LogError("Склад вернул 400 на запрос {Url}", url);
                    return Unknown(sku, quantity, UnknownReason.RequestRejected);

                default:                           // 503 и любые другие ответы — наличие неизвестно, это сбой
                    _breaker.OnFailure();
                    _log.LogWarning("Склад ответил {Status} на запрос по {Sku}", (int)response.StatusCode, sku);
                    return Unknown(sku, quantity, (int)response.StatusCode >= 500
                        ? UnknownReason.WarehouseUnavailable
                        : UnknownReason.InvalidResponse);
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // сработал наш таймаут: склад не ответил вовремя
            _breaker.OnFailure();
            _log.LogWarning("Склад не ответил за {Timeout} мс (артикул {Sku})", _timeout.TotalMilliseconds, sku);
            return Unknown(sku, quantity, UnknownReason.Timeout);
        }
        catch (OperationCanceledException)
        {
            // клиент сам отменил запрос - к складу это отношения не имеет
            _breaker.Release();
            throw;
        }
        catch (HttpRequestException ex)
        {
            // склад недоступен: отказ соединения, обрыв и т. п.
            _breaker.OnFailure();
            _log.LogWarning("Склад недоступен: {Message}", ex.Message);
            return Unknown(sku, quantity, UnknownReason.WarehouseUnavailable);
        }
        catch (JsonException ex)
        {
            // ответ 200, но тело не соответствует контракту
            _breaker.OnFailure();
            _log.LogWarning("Некорректный ответ склада: {Message}", ex.Message);
            return Unknown(sku, quantity, UnknownReason.InvalidResponse);
        }
        finally
        {
            _bulkhead.Release();
        }
    }

    private static AvailabilityResult Unknown(string sku, int quantity, UnknownReason reason) =>
        new(sku, quantity, AvailabilityStatus.Unknown, reason, reason switch
        {
            UnknownReason.Timeout => "Склад не ответил вовремя. Наличие выяснить не удалось, повторите проверку позже.",
            UnknownReason.WarehouseUnavailable => "Склад временно недоступен. Наличие выяснить не удалось, повторите проверку позже.",
            UnknownReason.CircuitOpen => "Проверка наличия временно приостановлена: склад недоступен. Повторите позже.",
            UnknownReason.WarehouseBusy => "Склад перегружен запросами. Наличие выяснить не удалось, повторите проверку позже.",
            _ => "Не удалось получить корректный ответ склада. Наличие выяснить не удалось."
        });
}
