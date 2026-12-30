namespace GichanDiary.Models;

/// <summary>
/// 한 끼. 이어서 먹은 분유와 이유식을 묶은 것으로, 저장하지 않고 필요할 때 계산한다.
/// </summary>
public class Meal
{
    public required BabyEvent First { get; init; }
    public List<BabyEvent> Events { get; } = new();
    public DateTime Start => First.FullDateTime!.Value;
    public bool HasFeeding => Events.Any(e => e.IsFeeding);
    public bool HasSolid => Events.Any(e => e.IsSolid);
}
