namespace RequestService;

// Итог проверки наличия. Unknown — наличие выяснить не удалось (склад медленный или недоступен).
public enum AvailabilityStatus { Available, Insufficient, UnknownSku, Unknown }

// Почему наличие неизвестно (нужно для логов и для понятного сообщения пользователю)
public enum UnknownReason { None, Timeout, WarehouseUnavailable, CircuitOpen, WarehouseBusy, InvalidResponse, RequestRejected }

public record AvailabilityResult(string Sku, int Quantity, AvailabilityStatus Status, UnknownReason Reason, string Message);

public record RepairRequest(string Number, string Description, string Sku, int Quantity, string Status);

// Тело ответа склада 200 OK: {"sku":"P-42","quantity":3,"available":true}
public record WarehouseAnswer(string? Sku, int? Quantity, bool? Available);

// Настройки клиента склада (секция "Warehouse" в appsettings.json)
public class WarehouseOptions
{
    public string BaseUrl { get; set; } = "http://localhost:5100";
    public int TimeoutMs { get; set; } = 2000;          // сколько пользователь ждёт ответа склада
    public int MaxConcurrentCalls { get; set; } = 10;   // сколько запросов к складу может быть «в полёте»
    public int FailureThreshold { get; set; } = 5;      // сколько сбоев подряд размыкают цепь
    public int OpenSeconds { get; set; } = 30;          // сколько цепь остаётся разомкнутой
}
