using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GichanDiary.Models;
using GichanDiary.Services;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.Painting.Effects;
using SkiaSharp;

namespace GichanDiary.ViewModels;

public partial class ReportViewModel : ObservableObject
{
    private readonly ICalculationService _calcService;
    private readonly ISettingsService _settingsService;
    private readonly IDataService _dataService;
    private List<BabyEvent> _allEvents = new();

    // ── Period filter ──────────────────────────────────────
    [ObservableProperty] private string _selectedPeriod = "7일";
    public List<string> PeriodOptions { get; } = new() { "1일", "3일", "7일", "14일", "30일", "전체" };

    // ── Today summary ──────────────────────────────────────
    [ObservableProperty] private string _todayFeed = "0ml / 0회";
    [ObservableProperty] private string _todaySolid = "0g / 0회";
    [ObservableProperty] private string _todayUrineCount = "0";
    [ObservableProperty] private string _todayStoolCount = "0";
    [ObservableProperty] private string _avgFeedInterval = "-";
    [ObservableProperty] private string _avgFeedAmount = "-";
    [ObservableProperty] private string _avgSolidAmount = "-";
    [ObservableProperty] private string _lastHeight = "-";
    [ObservableProperty] private string _lastWeight = "-";

    // ── 알러지 확인 목록 (기간과 상관없이 전체 기록) ───────
    [ObservableProperty] private List<AllergyEntry> _rejectedAllergens = new();
    [ObservableProperty] private List<AllergyEntry> _waitingAllergens = new();
    [ObservableProperty] private List<AllergyEntry> _passedAllergens = new();
    [ObservableProperty] private string _allergyMessage = "";

    // ── Chart 1: 일별 수유/이유식 추이 (Line) ───────────────────
    [ObservableProperty] private ISeries[] _dailyFeedSeries = Array.Empty<ISeries>();
    [ObservableProperty] private Axis[] _dailyFeedXAxes = Array.Empty<Axis>();
    [ObservableProperty] private Axis[] _dailyFeedYAxes = Array.Empty<Axis>();
    [ObservableProperty] private string _dailyFeedSuffix = "";

    // ── Chart 2: 식사텀 분포 (Bar) ─────────────────────────
    [ObservableProperty] private ISeries[] _feedIntervalSeries = Array.Empty<ISeries>();
    [ObservableProperty] private Axis[] _feedIntervalXAxes = Array.Empty<Axis>();
    [ObservableProperty] private Axis[] _feedIntervalYAxes = Array.Empty<Axis>();
    [ObservableProperty] private string _feedIntervalTitle = "식사텀 분포";

    // ── Chart 3: 일별 배변 횟수 (Stacked bar) ──────────────
    [ObservableProperty] private ISeries[] _dailyBowelSeries = Array.Empty<ISeries>();
    [ObservableProperty] private Axis[] _dailyBowelXAxes = Array.Empty<Axis>();
    [ObservableProperty] private Axis[] _dailyBowelYAxes = Array.Empty<Axis>();
    [ObservableProperty] private string _dailyBowelTitle = "일별 배변 횟수";

    // ── Chart 4: 1회 수유/이유식 변화 (Line) ────────────────────
    [ObservableProperty] private ISeries[] _feedAmountSeries = Array.Empty<ISeries>();
    [ObservableProperty] private Axis[] _feedAmountXAxes = Array.Empty<Axis>();
    [ObservableProperty] private Axis[] _feedAmountYAxes = Array.Empty<Axis>();
    [ObservableProperty] private string _feedAmountSuffix = "";

    // ── Chart: 최근 식사텀 추이 (Line, 직선) ────────────────
    [ObservableProperty] private ISeries[] _feedIntervalTrendSeries = Array.Empty<ISeries>();
    [ObservableProperty] private Axis[] _feedIntervalTrendXAxes = Array.Empty<Axis>();
    [ObservableProperty] private Axis[] _feedIntervalTrendYAxes = Array.Empty<Axis>();
    [ObservableProperty] private string _feedIntervalTrendTitle = "최근 식사텀 추이";

    // ── Chart 5: 카테고리별 이벤트 비율 (Pie) ──────────────
    [ObservableProperty] private ISeries[] _categoryPieSeries = Array.Empty<ISeries>();
    [ObservableProperty] private string _categoryPieTitle = "카테고리별 이벤트 비율";

    // ── Chart 6: 일별 카테고리별 이벤트 비율 (Stacked bar) ──
    [ObservableProperty] private ISeries[] _dailyCategorySeries = Array.Empty<ISeries>();
    [ObservableProperty] private Axis[] _dailyCategoryXAxes = Array.Empty<Axis>();
    [ObservableProperty] private Axis[] _dailyCategoryYAxes = Array.Empty<Axis>();
    [ObservableProperty] private string _dailyCategoryTitle = "일별 이벤트 현황";

    // ── Chart 7: 키/몸무게 변화량 (Line, 왼쪽 cm / 오른쪽 kg) ──
    [ObservableProperty] private ISeries[] _bodySeries = Array.Empty<ISeries>();
    [ObservableProperty] private Axis[] _bodyXAxes = Array.Empty<Axis>();
    [ObservableProperty] private Axis[] _bodyYAxes = Array.Empty<Axis>();
    [ObservableProperty] private string _bodySuffix = "";

    // ── Shared chart colors (테마별 — 생성 시 결정) ─────────
    private static readonly SKTypeface KoreanTypeface = SKTypeface.FromFamilyName("Malgun Gothic");
    private static readonly SKColor FeedColor = SKColor.Parse("#1E8070");
    private static readonly SKColor BowelColor = SKColor.Parse("#B88020");
    private static readonly SKColor MealColor = SKColor.Parse("#A09070");  // 식사텀(분유+이유식 통합)
    private static readonly SKColor UrineColor = SKColor.Parse("#D4B840");
    private static readonly SKColor StoolColor = SKColor.Parse("#8B4513");

    // 축/범례 색상 — ViewModel 생성 시 테마에 따라 결정
    private readonly SKColor LabelColor;
    private readonly SKColor GridColor;
    private readonly SKColor SolidColor;
    private readonly SKColor HeightColor;

    // 툴팁: 고정색 (짙은 남색 배경 + 밝은 글자 → 양 테마 OK)
    public SolidColorPaint TooltipBgPaint { get; } = new(new SKColor(0x2C, 0x34, 0x48));
    public SolidColorPaint TooltipTextPaint { get; } = new(new SKColor(0xE8, 0xEC, 0xF0))
    {
        SKTypeface = SKTypeface.FromFamilyName("Malgun Gothic")
    };
    // 범례: 테마별
    public SolidColorPaint LegendTextPaint { get; }

    public ReportViewModel(ICalculationService calcService, ISettingsService settingsService, IDataService dataService)
    {
        _calcService = calcService;
        _settingsService = settingsService;
        _dataService = dataService;

        var isDark = _settingsService.Load().Theme == "Dark";
        if (isDark)
        {
            // Dark: 밝은 회색 축 라벨, 어두운 그리드
            LabelColor = new SKColor(0xA0, 0xB0, 0xC0);
            GridColor = new SKColor(0x3A, 0x42, 0x58);
            SolidColor = SKColor.Parse("#BC82A2");
            HeightColor = SKColor.Parse("#A578CC");
        }
        else
        {
            // Light: 진한 글자, 밝은 그리드
            LabelColor = new SKColor(0x30, 0x38, 0x48);
            GridColor = new SKColor(0xA0, 0xA8, 0xB4);
            SolidColor = SKColor.Parse("#6A3456");
            HeightColor = SKColor.Parse("#604080");
        }
        LegendTextPaint = new SolidColorPaint(LabelColor) { SKTypeface = KoreanTypeface };
    }

    // ── Public entry point ─────────────────────────────────
    public void Refresh(List<BabyEvent> events)
    {
        _allEvents = events;
        RefreshAllergies();
        RefreshCharts();
    }

    // ── 알러지 확인 목록 ───────────────────────────────────
    private void RefreshAllergies()
    {
        var all = AllergySummary.Build(_allEvents);
        RejectedAllergens = all.Where(a => a.Status == AllergyStatus.불가).ToList();
        WaitingAllergens = all.Where(a => a.Status == AllergyStatus.확인중).ToList();
        PassedAllergens = all.Where(a => a.Status == AllergyStatus.통과).ToList();
    }

    [RelayCommand]
    private Task PassAllergen(AllergyEntry entry) => ChangeAllergenAsync(entry, AllergyStatus.통과);

    [RelayCommand]
    private Task RejectAllergen(AllergyEntry entry) => ChangeAllergenAsync(entry, AllergyStatus.불가);

    /// <summary>'확인 중'으로 적은 가장 최근 기록의 상태를 바꿔 저장한다.</summary>
    private async Task ChangeAllergenAsync(AllergyEntry entry, AllergyStatus status)
    {
        var evt = entry.WaitingEvent;
        if (evt == null) return;

        var before = evt.Allergens;
        evt.Allergens = before.Select(a => a.Name == entry.Name ? a with { Status = status } : a).ToList();
        try
        {
            await _dataService.UpdateEventAsync(evt);
            AllergyMessage = $"{entry.Name}: {AllergenFormat.ToText(status)}(으)로 변경했습니다.";
            LogService.Event($"알러지 변경: {entry.Name} {AllergenFormat.ToText(status)} ({evt.FullDateTime:yyyy/MM/dd HH:mm})");
        }
        catch (Exception ex)
        {
            evt.Allergens = before;
            AllergyMessage = $"변경 실패: {ex.Message}";
            LogService.System($"알러지 변경 실패: {ex.Message}");
        }
        RefreshAllergies();
    }

    private Axis[] MakeYAxes(string? name = null) => new Axis[]
    {
        new Axis
        {
            LabelsPaint = new SolidColorPaint(LabelColor),
            SeparatorsPaint = new SolidColorPaint(GridColor),
            TextSize = 15,
            Name = name ?? "",
            NamePaint = name != null ? new SolidColorPaint(LabelColor) : null,
            NameTextSize = 15
        }
    };

    [RelayCommand]
    private void SetPeriod(string period) => SelectedPeriod = period;

    partial void OnSelectedPeriodChanged(string value) => RefreshCharts();

    // ── Core refresh ───────────────────────────────────────
    private void RefreshCharts()
    {
        var filtered = FilterByPeriod(_allEvents);
        CategoryPieTitle = $"카테고리별 이벤트 비율 ({SelectedPeriod})";
        UpdateTodaySummary(filtered);
        AvgFeedAmount = DailyAverage(filtered.Where(e => e.IsFeeding), e => e.TotalFeedAmount, "ml");
        AvgSolidAmount = DailyAverage(filtered.Where(e => e.IsSolid), e => e.SolidAmount ?? 0, "g");
        BuildDailyFeedChart(filtered);
        BuildFeedIntervalTrendChart(filtered);
        BuildFeedIntervalChart(filtered);
        BuildDailyBowelChart(filtered);
        BuildFeedAmountChart(filtered);
        BuildCategoryPieChart(filtered);
        BuildDailyCategoryChart(filtered);
        BuildBodyChart(filtered);
    }

    /// <summary>기록이 있는 날의 하루 합계 평균</summary>
    private static string DailyAverage(IEnumerable<BabyEvent> events, Func<BabyEvent, int> amount, string unit)
    {
        var totals = events.GroupBy(e => e.Date.Date).Select(g => g.Sum(amount)).ToList();
        return totals.Count > 0 ? $"{totals.Average():0}{unit}" : "-";
    }

    /// <summary>수유/이유식 선. X는 라벨 순번이라 두 선이 같은 시간 축을 쓰고, 빈 날은 이어서 그린다.</summary>
    private static LineSeries<ObservablePoint> AmountLine(string name, string unit, SKColor color,
        IEnumerable<ObservablePoint> points, string[] labels, double size) => new()
    {
        Values = points.ToArray(),
        Stroke = new SolidColorPaint(color, 2),
        Fill = null,
        LineSmoothness = 0,
        GeometrySize = size,
        GeometryStroke = new SolidColorPaint(color, 2),
        GeometryFill = new SolidColorPaint(color),
        Name = $"{name} ({unit})",
        YToolTipLabelFormatter = p => $"{labels[(int)p.Model!.X!.Value]}  {name} {p.Model.Y:0}{unit}"
    };

    // ── Period filter ──────────────────────────────────────
    private List<BabyEvent> FilterByPeriod(List<BabyEvent> events)
    {
        if (SelectedPeriod == "전체") return events;

        int days = SelectedPeriod switch
        {
            "1일" => 1,
            "3일" => 3,
            "7일" => 7,
            "14일" => 14,
            "30일" => 30,
            _ => 7
        };

        var cutoff = DateTime.Today.AddDays(-(days - 1));
        return events.Where(e => e.Date >= cutoff).ToList();
    }

    // ── Today summary ──────────────────────────────────────
    private void UpdateTodaySummary(List<BabyEvent> filtered)
    {
        var now = DateTime.Now;
        var summary = _calcService.GetDailySummary(_allEvents, now);
        // 리포트: 기간 필터된 전체 데이터 기반 평균 (recentCount=0 → 전체)
        var avgInterval = _calcService.GetAverageFeedingInterval(filtered, 0);

        TodayFeed = $"{_calcService.GetDailyFeedTotal(_allEvents, now):0}ml / {_calcService.GetDailyFeedCount(_allEvents, now)}회";
        TodaySolid = $"{_calcService.GetDailySolidTotal(_allEvents, now)}g / {_calcService.GetDailySolidCount(_allEvents, now)}회";
        TodayUrineCount = $"{summary.UrineCount}";
        TodayStoolCount = $"{summary.StoolCount}";
        AvgFeedInterval = avgInterval.HasValue
            ? $"{(int)avgInterval.Value.TotalHours} : {avgInterval.Value.Minutes:D2}"
            : "-";

        // 신체 최신 데이터
        var bodyEvents = _allEvents
            .Where(e => e.Category == EventCategory.신체측정 && e.FullDateTime.HasValue)
            .OrderByDescending(e => e.FullDateTime).ToList();
        var hEvt = bodyEvents.FirstOrDefault(e => e.Detail?.Contains("키") == true);
        var wEvt = bodyEvents.FirstOrDefault(e => e.Detail?.Contains("몸무게") == true);
        LastHeight = ExtractValue(hEvt, @"키\s*([\d.]+cm)");
        LastWeight = ExtractValue(wEvt, @"몸무게\s*([\d.]+kg)");
    }

    private static string ExtractValue(BabyEvent? e, string pattern)
    {
        if (e == null || string.IsNullOrEmpty(e.Detail)) return "-";
        var m = System.Text.RegularExpressions.Regex.Match(e.Detail, pattern);
        return m.Success ? m.Groups[1].Value : "-";
    }

    // ── Chart 1: 일별 수유/이유식 추이 ─────────────────────
    private void BuildDailyFeedChart(List<BabyEvent> events)
    {
        var days = events.Where(e => e.IsFeeding || e.IsSolid)
            .GroupBy(e => e.Date.Date).OrderBy(g => g.Key).ToList();
        var labels = days.Select(g => g.Key.ToString("M/d")).ToArray();

        IEnumerable<ObservablePoint> Points(Func<BabyEvent, bool> kind, Func<BabyEvent, int> amount)
            => days.Select((g, i) => (Items: g.Where(kind).ToList(), i))
                .Where(x => x.Items.Count > 0)
                .Select(x => new ObservablePoint(x.i, x.Items.Sum(amount)));

        DailyFeedSuffix = days.Count == 0 ? " 데이터 없음" : "";
        DailyFeedSeries = new ISeries[]
        {
            AmountLine("수유", "ml", FeedColor, Points(e => e.IsFeeding, e => e.TotalFeedAmount), labels, 8),
            AmountLine("이유식", "g", SolidColor, Points(e => e.IsSolid, e => e.SolidAmount ?? 0), labels, 8),
        };

        DailyFeedXAxes = new Axis[]
        {
            new Axis
            {
                Labels = labels,
                LabelsPaint = new SolidColorPaint(LabelColor),
                SeparatorsPaint = new SolidColorPaint(GridColor),
                TextSize = 15,
                LabelsRotation = labels.Length > 14 ? 45 : 0
            }
        };

        DailyFeedYAxes = MakeYAxes("ml · g");
    }

    // ── Chart 2: 식사텀 분포 ───────────────────────────────
    private void BuildFeedIntervalChart(List<BabyEvent> events)
    {
        var intervals = _calcService.GetMeals(events)
            .Select(m => m.First.FeedingInterval)
            .Where(t => t is { TotalHours: > 0 and < 12 })
            .Select(t => t!.Value.TotalMinutes)
            .ToList();

        // Group into 30-min buckets: ~1h, ~1.5h, ~2h, ~2.5h, ~3h, ~3.5h, ~4h, ~4.5h, 5h+
        var bucketLabels = new[] { "~1h", "~1.5h", "~2h", "~2.5h", "~3h", "~3.5h", "~4h", "~4.5h", "5h+" };
        var bucketCounts = new double[9];

        foreach (var mins in intervals)
        {
            int idx = mins switch
            {
                < 75 => 0,    // ~1h (0-75min)
                < 105 => 1,   // ~1.5h (75-105)
                < 135 => 2,   // ~2h (105-135)
                < 165 => 3,   // ~2.5h (135-165)
                < 195 => 4,   // ~3h (165-195)
                < 225 => 5,   // ~3.5h (195-225)
                < 255 => 6,   // ~4h (225-255)
                < 285 => 7,   // ~4.5h (255-285)
                _ => 8        // 5h+
            };
            bucketCounts[idx]++;
        }

        FeedIntervalTitle = "식사텀 분포" + (intervals.Count == 0 ? " 데이터 없음" : "");
        FeedIntervalSeries = new ISeries[]
        {
            new ColumnSeries<double>
            {
                Values = bucketCounts,
                Fill = new SolidColorPaint(MealColor),
                Stroke = null,
                Name = "식사텀 분포",
                MaxBarWidth = 30,
                YToolTipLabelFormatter = point => $"{bucketLabels[(int)point.Index]}: {point.Coordinate.PrimaryValue:0}건"
            }
        };

        FeedIntervalXAxes = new Axis[]
        {
            new Axis
            {
                Labels = bucketLabels,
                LabelsPaint = new SolidColorPaint(LabelColor),
                SeparatorsPaint = new SolidColorPaint(GridColor),
                TextSize = 12
            }
        };
        FeedIntervalYAxes = MakeYAxes();
    }

    // ── Chart 3: 일별 배변 횟수 ────────────────────────────
    private void BuildDailyBowelChart(List<BabyEvent> events)
    {
        var bowelEvents = events.Where(e => e.Category == EventCategory.배변).ToList();
        var grouped = bowelEvents
            .GroupBy(e => e.Date.Date)
            .OrderBy(g => g.Key)
            .ToList();

        var dates = grouped.Select(g => g.Key).ToArray();
        var urineValues = grouped.Select(g => (double)g.Count(e => e.HasUrine == true)).ToArray();
        var stoolValues = grouped.Select(g => (double)g.Count(e => e.HasStool == true)).ToArray();

        DailyBowelTitle = "일별 배변 횟수" + (grouped.Count == 0 ? " 데이터 없음" : "");

        // Grouped bar (나란히) — 소변+대변 동시 기록 가능하므로 Stacked보다 정확
        DailyBowelSeries = new ISeries[]
        {
            new ColumnSeries<double>
            {
                Values = urineValues,
                Fill = new SolidColorPaint(UrineColor),
                Stroke = null,
                Name = "소변",
                MaxBarWidth = 18,
                YToolTipLabelFormatter = point => $"소변: {point.Coordinate.PrimaryValue:0}회"
            },
            new ColumnSeries<double>
            {
                Values = stoolValues,
                Fill = new SolidColorPaint(StoolColor),
                Stroke = null,
                Name = "대변",
                MaxBarWidth = 18,
                YToolTipLabelFormatter = point => $"대변: {point.Coordinate.PrimaryValue:0}회"
            }
        };

        DailyBowelXAxes = new Axis[]
        {
            new Axis
            {
                Labels = dates.Select(d => d.ToString("M/d")).ToArray(),
                LabelsPaint = new SolidColorPaint(LabelColor),
                SeparatorsPaint = new SolidColorPaint(GridColor),
                TextSize = 12,
                LabelsRotation = dates.Length > 14 ? 45 : 0
            }
        };
        DailyBowelYAxes = MakeYAxes();
    }

    // ── Chart 4: 1회 수유/이유식 변화 추이 ─────────────────
    private void BuildFeedAmountChart(List<BabyEvent> events)
    {
        var amounts = events
            .Where(e => e.FullDateTime.HasValue && (e.TotalFeedAmount > 0 || e.SolidAmount > 0) && (e.IsFeeding || e.IsSolid))
            .OrderBy(e => e.FullDateTime)
            .ToList();
        var fullLabels = amounts.Select(e => e.FullDateTime!.Value.ToString("M/d H:mm")).ToArray();

        IEnumerable<ObservablePoint> Points(bool solid) => amounts
            .Select((e, i) => (Event: e, Index: i))
            .Where(x => x.Event.IsSolid == solid)
            .Select(x => new ObservablePoint(x.Index, solid ? x.Event.SolidAmount : x.Event.TotalFeedAmount));

        FeedAmountSuffix = amounts.Count == 0 ? " 데이터 없음" : "";
        FeedAmountSeries = new ISeries[]
        {
            AmountLine("수유", "ml", FeedColor, Points(false), fullLabels, 6),
            AmountLine("이유식", "g", SolidColor, Points(true), fullLabels, 6),
        };

        // X축: 데이터 많으면 적절 간격으로 라벨 표시 (최대 20개)
        var maxLabels = 20;
        var step = Math.Max(1, fullLabels.Length / maxLabels);
        var axisLabels = fullLabels.Select((l, i) => i % step == 0 ? l : "").ToArray();

        FeedAmountXAxes = new Axis[]
        {
            new Axis
            {
                Labels = axisLabels.Length > 0 ? axisLabels : new[] { "" },
                LabelsPaint = new SolidColorPaint(LabelColor),
                SeparatorsPaint = new SolidColorPaint(GridColor),
                TextSize = 11,
                LabelsRotation = 45
            }
        };
        FeedAmountYAxes = MakeYAxes("ml · g");
    }

    // ── Chart: 최근 식사텀 추이 (Line, 직선) ────────────────
    private void BuildFeedIntervalTrendChart(List<BabyEvent> events)
    {
        var points = _calcService.GetMeals(events)
            .Where(m => m.First.FeedingInterval is { TotalHours: > 0 and <= 24 })
            .Select(m => (Date: m.Start, Hours: m.First.FeedingInterval!.Value.TotalHours))
            .ToList();

        var values = points.Select(p => p.Hours).ToArray();
        var fullLabels = points.Select(p => p.Date.ToString("M/d H:mm")).ToArray();

        FeedIntervalTrendTitle = "최근 식사텀 추이" + (values.Length == 0 ? " 데이터 없음" : "");
        FeedIntervalTrendSeries = new ISeries[]
        {
            new LineSeries<double>
            {
                Values = values,
                Stroke = new SolidColorPaint(MealColor, 2),
                Fill = null,
                GeometrySize = 6,
                GeometryStroke = new SolidColorPaint(MealColor, 2),
                GeometryFill = new SolidColorPaint(MealColor),
                LineSmoothness = 0, // 직선
                Name = "식사텀",
                YToolTipLabelFormatter = point =>
                {
                    var idx = (int)point.Index;
                    var timeLabel = idx >= 0 && idx < fullLabels.Length ? fullLabels[idx] : "";
                    var h = (int)point.Coordinate.PrimaryValue;
                    var m = (int)((point.Coordinate.PrimaryValue - h) * 60);
                    return $"{timeLabel}  {h}시간 {m}분";
                }
            }
        };

        var maxLabels = 20;
        var step = Math.Max(1, fullLabels.Length / maxLabels);
        var axisLabels = fullLabels.Select((l, i) => i % step == 0 ? l : "").ToArray();

        FeedIntervalTrendXAxes = new Axis[]
        {
            new Axis
            {
                Labels = axisLabels.Length > 0 ? axisLabels : new[] { "" },
                LabelsPaint = new SolidColorPaint(LabelColor),
                SeparatorsPaint = new SolidColorPaint(GridColor),
                TextSize = 11,
                LabelsRotation = 45
            }
        };
        FeedIntervalTrendYAxes = MakeYAxes("h");
    }

    // ── Chart 5: 카테고리별 이벤트 비율 ────────────────────
    private void BuildCategoryPieChart(List<BabyEvent> events)
    {
        var categoryColors = new Dictionary<EventCategory, SKColor>
        {
            { EventCategory.수유, SKColor.Parse("#1E8070") },
            { EventCategory.이유식, SolidColor },
            { EventCategory.배변, SKColor.Parse("#B88020") },
            { EventCategory.위생관리, SKColor.Parse("#305898") },
            { EventCategory.신체측정, SKColor.Parse("#704890") },
            { EventCategory.건강관리, SKColor.Parse("#A04040") },
            { EventCategory.기타, SKColor.Parse("#506068") }
        };

        var categoryNames = new Dictionary<EventCategory, string>
        {
            { EventCategory.수유, "수유" },
            { EventCategory.이유식, "이유식" },
            { EventCategory.배변, "배변" },
            { EventCategory.위생관리, "위생" },
            { EventCategory.신체측정, "신체" },
            { EventCategory.건강관리, "건강" },
            { EventCategory.기타, "기타" }
        };

        var grouped = events
            .GroupBy(e => e.Category)
            .Where(g => g.Any())
            .OrderByDescending(g => g.Count())
            .ToList();

        var series = new List<ISeries>();
        foreach (var g in grouped)
        {
            var color = categoryColors.GetValueOrDefault(g.Key, SKColor.Parse("#506068"));
            var name = categoryNames.GetValueOrDefault(g.Key, g.Key.ToString());
            var count = g.Count();
            series.Add(new PieSeries<double>
            {
                Values = new[] { (double)count },
                Fill = new SolidColorPaint(color),
                Name = name,
                DataLabelsPaint = new SolidColorPaint(LabelColor) { SKTypeface = KoreanTypeface },
                DataLabelsSize = 13,
                InnerRadius = 50,
                ToolTipLabelFormatter = point => $"{name}: {point.Coordinate.PrimaryValue:0}건 ({point.StackedValue?.Share ?? 0:P0})"
            });
        }

        CategoryPieSeries = series.ToArray();
        CategoryPieTitle = "카테고리별 이벤트 비율" + (series.Count == 0 ? " 데이터 없음" : "");
    }

    // ── Chart 6: 일별 카테고리별 이벤트 비율 ─────────────────
    private void BuildDailyCategoryChart(List<BabyEvent> events)
    {
        var categoryColors = new Dictionary<EventCategory, SKColor>
        {
            { EventCategory.수유, SKColor.Parse("#1E8070") },
            { EventCategory.이유식, SolidColor },
            { EventCategory.배변, SKColor.Parse("#B88020") },
            { EventCategory.위생관리, SKColor.Parse("#305898") },
            { EventCategory.신체측정, SKColor.Parse("#704890") },
            { EventCategory.건강관리, SKColor.Parse("#A04040") },
            { EventCategory.기타, SKColor.Parse("#506068") }
        };
        var categoryNames = new Dictionary<EventCategory, string>
        {
            { EventCategory.수유, "수유" },
            { EventCategory.이유식, "이유식" },
            { EventCategory.배변, "배변" },
            { EventCategory.위생관리, "위생" },
            { EventCategory.신체측정, "신체" },
            { EventCategory.건강관리, "건강" },
            { EventCategory.기타, "기타" }
        };

        var grouped = events
            .GroupBy(e => e.Date.Date)
            .OrderBy(g => g.Key)
            .ToList();

        if (grouped.Count == 0)
        {
            DailyCategoryTitle = "일별 이벤트 현황 데이터 없음";
            DailyCategorySeries = Array.Empty<ISeries>();
            DailyCategoryXAxes = Array.Empty<Axis>();
            DailyCategoryYAxes = Array.Empty<Axis>();
            return;
        }

        DailyCategoryTitle = "일별 이벤트 현황";

        var dates = grouped.Select(g => g.Key).ToArray();
        var seriesList = new List<ISeries>();

        foreach (var cat in categoryColors.Keys)
        {
            var values = grouped.Select(g => (double)g.Count(e => e.Category == cat)).ToArray();
            if (values.All(v => v == 0)) continue;

            var color = categoryColors[cat];
            seriesList.Add(new ColumnSeries<double>
            {
                Values = values,
                Fill = new SolidColorPaint(color),
                Stroke = null,
                Name = categoryNames[cat],
                MaxBarWidth = 16,
                YToolTipLabelFormatter = point => $"{categoryNames[cat]}: {point.Coordinate.PrimaryValue:0}건"
            });
        }

        DailyCategorySeries = seriesList.ToArray();
        DailyCategoryXAxes = new Axis[]
        {
            new Axis
            {
                Labels = dates.Select(d => d.ToString("M/d")).ToArray(),
                LabelsPaint = new SolidColorPaint(LabelColor) { SKTypeface = KoreanTypeface },
                SeparatorsPaint = new SolidColorPaint(GridColor),
                TextSize = 15,
                LabelsRotation = dates.Length > 14 ? 45 : 0
            }
        };
        DailyCategoryYAxes = MakeYAxes();
    }

    // ── Chart 7: 키/몸무게 변화량 ──────────────────────────
    private void BuildBodyChart(List<BabyEvent> filtered)
    {
        // 14일 이하 기간은 전체에서 최근 10개 (측정 주기가 길어 짧은 기간엔 데이터 부족)
        var shortPeriod = SelectedPeriod is "1일" or "3일" or "7일" or "14일";
        var data = (shortPeriod ? _allEvents : filtered)
            .Where(e => e.Category == EventCategory.신체측정 && e.FullDateTime.HasValue)
            .OrderBy(e => e.FullDateTime)
            .Select(e => (Date: e.FullDateTime!.Value,
                Height: ParseBody(e.Detail, @"키\s*([\d.]+)"),
                Weight: ParseBody(e.Detail, @"몸무게\s*([\d.]+)")))
            .Where(x => x.Height.HasValue || x.Weight.HasValue)
            .ToList();
        if (shortPeriod && data.Count > 10) data = data.Skip(data.Count - 10).ToList();
        var labels = data.Select(x => x.Date.ToString("M/d")).ToArray();

        BodySuffix = (shortPeriod ? " 최근 10개 고정 (14일 이하 선택)" : "") + (data.Count == 0 ? " 데이터 없음" : "");

        LineSeries<ObservablePoint> Line(string name, string unit, SKColor color, Func<int, double?> value, int axis) => new()
        {
            Values = Enumerable.Range(0, data.Count).Where(i => value(i).HasValue)
                .Select(i => new ObservablePoint(i, value(i))).ToArray(),
            Stroke = new SolidColorPaint(color, 2) { PathEffect = axis == 1 ? new DashEffect(new float[] { 6, 4 }) : null },
            Fill = null,
            LineSmoothness = 0,
            GeometrySize = 8,
            GeometryStroke = new SolidColorPaint(color, 2),
            GeometryFill = new SolidColorPaint(color),
            Name = $"{name} ({unit})",
            ScalesYAt = axis,
            YToolTipLabelFormatter = p => $"{labels[(int)p.Model!.X!.Value]}  {name} {p.Model.Y:0.0#}{unit}"
        };

        // 항상 Series 생성 (빈 values여도) — LiveCharts2가 이전 렌더링을 갱신하도록
        BodySeries = new ISeries[]
        {
            Line("키", "cm", HeightColor, i => data[i].Height, 0),
            Line("몸무게", "kg", MealColor, i => data[i].Weight, 1),
        };
        BodyXAxes = new Axis[]
        {
            new Axis
            {
                Labels = labels.Length > 0 ? labels : new[] { "" },
                LabelsPaint = new SolidColorPaint(LabelColor) { SKTypeface = KoreanTypeface },
                SeparatorsPaint = new SolidColorPaint(GridColor),
                TextSize = 13
            }
        };
        var left = MakeYAxes("cm")[0];
        var right = MakeYAxes("kg")[0];
        right.Position = LiveChartsCore.Measure.AxisPosition.End;
        right.SeparatorsPaint = null;
        if (data.Count == 1)
        {
            // 한 번만 잰 기간은 두 점이 가운데에 겹치므로 키를 위로, 몸무게를 아래로 벌린다
            if (data[0].Height is { } h) { left.MinLimit = h - 10; left.MaxLimit = h + 5; }
            if (data[0].Weight is { } w) { right.MinLimit = w - 1; right.MaxLimit = w + 2; }
        }
        BodyYAxes = new[] { left, right };
    }

    private static double? ParseBody(string? detail, string pattern)
    {
        var m = System.Text.RegularExpressions.Regex.Match(detail ?? "", pattern);
        return m.Success && double.TryParse(m.Groups[1].Value, out var v) && v > 0 ? v : null;
    }
}
