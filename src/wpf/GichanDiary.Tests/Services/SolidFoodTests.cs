using System.Text.Json;
using GichanDiary.Helpers;
using GichanDiary.Models;
using GichanDiary.Services;

namespace GichanDiary.Tests.Services;

public class SolidFoodTests : IDisposable
{
    private static readonly DateTime D = new(2026, 12, 30);
    private readonly CalculationService _calc = new();
    private readonly string _dir = Directory.CreateTempSubdirectory().FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    private static BabyEvent Milk(string t, int ml = 200, int day = 0) => new()
    { Date = D.AddDays(day), Time = TimeSpan.Parse(t), Category = EventCategory.수유, FormulaAmount = ml };

    private static BabyEvent Solid(string t, int g = 130, int day = 0, params Allergen[] a) => new()
    { Date = D.AddDays(day), Time = TimeSpan.Parse(t), Category = EventCategory.이유식, Detail = "이유식", Amount = $"{g}g", SolidAmount = g, SolidCount = 1, Allergens = a.ToList() };

    // ── 끼니 ──

    [Theory]
    [InlineData("12:00", "12:20", 1)]
    [InlineData("12:00", "13:30", 1)]  // 정확히 90분
    [InlineData("12:00", "13:31", 2)]
    public void Meals_SolidThenMilk_JoinWithin90Minutes(string solid, string milk, int expected)
        => Assert.Equal(expected, _calc.GetMeals(new[] { Milk(milk), Solid(solid) }).Count);

    [Fact]
    public void Meals_SameKindNeverJoins()
    {
        Assert.Equal(2, _calc.GetMeals(new[] { Milk("12:00"), Milk("12:30") }).Count);
        Assert.Equal(2, _calc.GetMeals(new[] { Solid("12:00"), Solid("12:30") }).Count);
        // 이유식 → 분유 → 이유식: 세 번째는 새 끼니
        Assert.Equal(2, _calc.GetMeals(new[] { Solid("12:00"), Milk("12:20"), Solid("12:40") }).Count);
    }

    [Fact]
    public void Meals_JoinAcrossMidnight()
        => Assert.Single(_calc.GetMeals(new[] { Solid("23:40"), Milk("00:20", day: 1) }));

    [Fact]
    public void Meals_WindowZero_NeverJoins()
    {
        _calc.MealWindowMinutes = 0;
        Assert.Equal(2, _calc.GetMeals(new[] { Solid("12:00"), Milk("12:00") }).Count);
    }

    [Fact]
    public void Intervals_CountFromMealStart_IncludingSolidOnly()
    {
        var events = new List<BabyEvent> { Milk("07:00"), Solid("10:00"), Milk("10:30"), Solid("14:00") };
        _calc.CalculateFeedingIntervals(events);
        Assert.Null(events[0].FeedingInterval);
        Assert.Equal(TimeSpan.FromHours(3), events[1].FeedingInterval);
        Assert.Null(events[2].FeedingInterval);                          // 이어서 먹은 분유
        Assert.Equal(TimeSpan.FromHours(4), events[3].FeedingInterval);  // 이유식만 먹은 끼니
        Assert.Equal(TimeSpan.FromMinutes(210), _calc.GetAverageFeedingInterval(events, 10));
        Assert.Equal(D.AddHours(17.5), _calc.GetNextExpectedFeed_Average(events, 10));
    }

    [Fact]
    public void DailyTotals_KeepMilkAndSolidSeparate()
    {
        var events = new List<BabyEvent> { Milk("07:00", 200), Solid("10:00", 130), Solid("14:00", 150), Solid("14:00", 99, -1) };
        Assert.Equal(200, _calc.GetDailyFeedTotal(events, D));
        Assert.Equal(1, _calc.GetDailyFeedCount(events, D));
        Assert.Equal(280, _calc.GetDailySolidTotal(events, D));
        Assert.Equal(2, _calc.GetDailySolidCount(events, D));
    }

    // ── 저장 형식 ──

    [Fact]
    public async Task Excel_RoundTrip_KeepsSolidFieldsAndMilkAllergens()
    {
        var path = Path.Combine(_dir, "a.xlsx");
        var svc = new ExcelService();
        var milk = Milk("09:00");
        milk.Allergens = new() { new("배", AllergyStatus.통과) };
        var solid = Solid("12:00", 145, 0, new("소고기", AllergyStatus.통과), new("새우", AllergyStatus.확인중), new("키위", AllergyStatus.불가));
        solid.SolidCount = 2;
        await svc.ExportEventsAsync(path, new() { milk, solid });

        var r = await svc.LoadEventsAsync(path);
        Assert.Equal(EventCategory.이유식, r[1].Category);
        Assert.Equal(145, r[1].SolidAmount);
        Assert.Equal(2, r[1].SolidCount);
        Assert.Equal(solid.Allergens, r[1].Allergens);
        Assert.Equal(milk.Allergens, r[0].Allergens);
        Assert.Null(r[0].SolidAmount);
    }

    [Fact]
    public async Task Excel_Old17ColumnFile_LoadsAndGainsHeadersOnAppend()
    {
        var path = Path.Combine(_dir, "old.xlsx");
        using (var wb = new ClosedXML.Excel.XLWorkbook())
        {
            var ws = wb.Worksheets.Add("Sheet1");
            ws.Cell(1, 1).Value = "일차"; ws.Cell(1, 17).Value = "직후인지";
            ws.Cell(2, 2).Value = D; ws.Cell(2, 3).Value = "07:00"; ws.Cell(2, 4).Value = "수유"; ws.Cell(2, 12).Value = 200;
            wb.SaveAs(path);
        }
        var svc = new ExcelService();
        var old = Assert.Single(await svc.LoadEventsAsync(path));
        Assert.Null(old.SolidAmount);
        Assert.Empty(old.Allergens);

        await svc.AppendEventAsync(path, Solid("12:00"));
        using var after = new ClosedXML.Excel.XLWorkbook(path);
        Assert.Equal("알러지", after.Worksheets.First().Cell(1, 20).GetString());
        Assert.Equal(130, (await svc.LoadEventsAsync(path))[1].SolidAmount);
    }

    [Fact]
    public void Firestore_RoundTrip_KeepsSolidFields()
    {
        var e = Solid("12:00", 145, 0, new("소고기", AllergyStatus.통과), new("새우", AllergyStatus.확인중), new("키위", AllergyStatus.불가));
        using var doc = JsonDocument.Parse(FirestoreService.MapToFirestore(e, "wpf", true));
        var r = FirestoreService.MapFromFirestore(doc.RootElement)!;
        Assert.Equal(EventCategory.이유식, r.Category);
        Assert.Equal(145, r.SolidAmount);
        Assert.Equal(1, r.SolidCount);
        Assert.Equal(e.Allergens, r.Allergens);
    }

    // ── 알러지 집계 ──

    [Fact]
    public void Allergy_LatestDecisionWins_AndKeepsPastReaction()
    {
        var events = new[]
        {
            Solid("12:00", 100, -9, new Allergen("우유", AllergyStatus.불가)),
            Solid("12:00", 100, -5, new Allergen("우유", AllergyStatus.통과)),
            Solid("12:00", 100, -1, new Allergen("우유", AllergyStatus.확인중), new Allergen("새우", AllergyStatus.확인중)),
        };
        var list = AllergySummary.Build(events);
        var milk = list.Single(a => a.Name == "우유");
        Assert.Equal(AllergyStatus.통과, milk.Status);
        Assert.Equal(D.AddDays(-9).AddHours(12), milk.PastReactionDate);
        Assert.Equal(3, milk.Count);
        Assert.Equal(AllergyStatus.확인중, list.Single(a => a.Name == "새우").Status);
        Assert.Same(events[2], list.Single(a => a.Name == "새우").WaitingEvent);
    }

    // ── 위생 통합 ──

    [Fact]
    public void Hygiene_LegacyItemsShowAsGeneral()
    {
        Assert.Equal("일반", HygieneFormat.ToDisplay("세안, 눈꼽청소, 입안청소"));
        Assert.Equal("샤워, 머리감기, 일반, 손발톱", HygieneFormat.ToDisplay("샤워, 머리감기, 세안, 손발톱정리"));
        Assert.False(HygieneFormat.Has("샤워", HygieneFormat.General));
    }
}
