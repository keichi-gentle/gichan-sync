using GichanDiary.Models;
namespace GichanDiary.Services;

public interface ICalculationService
{
    int CalculateDayNumber(DateTime date, DateTime birthDate);
    TimeSpan? GetLastFeedingElapsed(List<BabyEvent> events);
    DateTime? GetNextExpectedFeed_Fixed(BabyEvent lastFeed, TimeSpan fixedInterval);
    DateTime? GetNextExpectedFeed_Average(List<BabyEvent> events, int recentCount);
    double GetDailyFeedTotal(List<BabyEvent> events, DateTime date);
    int GetDailyFeedCount(List<BabyEvent> events, DateTime date);
    TimeSpan? GetAverageFeedingInterval(List<BabyEvent> events, int recentCount);
    /// <summary>한 끼로 묶는 시간(분). 0이면 묶지 않는다.</summary>
    int MealWindowMinutes { get; set; }
    List<Meal> GetMeals(IEnumerable<BabyEvent> events);
    int GetDailySolidTotal(List<BabyEvent> events, DateTime date);
    int GetDailySolidCount(List<BabyEvent> events, DateTime date);
    TimeSpan? GetLastUrineElapsed(List<BabyEvent> events);
    TimeSpan? GetLastStoolElapsed(List<BabyEvent> events);
    DailySummary GetDailySummary(List<BabyEvent> events, DateTime date);
    void CalculateFeedingIntervals(List<BabyEvent> events);
}
