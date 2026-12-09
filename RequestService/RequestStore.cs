namespace RequestService;

// Хранилище заявок в памяти: одна заранее подготовленная заявка.
public class RequestStore
{
    private readonly IReadOnlyDictionary<string, RepairRequest> _requests = new Dictionary<string, RepairRequest>
    {
        ["REQ-1001"] = new RepairRequest("REQ-1001", "Замена насоса на скважине Скв-101", "P-42", 3, "Оформлена")
    };

    public RepairRequest? Find(string number) => _requests.GetValueOrDefault(number);
}
