namespace RequestService;

// Автоматический выключатель (Circuit Breaker).
public class CircuitBreaker
{
    private readonly int _failureThreshold;
    private readonly TimeSpan _openDuration;
    private readonly object _gate = new();

    private int _failures;
    private DateTime? _openedAtUtc;
    private bool _trialInProgress;

    public CircuitBreaker(int failureThreshold, TimeSpan openDuration)
    {
        _failureThreshold = failureThreshold;
        _openDuration = openDuration;
    }

    // Можно ли сейчас отправлять запрос на склад
    public bool TryAcquire()
    {
        lock (_gate)
        {
            if (_openedAtUtc is null) return true;                                   // закрыта
            if (DateTime.UtcNow - _openedAtUtc.Value < _openDuration) return false;  // разомкнута
            if (_trialInProgress) return false;                                      // пробный запрос уже идёт
            _trialInProgress = true;                                                 // полуоткрыта: один пробный запрос
            return true;
        }
    }

    public void OnSuccess()
    {
        lock (_gate)
        {
            _failures = 0;
            _openedAtUtc = null;
            _trialInProgress = false;
        }
    }

    public void OnFailure()
    {
        lock (_gate)
        {
            var wasTrial = _trialInProgress;
            _trialInProgress = false;
            _failures++;
            if (wasTrial || _failures >= _failureThreshold)
                _openedAtUtc = DateTime.UtcNow;
        }
    }

    // Запрос не дошёл до итога не по вине склада
    public void Release()
    {
        lock (_gate) _trialInProgress = false;
    }
}
