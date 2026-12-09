Сервис заявок (`RequestService`) с двумя операциями:

- `GET /api/parts/{sku}/availability?quantity=N` - проверка наличия запчастей;
- `GET /api/requests/{number}` - просмотр заявки по номеру (подготовленная заявка `REQ-1001`).

`WarehouseStub` - заглушка внешнего склада только для локальной проверки (сервис склада писать не требовалось).

```bash
# терминал 1: заглушка склада (порт 5100)
cd WarehouseStub && dotnet run

# терминал 2: сервис заявок (порт 5000)
cd RequestService && dotnet run
```

## Настройки клиента склада

`RequestService/appsettings.json`, секция `Warehouse`:

| Параметр | Значение по умолчанию | Смысл |
|---|---|---|
| `BaseUrl` | `http://localhost:5100` | базовый адрес склада |
| `TimeoutMs` | `2000` | сколько пользователь ждёт ответа склада |
| `MaxConcurrentCalls` | `10` | предел одновременных запросов к складу |
| `FailureThreshold` | `5` | сбоев подряд до размыкания цепи |
| `OpenSeconds` | `30` | сколько цепь остаётся разомкнутой |

## Проверка сценариев

```bash
curl "http://localhost:5000/api/parts/P-42/availability?quantity=3"    # Available
curl "http://localhost:5000/api/parts/P-42/availability?quantity=50"   # Insufficient
curl "http://localhost:5000/api/parts/P-999/availability?quantity=1"   # 404, артикул неизвестен
curl "http://localhost:5000/api/parts/P-SLOW/availability?quantity=1"  # Unknown (Timeout) через ~2 с
curl "http://localhost:5000/api/parts/P-DOWN/availability?quantity=1"  # Unknown (WarehouseUnavailable); после 5 сбоев — CircuitOpen
curl "http://localhost:5000/api/requests/REQ-1001"                     # заявка, отвечает мгновенно даже при медленном складе
```

Чтобы увидеть, что просмотр заявки не зависит от склада: запустите несколько запросов к `P-SLOW`
и во время ожидания выполните `curl` на `/api/requests/REQ-1001`.
