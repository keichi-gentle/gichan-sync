using CommunityToolkit.Mvvm.ComponentModel;
using GichanDiary.Models;

namespace GichanDiary.ViewModels;

/// <summary>기록 화면의 알러지 항목 한 줄</summary>
public partial class AllergenRow : ObservableObject
{
    [ObservableProperty] private string _name = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWaiting))]
    [NotifyPropertyChangedFor(nameof(IsPassed))]
    [NotifyPropertyChangedFor(nameof(IsRejected))]
    private AllergyStatus _status = AllergyStatus.확인중;

    public bool IsWaiting { get => Status == AllergyStatus.확인중; set => Set(value, AllergyStatus.확인중); }
    public bool IsPassed { get => Status == AllergyStatus.통과; set => Set(value, AllergyStatus.통과); }
    public bool IsRejected { get => Status == AllergyStatus.불가; set => Set(value, AllergyStatus.불가); }

    private void Set(bool on, AllergyStatus status) { if (on) Status = status; }
}
