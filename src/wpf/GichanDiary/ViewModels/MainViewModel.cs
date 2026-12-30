using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GichanDiary.Models;
using GichanDiary.Services;

namespace GichanDiary.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private static readonly string[] KoreanDayNames = { "일", "월", "화", "수", "목", "금", "토" };

    private readonly IDataService _dataService;
    private readonly IExcelService _excelService;
    private readonly ICalculationService _calcService;
    private readonly ISettingsService _settingsService;
    private readonly ITimerService _timerService;
    private readonly SyncCoordinator? _syncCoordinator;

    private AppSettings _settings = new();
    private List<BabyEvent> _events = new();

    // ── Scoreboard properties ────────────────────────────

    [ObservableProperty] private string _currentTime = "00 : 00 : 00";
    [ObservableProperty] private string _dateDisplay = "";
    [ObservableProperty] private string _dayDisplay = "";

    // 식사 (분유 + 이유식 통합)
    private Meal? _lastMeal;
    [ObservableProperty] private string _lastMealTime = "-";
    // 제목 옆 표기: 분유 / 이유 / 분유+이유 (글자색이 달라 나눠서 바인딩)
    [ObservableProperty] private string _lastMealFeedLabel = "";
    [ObservableProperty] private string _lastMealPlus = "";
    [ObservableProperty] private string _lastMealSolidLabel = "";
    [ObservableProperty] private string _feedElapsed = "경과: -";
    [ObservableProperty] private string _nextFeedTime = "-";
    [ObservableProperty] private string _nextFeedRemain = "";
    [ObservableProperty] private double _feedProgressPercent;
    [ObservableProperty] private bool _isNextFeedUrgent;
    [ObservableProperty] private string _avgFeedInterval = "식사텀 - (24H -)";

    // 분유 / 이유식
    private BabyEvent? _lastMilk;
    private BabyEvent? _lastSolid;
    [ObservableProperty] private string _lastMilkTime = "-";
    [ObservableProperty] private string _milkElapsed = "-";
    [ObservableProperty] private string _todayFeedSummary = "0ml / 0회";
    [ObservableProperty] private string _lastSolidTime = "-";
    [ObservableProperty] private string _solidElapsed = "-";
    [ObservableProperty] private string _todaySolidSummary = "0g / 0회";

    // 예상 B/C (로직만, GUI 미정)
    private DateTime? _nextFeedExpectedB;
    private DateTime? _nextFeedExpectedC;
    public DateTime? NextFeedExpectedB => _nextFeedExpectedB;
    public DateTime? NextFeedExpectedC => _nextFeedExpectedC;

    // Bowel
    [ObservableProperty] private string _lastUrineTime = "-";
    [ObservableProperty] private string _urineElapsed = "-";
    [ObservableProperty] private string _todayUrineCount = "0회";
    [ObservableProperty] private string _lastStoolTime = "-";
    [ObservableProperty] private string _stoolElapsed = "-";
    [ObservableProperty] private string _todayStoolCount = "0회";

    // ── Sync status ────────────────────────────────────────
    [ObservableProperty] private bool _isSyncOnline;
    [ObservableProperty] private string _syncStatusText = "Off-Line";
    [ObservableProperty] private string _lastSyncDisplay = "";

    // ── Theme toggle ──────────────────────────────────────

    [ObservableProperty] private string _themeLabel = "낮";

    // ── Window title ────────────────────────────────────

    [ObservableProperty] private string _windowTitle = "아기 주요 이벤트 일지";
    [ObservableProperty] private string _statusMessage = "";

    // ── Tab navigation ───────────────────────────────────

    [ObservableProperty] private ObservableObject? _currentView;
    [ObservableProperty] private string _selectedTab = "현황";

    // ── Constructor ──────────────────────────────────────

    public MainViewModel(
        IDataService dataService,
        IExcelService excelService,
        ICalculationService calcService,
        ISettingsService settingsService,
        ITimerService timerService,
        SyncCoordinator? syncCoordinator = null)
    {
        _dataService = dataService;
        _excelService = excelService;
        _calcService = calcService;
        _settingsService = settingsService;
        _timerService = timerService;
        _syncCoordinator = syncCoordinator;

        _timerService.Tick += OnTimerTick;

        // Firebase 동기화 상태 구독
        if (_dataService is FirebaseSyncDataService syncService)
        {
            syncService.SyncTimeChanged += (dt) =>
            {
                IsSyncOnline = true;
                SyncStatusText = "On-Line";
                LastSyncDisplay = dt.ToString("yyyy.MM.dd HH:mm:ss");
            };
        }

        _dataService.EventsChanged += (events) =>
        {
            _events = events;
            _calcService.CalculateFeedingIntervals(_events);
            RefreshScoreboard();
            // 리포트에서 알러지를 바로 변경했을 때 선택한 기간과 스크롤 위치를 유지한다
            if (CurrentView is ReportViewModel report) report.Refresh(_events);
            else RefreshCurrentTab();
        };
    }

    // ── Initialization (called after construction) ───────

    public async Task InitializeAsync()
    {
        _settings = _settingsService.Load();
        _calcService.MealWindowMinutes = _settings.MealWindowMinutes;

        if (!string.IsNullOrEmpty(_settings.ExcelFilePath)
            && System.IO.File.Exists(_settings.ExcelFilePath))
        {
            try
            {
                _events = await _dataService.LoadEventsAsync();
                _calcService.CalculateFeedingIntervals(_events);
            }
            catch (System.IO.IOException)
            {
                System.Windows.MessageBox.Show(
                    $"데이터 파일이 다른 프로그램에서 열려 있습니다.\n파일을 닫은 후 프로그램을 재시작해 주세요.",
                    "파일 잠금 오류", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(
                    $"데이터를 읽는 중 오류가 발생했습니다:\n{ex.Message}",
                    "데이터 로드 오류", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        // 테마 레이블 초기화 (현재 테마의 반대 = 전환 대상 표시)
        ThemeLabel = _settings.Theme == "Dark" ? "낮" : "밤";

        UpdateWindowTitle();
        RefreshScoreboard();
        _timerService.Start();

        // Start with Dashboard tab active
        ShowDashboard();
    }

    // ── Timer callback ───────────────────────────────────

    private void OnTimerTick()
    {
        var now = DateTime.Now;
        CurrentTime = now.ToString("HH : mm : ss");
        UpdateElapsedValues();

        // 동기화 온/오프라인 상태 갱신
        if (_dataService is FirebaseSyncDataService svc)
        {
            if (!svc.IsOnline && IsSyncOnline)
            {
                IsSyncOnline = false;
                SyncStatusText = "Off-Line";
            }
        }
    }

    // ── Window title ────────────────────────────────────

    private void UpdateWindowTitle()
    {
        var name = _settings.BabyName;
        WindowTitle = string.IsNullOrWhiteSpace(name)
            ? "주요 이벤트 일지"
            : $"주요 이벤트 일지 - {name}";
    }

    // ── Scoreboard refresh ───────────────────────────────

    public void RefreshScoreboard()
    {
        var now = DateTime.Now;
        CurrentTime = now.ToString("HH : mm : ss");

        // Date & day
        var dayName = KoreanDayNames[(int)now.DayOfWeek];
        DateDisplay = $"{now:yyyy/MM/dd}({dayName})";

        if (_settings.BabyBirthDate.HasValue)
        {
            var dayNum = _calcService.CalculateDayNumber(now, _settings.BabyBirthDate.Value);
            DayDisplay = $"{dayNum}일차";
        }
        else
        {
            DayDisplay = "";
        }

        // 최근 식사: 분유든 이유식이든 가장 최근 끼니의 시작 시각이 기준
        var meals = _calcService.GetMeals(_events);
        _lastMeal = meals.LastOrDefault();
        LastMealTime = _lastMeal?.Start.ToString("HH:mm") ?? "-";
        LastMealFeedLabel = _lastMeal?.HasFeeding == true ? "분유" : "";
        LastMealSolidLabel = _lastMeal?.HasSolid == true ? "이유" : "";
        LastMealPlus = LastMealFeedLabel != "" && LastMealSolidLabel != "" ? "+" : "";

        var byTime = _events.Where(e => e.FullDateTime.HasValue).OrderByDescending(e => e.FullDateTime).ToList();
        _lastMilk = byTime.FirstOrDefault(e => e.IsFeeding);
        _lastSolid = byTime.FirstOrDefault(e => e.IsSolid);
        LastMilkTime = _lastMilk?.FullDateTime?.ToString("HH:mm") ?? "-";
        LastSolidTime = _lastSolid?.FullDateTime?.ToString("HH:mm") ?? "-";
        TodayFeedSummary = $"{_calcService.GetDailyFeedTotal(_events, now):0}ml / {_calcService.GetDailyFeedCount(_events, now)}회";
        TodaySolidSummary = $"{_calcService.GetDailySolidTotal(_events, now)}g / {_calcService.GetDailySolidCount(_events, now)}회";

        UpdateMealValues(now);

        // 평균텀 B: 오늘 시작한 끼니 / 평균텀 C: 최근 식사로부터 24시간 전까지의 끼니
        var avgB = AverageInterval(meals.Where(m => m.Start.Date == now.Date).ToList());
        var avgC = _lastMeal == null ? null
            : AverageInterval(meals.Where(m => m.Start >= _lastMeal.Start.AddHours(-24)).ToList());
        AvgFeedInterval = $"식사텀 {FormatInterval(avgB)} (24H {FormatInterval(avgC)})";

        // 예상 B/C: 각 평균텀 기준 다음 식사 예상 시간
        _nextFeedExpectedB = avgB.HasValue ? _lastMeal!.Start.Add(avgB.Value) : null;
        _nextFeedExpectedC = avgC.HasValue ? _lastMeal!.Start.Add(avgC.Value) : null;

        // Bowel
        UpdateBowelValues(now);
    }

    private static TimeSpan? AverageInterval(List<Meal> meals)
        => meals.Count < 2 ? null
            : TimeSpan.FromTicks((meals[^1].Start - meals[0].Start).Ticks / (meals.Count - 1));

    private static string FormatInterval(TimeSpan? t)
        => t.HasValue ? $"{(int)t.Value.TotalHours}:{t.Value.Minutes:D2}" : "-";

    private void UpdateElapsedValues()
    {
        var now = DateTime.Now;
        UpdateMealValues(now);
        UpdateBowelValues(now);
    }

    /// <summary>최근/다음 식사와 분유, 이유식의 경과 시간 갱신 (1초마다)</summary>
    private void UpdateMealValues(DateTime now)
    {
        MilkElapsed = FormatElapsed(now, _lastMilk?.FullDateTime);
        SolidElapsed = FormatElapsed(now, _lastSolid?.FullDateTime);

        var nextFeed = _lastMeal == null ? null
            : _calcService.GetNextExpectedFeed_Fixed(_lastMeal.First, _settings.FixedFeedingInterval);
        if (nextFeed == null)
        {
            FeedElapsed = "경과: -";
            NextFeedTime = "-";
            NextFeedRemain = "";
            FeedProgressPercent = 0;
            IsNextFeedUrgent = false;
            return;
        }

        FeedElapsed = $"경과: {FormatElapsed(now, _lastMeal!.Start)}";
        NextFeedTime = nextFeed.Value.ToString("HH:mm");
        var remain = nextFeed.Value - now;
        if (remain.TotalSeconds > 0)
        {
            NextFeedRemain = $"- {(int)remain.TotalHours}시간 {remain.Minutes}분 남음";
            IsNextFeedUrgent = remain.TotalMinutes <= 30;
        }
        else
        {
            var over = now - nextFeed.Value;
            NextFeedRemain = $"시간 초과! {(int)over.TotalHours}시간{over.Minutes}분";
            IsNextFeedUrgent = true;
        }

        var totalInterval = _settings.FixedFeedingInterval.TotalSeconds;
        var elapsed = (now - _lastMeal.Start).TotalSeconds;
        FeedProgressPercent = Math.Min(100, Math.Max(0, elapsed / totalInterval * 100));
    }

    private static string FormatElapsed(DateTime now, DateTime? from)
    {
        if (from == null) return "-";
        var t = now - from.Value;
        return $"{(int)t.TotalHours}시간 {t.Minutes}분";
    }

    private void UpdateBowelValues(DateTime now)
    {
        // Urine
        var urineElapsed = _calcService.GetLastUrineElapsed(_events);
        if (urineElapsed.HasValue)
        {
            var lastUrine = _events
                .Where(e => e.Category == EventCategory.배변 && e.HasUrine == true && e.FullDateTime.HasValue)
                .OrderByDescending(e => e.FullDateTime)
                .FirstOrDefault();
            LastUrineTime = lastUrine?.FullDateTime?.ToString("HH:mm") ?? "-";
            UrineElapsed = $"{(int)urineElapsed.Value.TotalHours}시간 {urineElapsed.Value.Minutes}분";
        }
        else
        {
            LastUrineTime = "-";
            UrineElapsed = "-";
        }

        // Stool
        var stoolElapsed = _calcService.GetLastStoolElapsed(_events);
        if (stoolElapsed.HasValue)
        {
            var lastStool = _events
                .Where(e => e.Category == EventCategory.배변 && e.HasStool == true && e.FullDateTime.HasValue)
                .OrderByDescending(e => e.FullDateTime)
                .FirstOrDefault();
            LastStoolTime = lastStool?.FullDateTime?.ToString("HH:mm") ?? "-";
            StoolElapsed = $"{(int)stoolElapsed.Value.TotalHours}시간 {stoolElapsed.Value.Minutes}분";
        }
        else
        {
            LastStoolTime = "-";
            StoolElapsed = "-";
        }

        // Today counts
        var summary = _calcService.GetDailySummary(_events, now);
        TodayUrineCount = $"{summary.UrineCount}회";
        TodayStoolCount = $"{summary.StoolCount}회";
    }

    // ── Theme toggle command ──────────────────────────────

    [RelayCommand]
    private void ToggleTheme()
    {
        _settings = _settingsService.Load(); // 다른 화면에서 저장한 설정을 덮어쓰지 않도록 다시 읽는다
        var newTheme = _settings.Theme == "Dark" ? "Light" : "Dark";
        _settings.Theme = newTheme;
        _settingsService.Save(_settings);
        Services.ThemeManager.ApplyTheme(newTheme);
        ThemeLabel = newTheme == "Dark" ? "낮" : "밤";
        StatusMessage = newTheme == "Dark" ? "밤 모드로 전환됨" : "낮 모드로 전환됨";
        Services.LogService.Event($"테마 변경: {newTheme}");

        // 현재 탭 다시 로드하여 테마 즉시 반영
        RefreshCurrentTab();
    }

    private void RefreshCurrentTab()
    {
        switch (SelectedTab)
        {
            case "현황": ShowDashboard(); break;
            case "기록": ShowEntry(); break;
            case "조회": ShowList(); break;
            case "리포트": ShowReport(); break;
            case "엑셀": ShowExcel(); break;
            case "설정": ShowSettings(); break;
        }
    }

    // ── Tab commands ─────────────────────────────────────

    [RelayCommand]
    private void ShowDashboard()
    {
        SelectedTab = "현황";
        var vm = new DashboardViewModel(_calcService, _settingsService);
        vm.Refresh(_events);
        CurrentView = vm;
    }

    [RelayCommand]
    private void ShowEntry()
    {
        SelectedTab = "기록";
        var entryVm = new EventEntryViewModel(_dataService, _calcService, _settingsService, _events);
        entryVm.EventSaved += OnEventSaved;
        CurrentView = entryVm;
    }

    [RelayCommand]
    private void ShowList()
    {
        SelectedTab = "조회";
        var vm = new EventListViewModel(_dataService, _calcService, _settingsService);
        vm.DataChanged += OnEventSaved;
        vm.EditRequested += EditEvent;
        vm.Refresh(_events);
        CurrentView = vm;
    }

    public void EditEvent(BabyEvent evt)
    {
        SelectedTab = "기록";
        var entryVm = new EventEntryViewModel(_dataService, _calcService, _settingsService, _events);
        entryVm.LoadForEdit(evt);
        entryVm.EventSaved += async () =>
        {
            await ReloadEventsAsync();
            RefreshScoreboard();
            ShowList();
        };
        CurrentView = entryVm;
    }

    [RelayCommand]
    private void ShowReport()
    {
        SelectedTab = "리포트";
        var vm = new ReportViewModel(_calcService, _settingsService, _dataService);
        vm.Refresh(_events);
        CurrentView = vm;
    }

    [RelayCommand]
    private void ShowExcel()
    {
        SelectedTab = "엑셀";
        var vm = new ImportExportViewModel(_excelService, _settingsService, _dataService);
        vm.Refresh(_events);
        vm.DataChanged += OnEventSaved;
        CurrentView = vm;
    }

    [RelayCommand]
    private void ShowSettings()
    {
        SelectedTab = "설정";
        var vm = new SettingsViewModel(_settingsService, _syncCoordinator, _excelService);
        // 8번: 현재 동기화 시각을 SettingsVM에 전달
        if (!string.IsNullOrEmpty(LastSyncDisplay))
            vm.LastSyncTime = LastSyncDisplay;
        // 9번: SettingsVM도 SyncTimeChanged 구독
        if (_dataService is FirebaseSyncDataService syncSvc)
            syncSvc.SyncTimeChanged += (dt) => vm.LastSyncTime = dt.ToString("yyyy.MM.dd HH:mm:ss");
        vm.SettingsSaved += async () =>
        {
            _settings = _settingsService.Load();
            _calcService.MealWindowMinutes = _settings.MealWindowMinutes;
            UpdateWindowTitle();
            if (!string.IsNullOrEmpty(_settings.ExcelFilePath)
                && System.IO.File.Exists(_settings.ExcelFilePath))
            {
                try
                {
                    _events = await _dataService.LoadEventsAsync();
                    _calcService.CalculateFeedingIntervals(_events);
                }
                catch (Exception)
                {
                    // 설정 저장 후 새로고침 실패 시 기존 데이터 유지
                }
            }
            RefreshScoreboard();
        };
        CurrentView = vm;
    }

    private async Task ReloadEventsAsync()
    {
        if (!string.IsNullOrEmpty(_settings.ExcelFilePath)
            && System.IO.File.Exists(_settings.ExcelFilePath))
        {
            try
            {
                _events = await _dataService.LoadEventsAsync();
                _calcService.CalculateFeedingIntervals(_events);
            }
            catch (Exception)
            {
                // 새로고침 실패 시 기존 데이터 유지
            }
        }
    }

    private async void OnEventSaved()
    {
        await ReloadEventsAsync();
        RefreshScoreboard();

        // Refresh list view if it's currently active
        if (CurrentView is EventListViewModel listVm)
        {
            listVm.Refresh(_events);
        }
    }

    // ── Public accessors for other VMs ───────────────────

    public List<BabyEvent> Events => _events;
    public AppSettings Settings => _settings;
}
