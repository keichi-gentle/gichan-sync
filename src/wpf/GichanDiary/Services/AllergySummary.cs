using GichanDiary.Models;

namespace GichanDiary.Services;

/// <summary>음식 하나의 알러지 확인 결과 (모든 기록에서 집계)</summary>
public class AllergyEntry
{
    public required string Name { get; init; }
    public AllergyStatus Status { get; init; }
    public int Count { get; init; }
    public DateTime LastDate { get; init; }
    /// <summary>지금은 통과지만 과거에 불가였던 경우 그 날짜</summary>
    public DateTime? PastReactionDate { get; init; }
    /// <summary>불가로 적은 가장 최근 기록의 메모</summary>
    public string Memo { get; init; } = "";
    /// <summary>'확인 중'으로 적은 가장 최근 기록 (목록에서 바로 변경할 대상)</summary>
    public BabyEvent? WaitingEvent { get; init; }
}

public static class AllergySummary
{
    /// <summary>
    /// 상태는 가장 최근의 통과/불가를 따르고, 통과/불가 기록이 없으면 확인 중이다.
    /// </summary>
    public static List<AllergyEntry> Build(IEnumerable<BabyEvent> events)
        => events
            .Where(e => e.Allergens.Count > 0 && e.FullDateTime.HasValue)
            .SelectMany(e => e.Allergens.Select(a => (Event: e, Item: a)))
            .GroupBy(x => x.Item.Name)
            .Select(g =>
            {
                var rows = g.OrderByDescending(x => x.Event.FullDateTime).ToList();
                var decided = rows.FirstOrDefault(x => x.Item.Status != AllergyStatus.확인중).Item;
                var status = decided?.Status ?? AllergyStatus.확인중;
                var reaction = rows.FirstOrDefault(x => x.Item.Status == AllergyStatus.불가).Event;
                return new AllergyEntry
                {
                    Name = g.Key,
                    Status = status,
                    Count = rows.Count,
                    LastDate = rows[0].Event.FullDateTime!.Value,
                    PastReactionDate = status == AllergyStatus.통과 ? reaction?.FullDateTime : null,
                    Memo = status == AllergyStatus.불가 ? reaction?.Note ?? "" : "",
                    WaitingEvent = rows.FirstOrDefault(x => x.Item.Status == AllergyStatus.확인중).Event,
                };
            })
            .OrderBy(a => a.Name, StringComparer.CurrentCulture)
            .ToList();
}
