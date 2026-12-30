using GichanDiary.Models;
namespace GichanDiary.Services;

public class CalculationService : ICalculationService
{
    public int CalculateDayNumber(DateTime date, DateTime birthDate)
        => (date.Date - birthDate.Date).Days + 1;

    public TimeSpan? GetLastFeedingElapsed(List<BabyEvent> events)
    {
        var last = events.Where(e => e.IsFeeding && e.FullDateTime.HasValue)
            .OrderByDescending(e => e.FullDateTime).FirstOrDefault();
        return last?.FullDateTime.HasValue == true ? DateTime.Now - last.FullDateTime.Value : null;
    }

    public DateTime? GetNextExpectedFeed_Fixed(BabyEvent lastFeed, TimeSpan fixedInterval)
        => lastFeed.FullDateTime?.Add(fixedInterval);

    public DateTime? GetNextExpectedFeed_Average(List<BabyEvent> events, int recentCount)
    {
        var avg = GetAverageFeedingInterval(events, recentCount);
        var last = GetMeals(events).LastOrDefault();
        if (avg == null || last == null) return null;
        return last.Start.Add(avg.Value);
    }

    public double GetDailyFeedTotal(List<BabyEvent> events, DateTime date)
        => events.Where(e => e.IsFeeding && e.Date.Date == date.Date).Sum(e => e.TotalFeedAmount);

    public int GetDailyFeedCount(List<BabyEvent> events, DateTime date)
        => events.Count(e => e.IsFeeding && e.Date.Date == date.Date);

    public int GetDailySolidTotal(List<BabyEvent> events, DateTime date)
        => events.Where(e => e.IsSolid && e.Date.Date == date.Date).Sum(e => e.SolidAmount ?? 0);

    public int GetDailySolidCount(List<BabyEvent> events, DateTime date)
        => events.Count(e => e.IsSolid && e.Date.Date == date.Date);

    public int MealWindowMinutes { get; set; } = 90;

    /// <summary>
    /// 분유와 이유식 기록을 끼니로 묶는다.
    /// 끼니 시작부터 MealWindowMinutes 이내이고, 그 끼니에 아직 없는 종류일 때만 합친다.
    /// 분유끼리, 이유식끼리는 묶지 않으므로 이유식 기록이 없으면 수유 1건 = 1끼다.
    /// </summary>
    public List<Meal> GetMeals(IEnumerable<BabyEvent> events)
    {
        var meals = new List<Meal>();
        Meal? current = null;
        foreach (var e in events.Where(e => (e.IsFeeding || e.IsSolid) && e.FullDateTime.HasValue)
                     .OrderBy(e => e.FullDateTime))
        {
            var joins = current != null && MealWindowMinutes > 0
                && (e.FullDateTime!.Value - current.Start).TotalMinutes <= MealWindowMinutes
                && current.Events.All(x => x.Category != e.Category);
            if (!joins)
            {
                current = new Meal { First = e };
                meals.Add(current);
            }
            current!.Events.Add(e);
        }
        return meals;
    }

    /// <summary>평균 식사텀 (끼니 시작 시각 사이의 간격 평균)</summary>
    public TimeSpan? GetAverageFeedingInterval(List<BabyEvent> events, int recentCount)
    {
        var meals = GetMeals(events);
        if (meals.Count < 2) return null;
        // recentCount <= 0 이면 전체 데이터 사용 (리포트 기간별 평균용)
        var target = recentCount > 0 ? meals.TakeLast(recentCount + 1).ToList() : meals;
        var intervals = target.Zip(target.Skip(1), (a, b) => b.Start - a.Start);
        return TimeSpan.FromTicks((long)intervals.Average(t => t.Ticks));
    }

    public TimeSpan? GetLastUrineElapsed(List<BabyEvent> events)
    {
        var last = events.Where(e => e.Category == EventCategory.배변 && e.HasUrine == true && e.FullDateTime.HasValue)
            .OrderByDescending(e => e.FullDateTime).FirstOrDefault();
        return last?.FullDateTime.HasValue == true ? DateTime.Now - last.FullDateTime.Value : null;
    }

    public TimeSpan? GetLastStoolElapsed(List<BabyEvent> events)
    {
        var last = events.Where(e => e.Category == EventCategory.배변 && e.HasStool == true && e.FullDateTime.HasValue)
            .OrderByDescending(e => e.FullDateTime).FirstOrDefault();
        return last?.FullDateTime.HasValue == true ? DateTime.Now - last.FullDateTime.Value : null;
    }

    /// <summary>
    /// 식사텀(FeedingInterval)을 일괄 계산.
    /// 끼니의 첫 기록에 직전 끼니와의 간격을 넣고, 이어서 먹은 기록과 최초 끼니는 비운다(null).
    /// </summary>
    public void CalculateFeedingIntervals(List<BabyEvent> events)
    {
        Meal? prev = null;
        foreach (var meal in GetMeals(events))
        {
            foreach (var e in meal.Events) e.FeedingInterval = null;
            if (prev != null) meal.First.FeedingInterval = meal.Start - prev.Start;
            prev = meal;
        }
    }

    public DailySummary GetDailySummary(List<BabyEvent> events, DateTime date)
    {
        var dayEvents = events.Where(e => e.Date.Date == date.Date).ToList();
        var feedings = dayEvents.Where(e => e.IsFeeding).ToList();
        var bowels = dayEvents.Where(e => e.Category == EventCategory.배변).ToList();
        return new DailySummary
        {
            Date = date.Date,
            TotalFeedAmount = feedings.Sum(e => e.TotalFeedAmount),
            FormulaCount = feedings.Count(e => e.FormulaAmount > 0),
            BreastfeedCount = feedings.Count(e => e.BreastfeedAmount > 0),
            UrineCount = bowels.Count(e => e.HasUrine == true),
            StoolCount = bowels.Count(e => e.HasStool == true),
            AvgFeedingInterval = GetAverageFeedingInterval(events, 10),
        };
    }
}
