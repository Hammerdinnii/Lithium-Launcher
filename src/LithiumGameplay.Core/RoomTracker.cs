namespace LithiumGameplay;

public sealed class RoomTracker
{
    private string? _previousSession;

    public CurrentRoom? Current { get; private set; }

    public void Update(string? id, string? name, string? loadedAt)
    {
        _previousSession ??= loadedAt ?? "";
        Current = string.IsNullOrEmpty(loadedAt) || loadedAt == _previousSession ? null : CurrentRoom.Create(id, name);
    }
}
