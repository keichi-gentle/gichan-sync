using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GichanDiary.Helpers;
using GichanDiary.Models;
using GichanDiary.Services;

namespace GichanDiary.ViewModels;

public partial class EventEntryViewModel : ObservableObject
{
    private readonly IDataService _dataService;
    private readonly ICalculationService _calcService;
    private readonly ISettingsService _settingsService;
    private readonly AppSettings _settings;

    public event Action? EventSaved;

    // ── Date / Time ───────────────────────────────────────

    [ObservableProperty] private DateTime _selectedDate = DateTime.Today;
    [ObservableProperty] private int _selectedHour = DateTime.Now.Hour;
    [ObservableProperty] private int _selectedMinute = DateTime.Now.Minute;
    [ObservableProperty] private string _calculatedDayDisplay = "";

    // ── Category ──────────────────────────────────────────

    [ObservableProperty] private EventCategory _selectedCategory = EventCategory.수유;

    // ── Feeding ───────────────────────────────────────────

    [ObservableProperty] private bool _isFormulaEnabled = true;
    [ObservableProperty] private bool _isBreastfeedEnabled;
    [ObservableProperty] private string? _selectedFormulaProduct;
    [ObservableProperty] private int _formulaAmount;
    [ObservableProperty] private int _breastfeedAmount = 20;
    [ObservableProperty] private int _feedingCount = 1;

    public ObservableCollection<string> FormulaProducts { get; } = new();
    public List<string> FormulaProductOptions { get; } = new();

    // ComboBox option lists
    public List<string> HourOptions { get; } = Enumerable.Range(0, 24).Select(h => h.ToString("D2")).ToList();
    public List<string> MinuteOptions { get; } = Enumerable.Range(0, 60).Select(m => m.ToString("D2")).ToList();
    public List<int> FormulaAmountOptions { get; } = Enumerable.Range(2, 39).Select(i => i * 5).ToList(); // 10,15,20...200
    public List<int> BreastfeedAmountOptions { get; } = Enumerable.Range(2, 5).Select(i => i * 5).ToList(); // 10,15,20,25,30

    // ── Solid food ────────────────────────────────────────

    [ObservableProperty] private int _solidAmount;
    [ObservableProperty] private int _solidCount = 1;
    public ObservableCollection<int> SolidAmountOptions { get; } = new(Enumerable.Range(1, 100).Select(i => i * 5)); // 5,10...500
    public ObservableCollection<AllergenRow> AllergenRows { get; } = new();
    /// <summary>전에 쓴 음식명 (많이 쓴 순). 표기가 갈리지 않게 눌러서 추가한다.</summary>
    public ObservableCollection<AllergyEntry> AllergenSuggestions { get; } = new();
    private readonly List<AllergyEntry> _knownAllergens;

    // ── Bowel ─────────────────────────────────────────────

    [ObservableProperty] private bool _hasUrine;
    [ObservableProperty] private bool _hasStool;
    [ObservableProperty] private bool _immediateNotice;

    // ── Hygiene ───────────────────────────────────────────

    [ObservableProperty] private bool _hygieneGeneral;      // 일반 (세안, 코청소 등 통합)
    [ObservableProperty] private bool _hygieneShower;       // 샤워
    [ObservableProperty] private bool _hygieneHairWash;     // 머리감기
    [ObservableProperty] private bool _hygieneNails;        // 손발톱

    // ── Body ──────────────────────────────────────────────

    [ObservableProperty] private string _heightCm = "";
    [ObservableProperty] private string _weightKg = "";

    // ── Health ────────────────────────────────────────────

    [ObservableProperty] private string _healthType = "";

    // ── Etc ───────────────────────────────────────────────

    [ObservableProperty] private string _etcDetail = "";

    // ── Common ────────────────────────────────────────────

    [ObservableProperty] private string _memo = "";

    // ── Auto calc display ─────────────────────────────────

    [ObservableProperty] private string _feedingIntervalDisplay = "";
    [ObservableProperty] private string _dailyFeedTotalDisplay = "";

    // ── Direct edit mode ───────────────────────────────────

    [ObservableProperty] private bool _isFormulaAmountEditing;
    [ObservableProperty] private bool _isBreastfeedAmountEditing;
    // FeedingCount editing removed — only +/- buttons

    // ── Edit mode ──────────────────────────────────────────

    [ObservableProperty] private bool _isEditMode;
    [ObservableProperty] private BabyEvent? _editingEvent;

    // ── Status ────────────────────────────────────────────

    [ObservableProperty] private string _statusMessage = "";
    [ObservableProperty] private bool _isSaving;

    // ══ Constructor ═══════════════════════════════════════

    public EventEntryViewModel(
        IDataService dataService,
        ICalculationService calcService,
        ISettingsService settingsService,
        IEnumerable<BabyEvent>? events = null)
    {
        _dataService = dataService;
        _calcService = calcService;
        _settingsService = settingsService;
        _settings = settingsService.Load();
        _knownAllergens = AllergySummary.Build(events ?? Enumerable.Empty<BabyEvent>())
            .OrderByDescending(a => a.Count).ToList();

        // Load formula products
        foreach (var product in _settings.FormulaProducts)
            FormulaProducts.Add(product);

        FormulaProductOptions = _settings.FormulaProducts.ToList();

        if (_settings.FormulaProducts.Count > 0)
            SelectedFormulaProduct = _settings.DefaultFormulaProduct ?? _settings.FormulaProducts[0];

        // Default amounts from settings
        _formulaAmount = _settings.DefaultFormulaAmount;
        _breastfeedAmount = _settings.DefaultBreastfeedAmount;
        _solidAmount = _settings.DefaultSolidAmount;
        RefreshAllergenSuggestions();
        _isFormulaEnabled = true;
        _isBreastfeedEnabled = false;

        // Calculate day display
        RecalculateDayDisplay();
    }

    // ══ Partial property change handlers ══════════════════

    partial void OnSelectedDateChanged(DateTime value) => RecalculateDayDisplay();

    // ══ Category command ══════════════════════════════════

    [RelayCommand]
    private void SelectCategory(EventCategory cat)
    {
        SelectedCategory = cat;
        ResetSubFields();
    }

    private void ResetSubFields()
    {
        // Feeding
        IsFormulaEnabled = true;
        IsBreastfeedEnabled = false;
        FormulaAmount = _settings.DefaultFormulaAmount;
        BreastfeedAmount = _settings.DefaultBreastfeedAmount;
        FeedingCount = 1;
        if (_settings.FormulaProducts.Count > 0)
            SelectedFormulaProduct = _settings.DefaultFormulaProduct ?? _settings.FormulaProducts[0];

        // Solid food (수정 중이면 원래 기록의 알러지를 유지한다)
        SolidAmount = _settings.DefaultSolidAmount;
        SolidCount = 1;
        LoadAllergens(EditingEvent?.Allergens);

        // Bowel
        HasUrine = false;
        HasStool = false;
        ImmediateNotice = false;

        // Hygiene
        HygieneGeneral = false;
        HygieneShower = false;
        HygieneHairWash = false;
        HygieneNails = false;

        // Body
        HeightCm = "";
        WeightKg = "";

        // Health
        HealthType = "";

        // Etc
        EtcDetail = "";

        // Common
        Memo = "";
    }

    // ══ Time spinner commands ══════════════════════════════

    [RelayCommand]
    private void IncrementHour() => SelectedHour = (SelectedHour + 1) % 24;
    [RelayCommand]
    private void DecrementHour() => SelectedHour = (SelectedHour + 23) % 24;
    [RelayCommand]
    private void IncrementMinute() => SelectedMinute = (SelectedMinute + 1) % 60;
    [RelayCommand]
    private void DecrementMinute() => SelectedMinute = (SelectedMinute + 59) % 60;

    // ══ Spinner commands ══════════════════════════════════

    [RelayCommand]
    private void IncrementFormulaAmount()
    {
        if (FormulaAmount < 200) FormulaAmount += 5;
    }

    [RelayCommand]
    private void DecrementFormulaAmount()
    {
        if (FormulaAmount > 10) FormulaAmount -= 5;
    }

    [RelayCommand]
    private void IncrementBreastfeedAmount()
    {
        if (BreastfeedAmount < 30) BreastfeedAmount += 5;
    }

    [RelayCommand]
    private void DecrementBreastfeedAmount()
    {
        if (BreastfeedAmount > 10) BreastfeedAmount -= 5;
    }

    [RelayCommand]
    private void IncrementFeedingCount()
    {
        if (FeedingCount < 5) FeedingCount++;
    }

    [RelayCommand]
    private void DecrementFeedingCount()
    {
        if (FeedingCount > 1) FeedingCount--;
    }

    [RelayCommand]
    private void IncrementSolidAmount() => SolidAmount = Math.Min(500, (SolidAmount / 5 + 1) * 5);

    [RelayCommand]
    private void DecrementSolidAmount() => SolidAmount = Math.Max(5, (SolidAmount - 1) / 5 * 5);

    [RelayCommand]
    private void IncrementSolidCount()
    {
        if (SolidCount < 5) SolidCount++;
    }

    [RelayCommand]
    private void DecrementSolidCount()
    {
        if (SolidCount > 1) SolidCount--;
    }

    // ══ Allergen rows ══════════════════════════════════════

    [RelayCommand]
    private void AddAllergen() => AllergenRows.Add(new AllergenRow());

    [RelayCommand]
    private void AddKnownAllergen(AllergyEntry entry)
    {
        AllergenRows.Add(new AllergenRow { Name = entry.Name, Status = entry.Status });
        RefreshAllergenSuggestions();
    }

    [RelayCommand]
    private void RemoveAllergen(AllergenRow row)
    {
        AllergenRows.Remove(row);
        RefreshAllergenSuggestions();
    }

    private void LoadAllergens(IEnumerable<Allergen>? items)
    {
        AllergenRows.Clear();
        foreach (var a in items ?? Enumerable.Empty<Allergen>())
            AllergenRows.Add(new AllergenRow { Name = a.Name, Status = a.Status });
        RefreshAllergenSuggestions();
    }

    private void RefreshAllergenSuggestions()
    {
        AllergenSuggestions.Clear();
        foreach (var a in _knownAllergens.Where(k => AllergenRows.All(r => r.Name != k.Name)).Take(20))
            AllergenSuggestions.Add(a);
    }

    [RelayCommand]
    private void SelectFormulaProduct(string product)
    {
        SelectedFormulaProduct = product;
    }

    // ══ Direct edit commands ═══════════════════════════════

    [RelayCommand]
    private void StartEditFormulaAmount() => IsFormulaAmountEditing = true;

    [RelayCommand]
    private void StartEditBreastfeedAmount() => IsBreastfeedAmountEditing = true;

    [RelayCommand]
    private void ConfirmEditFormulaAmount()
    {
        FormulaAmount = Math.Clamp(FormulaAmount, 10, 200);
        IsFormulaAmountEditing = false;
    }

    [RelayCommand]
    private void ConfirmEditBreastfeedAmount()
    {
        BreastfeedAmount = Math.Clamp(BreastfeedAmount, 10, 30);
        IsBreastfeedAmountEditing = false;
    }

    // ══ Load for edit ═══════════════════════════════════════

    public void LoadForEdit(BabyEvent evt)
    {
        IsEditMode = true;
        EditingEvent = evt;

        SelectedDate = evt.Date;
        if (evt.Time.HasValue)
        {
            SelectedHour = evt.Time.Value.Hours;
            SelectedMinute = evt.Time.Value.Minutes;
        }

        SelectedCategory = evt.Category;

        switch (evt.Category)
        {
            case EventCategory.수유:
                IsFormulaEnabled = evt.FormulaAmount.HasValue && evt.FormulaAmount.Value > 0;
                IsBreastfeedEnabled = evt.BreastfeedAmount.HasValue && evt.BreastfeedAmount.Value > 0;
                SelectedFormulaProduct = evt.FormulaProduct;
                FormulaAmount = evt.FormulaAmount ?? _settings.DefaultFormulaAmount;
                BreastfeedAmount = evt.BreastfeedAmount ?? _settings.DefaultBreastfeedAmount;
                FeedingCount = evt.FeedingCount ?? 1;
                break;

            case EventCategory.이유식:
                // 5g 단위가 아닌 과거 기록(예: 8g)도 목록에 보이게 한다
                var solid = evt.SolidAmount ?? _settings.DefaultSolidAmount;
                if (!SolidAmountOptions.Contains(solid))
                    SolidAmountOptions.Insert(SolidAmountOptions.Count(o => o < solid), solid);
                SolidAmount = solid;
                SolidCount = evt.SolidCount ?? 1;
                LoadAllergens(evt.Allergens);
                break;

            case EventCategory.배변:
                HasUrine = evt.HasUrine == true;
                HasStool = evt.HasStool == true;
                ImmediateNotice = evt.ImmediateNotice == true;
                break;

            case EventCategory.위생관리:
                var detail = evt.Detail ?? "";
                HygieneGeneral = HygieneFormat.Has(detail, HygieneFormat.General);
                HygieneShower = HygieneFormat.Has(detail, "샤워");
                HygieneHairWash = HygieneFormat.Has(detail, "머리감기");
                HygieneNails = HygieneFormat.Has(detail, "손발톱");
                break;

            case EventCategory.신체측정:
                var bodyDetail = evt.Detail ?? "";
                var heightMatch = System.Text.RegularExpressions.Regex.Match(bodyDetail, @"키\s*([\d.]+)cm");
                var weightMatch = System.Text.RegularExpressions.Regex.Match(bodyDetail, @"몸무게\s*([\d.]+)kg");
                HeightCm = heightMatch.Success ? heightMatch.Groups[1].Value : "";
                WeightKg = weightMatch.Success ? weightMatch.Groups[1].Value : "";
                break;

            case EventCategory.건강관리:
                HealthType = evt.Detail ?? "";
                break;

            case EventCategory.기타:
                EtcDetail = evt.Detail ?? "";
                break;
        }

        Memo = evt.Note ?? "";
    }

    // ══ Save / Reset ══════════════════════════════════════

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (IsSaving) return;

        try
        {
            IsSaving = true;
            StatusMessage = "";

            var evt = BuildBabyEvent();

            if (string.IsNullOrEmpty(_settings.ExcelFilePath))
            {
                StatusMessage = "엑셀 파일 경로가 설정되지 않았습니다.";
                return;
            }

            if (IsEditMode && EditingEvent != null)
            {
                evt.ExcelRowIndex = EditingEvent.ExcelRowIndex;
                evt.Id = EditingEvent.Id;
                await _dataService.UpdateEventAsync(evt);
                StatusMessage = "수정 완료!";
                Services.LogService.Event($"기록 수정: {evt.Category} {evt.Detail} {evt.Amount}");
            }
            else
            {
                await _dataService.AddEventAsync(evt);
                StatusMessage = "저장 완료!";
                Services.LogService.Event($"기록 추가: {evt.Category} {evt.Detail} {evt.Amount}");
            }

            EventSaved?.Invoke();

            // Reset form and edit mode after save
            IsEditMode = false;
            EditingEvent = null;
            ResetForm();
        }
        catch (System.IO.IOException)
        {
            StatusMessage = "저장 실패: Excel 파일이 다른 프로그램에서 열려 있습니다. 파일을 닫고 다시 시도하세요.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"저장 실패: {ex.Message}";
            Services.LogService.System($"기록 저장 실패: {ex.Message}");
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private void Reset()
    {
        ResetForm();
        StatusMessage = "";
    }

    // ══ Helpers ═══════════════════════════════════════════

    private void RecalculateDayDisplay()
    {
        if (_settings.BabyBirthDate.HasValue)
        {
            var dayNum = _calcService.CalculateDayNumber(SelectedDate, _settings.BabyBirthDate.Value);
            CalculatedDayDisplay = $"{dayNum}일차";
        }
        else
        {
            CalculatedDayDisplay = "";
        }
    }

    private BabyEvent BuildBabyEvent()
    {
        var evt = new BabyEvent
        {
            Date = SelectedDate,
            Time = new TimeSpan(SelectedHour, SelectedMinute, 0),
            Category = SelectedCategory,
            Note = Memo
        };

        if (_settings.BabyBirthDate.HasValue)
            evt.DayNumber = _calcService.CalculateDayNumber(SelectedDate, _settings.BabyBirthDate.Value);

        // 이유식이 아닌 기록에 붙어 있는 알러지는 화면에 보이지 않으므로 수정해도 지우지 않는다
        if (EditingEvent is { IsSolid: false } original)
            evt.Allergens = original.Allergens;

        switch (SelectedCategory)
        {
            case EventCategory.이유식:
                evt.SolidAmount = SolidAmount;
                evt.SolidCount = SolidCount;
                evt.Allergens = AllergenRows
                    .Select(r => new Allergen(AllergenFormat.CleanName(r.Name), r.Status))
                    .Where(a => a.Name.Length > 0)
                    .DistinctBy(a => a.Name)
                    .ToList();
                evt.Detail = "이유식";
                evt.Amount = $"{SolidAmount}g";
                break;

            case EventCategory.수유:
                var formulaAmt = IsFormulaEnabled ? FormulaAmount : 0;
                var breastAmt = IsBreastfeedEnabled ? BreastfeedAmount : 0;
                evt.FormulaProduct = IsFormulaEnabled ? SelectedFormulaProduct : null;
                evt.FormulaAmount = formulaAmt > 0 ? formulaAmt : null;
                evt.BreastfeedAmount = breastAmt > 0 ? breastAmt : null;
                evt.FeedingCount = FeedingCount;
                // 세부내용: 분유+모유 → "제품명+모유", 모유만 → "모유", 분유만 → 제품명
                if (formulaAmt > 0 && breastAmt > 0)
                    evt.Detail = $"{SelectedFormulaProduct}+모유";
                else if (breastAmt > 0)
                    evt.Detail = "모유";
                else
                    evt.Detail = SelectedFormulaProduct ?? "분유";
                evt.Amount = $"{formulaAmt + breastAmt}ml";
                break;

            case EventCategory.배변:
                evt.HasUrine = HasUrine;
                evt.HasStool = HasStool;
                evt.ImmediateNotice = ImmediateNotice;
                var parts = new List<string>();
                if (HasUrine) parts.Add("소변");
                if (HasStool) parts.Add("대변");
                evt.Detail = string.Join("+", parts);
                if (ImmediateNotice) evt.Detail += "(직후)";
                evt.Amount = "-";
                break;

            case EventCategory.위생관리:
                evt.Detail = BuildHygieneDetail();
                evt.Amount = "-";
                break;

            case EventCategory.신체측정:
                var bodyParts = new List<string>();
                if (decimal.TryParse(HeightCm, out var h)) bodyParts.Add($"키 {h}cm");
                if (decimal.TryParse(WeightKg, out var w)) bodyParts.Add($"몸무게 {w}kg");
                evt.Detail = string.Join(", ", bodyParts);
                evt.Amount = "-";
                break;

            case EventCategory.건강관리:
                evt.Detail = HealthType;
                evt.Amount = "-";
                break;

            case EventCategory.기타:
                evt.Detail = string.IsNullOrWhiteSpace(EtcDetail) ? "기타" : EtcDetail.Trim();
                evt.Amount = "-";
                break;
        }

        return evt;
    }

    /// <summary>
    /// 선택한 위생 항목의 저장 문자열. 과거 기록을 수정할 때는 같은 묶음의 원문(세안, 코청소 등)을 그대로 쓴다.
    /// </summary>
    private string BuildHygieneDetail()
    {
        var original = EditingEvent?.Category == EventCategory.위생관리
            ? HygieneFormat.Split(EditingEvent.Detail) : new List<string>();
        var result = new List<string>();
        void Add(bool selected, string group, HygieneType type)
        {
            if (!selected) return;
            var kept = original.Where(i => HygieneFormat.Group(i) == group).ToList();
            if (kept.Count > 0) result.AddRange(kept);
            else result.Add(type.ToString());
        }
        Add(HygieneGeneral, HygieneFormat.General, HygieneType.일반);
        Add(HygieneShower, "샤워", HygieneType.샤워);
        Add(HygieneHairWash, "머리감기", HygieneType.머리감기);
        Add(HygieneNails, "손발톱", HygieneType.손발톱정리);
        return string.Join(", ", result);
    }

    private void ResetForm()
    {
        SelectedDate = DateTime.Today;
        SelectedHour = DateTime.Now.Hour;
        SelectedMinute = DateTime.Now.Minute;
        SelectedCategory = EventCategory.수유;
        ResetSubFields();
    }
}
