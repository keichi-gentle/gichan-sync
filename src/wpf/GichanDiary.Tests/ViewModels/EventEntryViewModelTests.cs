using GichanDiary.Models;
using GichanDiary.Services;
using GichanDiary.ViewModels;
using Moq;

namespace GichanDiary.Tests.ViewModels;

public class EventEntryViewModelTests
{
    private readonly Mock<IDataService> _data = new();
    private BabyEvent? _saved;

    private EventEntryViewModel Create(params BabyEvent[] events)
    {
        var settings = new Mock<ISettingsService>();
        settings.Setup(s => s.Load()).Returns(new AppSettings { ExcelFilePath = "x.xlsx", DefaultSolidAmount = 130 });
        _data.Setup(d => d.AddEventAsync(It.IsAny<BabyEvent>())).Callback<BabyEvent>(e => _saved = e).Returns(Task.CompletedTask);
        _data.Setup(d => d.UpdateEventAsync(It.IsAny<BabyEvent>())).Callback<BabyEvent>(e => _saved = e).Returns(Task.CompletedTask);
        return new EventEntryViewModel(_data.Object, new CalculationService(), settings.Object, events);
    }

    private static BabyEvent At(EventCategory category, string detail) => new()
    {
        Category = category, Detail = detail, Date = new DateTime(2026, 9, 15), Time = new TimeSpan(15, 50, 0)
    };

    [Fact]
    public async Task Solid_Save_WritesAmountCountAndCleanAllergens()
    {
        var vm = Create();
        vm.SelectedCategory = EventCategory.이유식;
        vm.IncrementSolidAmountCommand.Execute(null);
        vm.IncrementSolidCountCommand.Execute(null);
        vm.AllergenRows.Add(new AllergenRow { Name = " 새우 " });
        vm.AllergenRows.Add(new AllergenRow { Name = "키위", Status = AllergyStatus.불가 });
        vm.AllergenRows.Add(new AllergenRow { Name = "키위" });
        vm.AllergenRows.Add(new AllergenRow { Name = "  " });
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal((135, 2, "이유식", "135g"), (_saved!.SolidAmount, _saved.SolidCount, _saved.Detail, _saved.Amount));
        Assert.Equal(new[] { new Allergen("새우", AllergyStatus.확인중), new Allergen("키위", AllergyStatus.불가) }, _saved.Allergens);
        Assert.Empty(vm.AllergenRows);
        Assert.Equal(130, vm.SolidAmount);
    }

    [Fact]
    public async Task Solid_Edit_KeepsOffStepAmountAndAllergens()
    {
        var evt = At(EventCategory.이유식, "이유식");
        evt.SolidAmount = 8; evt.SolidCount = 3;
        evt.Allergens = new() { new("쌀", AllergyStatus.통과) };
        var vm = Create(evt);
        vm.LoadForEdit(evt);
        Assert.Contains(8, vm.SolidAmountOptions);
        await vm.SaveCommand.ExecuteAsync(null);

        Assert.Equal((8, 3), (_saved!.SolidAmount, _saved.SolidCount));
        Assert.Equal(evt.Allergens, _saved.Allergens);
    }

    [Theory]
    [InlineData(8, 10, 5)]
    [InlineData(130, 135, 125)]
    [InlineData(5, 10, 5)]
    [InlineData(500, 500, 495)]
    public void Solid_Step_SnapsToFive(int from, int up, int down)
    {
        var vm = Create();
        vm.SolidAmount = from; vm.IncrementSolidAmountCommand.Execute(null); Assert.Equal(up, vm.SolidAmount);
        vm.SolidAmount = from; vm.DecrementSolidAmountCommand.Execute(null); Assert.Equal(down, vm.SolidAmount);
    }

    [Fact]
    public async Task Feeding_Edit_KeepsHiddenAllergens()
    {
        var evt = At(EventCategory.수유, "산양분유");
        evt.FormulaAmount = 200; evt.FormulaProduct = "산양분유";
        evt.Allergens = new() { new("배", AllergyStatus.통과) };
        var vm = Create(evt);
        vm.LoadForEdit(evt);
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal(evt.Allergens, _saved!.Allergens);
    }

    [Fact]
    public async Task Hygiene_Edit_KeepsOriginalWording()
    {
        var evt = At(EventCategory.위생관리, "세안, 코청소");
        var vm = Create(evt);
        vm.LoadForEdit(evt);
        Assert.True(vm.HygieneGeneral);
        vm.HygieneShower = true;
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal("세안, 코청소, 샤워", _saved!.Detail);
    }

    [Fact]
    public void KnownAllergen_AddsWithKnownStatus_AndLeavesSuggestions()
    {
        var evt = At(EventCategory.이유식, "이유식");
        evt.Allergens = new() { new("소고기", AllergyStatus.통과) };
        var vm = Create(evt);
        vm.AddKnownAllergenCommand.Execute(vm.AllergenSuggestions.Single());
        Assert.Equal(("소고기", AllergyStatus.통과), (vm.AllergenRows[0].Name, vm.AllergenRows[0].Status));
        Assert.Empty(vm.AllergenSuggestions);
    }

    [Fact]
    public async Task Etc_Edit_KeepsDetail()
    {
        var evt = At(EventCategory.기타, "첫 뒤집기 성공");
        var vm = Create(evt);
        vm.LoadForEdit(evt);
        vm.Memo = "메모 추가";
        await vm.SaveCommand.ExecuteAsync(null);
        Assert.Equal(("첫 뒤집기 성공", "메모 추가"), (_saved!.Detail, _saved.Note));
    }

    [Fact]
    public void Settings_Save_KeepsThemeAndBackupOptions()
    {
        var stored = new AppSettings { Theme = "Light", AutoBackupFolder = "D:/backup", AutoBackupTime = "매일 03:00" };
        AppSettings? saved = null;
        var settings = new Mock<ISettingsService>();
        settings.Setup(s => s.Load()).Returns(() => stored);
        settings.Setup(s => s.Save(It.IsAny<AppSettings>())).Callback<AppSettings>(s => saved = s);
        var vm = new SettingsViewModel(settings.Object);
        vm.BabyName = "새 이름";
        vm.SaveCommand.Execute(null);
        Assert.Equal(("Light", "D:/backup", "매일 03:00", "새 이름"), (saved!.Theme, saved.AutoBackupFolder, saved.AutoBackupTime, saved.BabyName));
    }
}
