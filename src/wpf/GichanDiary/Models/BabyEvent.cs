using CommunityToolkit.Mvvm.ComponentModel;
using GichanDiary.Helpers;

namespace GichanDiary.Models;

public partial class BabyEvent : ObservableObject
{
    [ObservableProperty] private Guid _id = Guid.NewGuid();
    [ObservableProperty] private int _excelRowIndex;
    [ObservableProperty] private int? _dayNumber;
    [ObservableProperty] private DateTime _date;
    [ObservableProperty] private TimeSpan? _time;
    [ObservableProperty] private EventCategory _category;
    [ObservableProperty] private string _detail = string.Empty;
    [ObservableProperty] private string _amount = "-";
    [ObservableProperty] private string _note = string.Empty;
    [ObservableProperty] private TimeSpan? _feedingInterval;
    [ObservableProperty] private TimeSpan? _nextExpected;
    [ObservableProperty] private double? _dailyFeedTotal;
    // Extended fields (K~Q)
    [ObservableProperty] private string? _formulaProduct;
    [ObservableProperty] private int? _formulaAmount;
    [ObservableProperty] private int? _breastfeedAmount;  // 유축 모유 수유량(ml), 10~30, 5단위
    [ObservableProperty] private int? _feedingCount;
    [ObservableProperty] private bool? _hasUrine;
    [ObservableProperty] private bool? _hasStool;
    [ObservableProperty] private bool? _immediateNotice;
    // 이유식 (R~T)
    [ObservableProperty] private int? _solidAmount;      // 이유식량(g), 5단위
    [ObservableProperty] private int? _solidCount;       // 나눠 먹은 횟수
    [ObservableProperty] private List<Allergen> _allergens = new();  // 분류와 상관없이 읽고 보존한다

    public DateTime? FullDateTime => Time.HasValue ? Date.Add(Time.Value) : Date;
    public bool IsFeeding => Category == EventCategory.수유;
    public bool IsSolid => Category == EventCategory.이유식;
    /// <summary>화면에 보여줄 세부내용. 위생은 4개 항목으로 묶어 보여주고, 이유식은 횟수와 알러지를 덧붙인다.</summary>
    public string DisplayDetail => Category switch
    {
        EventCategory.위생관리 => HygieneFormat.ToDisplay(Detail),
        EventCategory.이유식 => Detail
            + (SolidCount > 1 ? $" {SolidCount}회" : "")
            + (Allergens.Count > 0 ? $" ({string.Join(", ", Allergens.Select(a => $"{a.Name} {AllergenFormat.ToText(a.Status)}"))})" : ""),
        _ => Detail,
    };
    public int TotalFeedAmount => (FormulaAmount ?? 0) + (BreastfeedAmount ?? 0);
}
