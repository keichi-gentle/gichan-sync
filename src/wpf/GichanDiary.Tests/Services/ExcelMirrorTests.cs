using GichanDiary.Models;
using GichanDiary.Services;
using Moq;

namespace GichanDiary.Tests.Services;

/// <summary>동기화 모드에서 수정/삭제가 PC의 Excel에 바르게 반영되는지 확인 (서버 연결 없음)</summary>
public class ExcelMirrorTests : IDisposable
{
    private readonly string _dir = Path.Combine(AppContext.BaseDirectory, "mirror_" + Guid.NewGuid().ToString("N"));
    private readonly string _path;
    private readonly ExcelService _excel = new();
    private readonly FirebaseSyncDataService _sync;

    public ExcelMirrorTests()
    {
        Directory.CreateDirectory(_dir);
        _path = Path.Combine(_dir, "db.xlsx");
        _excel.CreateNewFileAsync(_path).GetAwaiter().GetResult();
        var settings = new Mock<ISettingsService>();
        settings.Setup(s => s.Load()).Returns(new AppSettings { ExcelFilePath = _path });
        _sync = new FirebaseSyncDataService(_excel, settings.Object, new FirestoreService());
    }

    public void Dispose() => Directory.Delete(_dir, true);

    private static BabyEvent At(int hour, EventCategory category, string detail, Guid? id = null) => new()
    {
        Id = id ?? Guid.NewGuid(), Category = category, Detail = detail, Amount = "-",
        Date = new DateTime(2026, 12, 30), Time = new TimeSpan(hour, 0, 0)
    };

    private async Task<string[]> Rows() => (await _excel.LoadEventsAsync(_path))
        .Select(e => $"{e.Time:hh\\:mm} {e.Category} {e.Detail}").ToArray();

    [Theory]
    [InlineData(EventCategory.위생관리)]
    [InlineData(EventCategory.신체측정)]
    [InlineData(EventCategory.건강관리)]
    [InlineData(EventCategory.기타)]
    [InlineData(EventCategory.배변)]
    public async Task Edit_ChangedTimeAndDetail_UpdatesSameRow(EventCategory category)
    {
        var original = At(10, category, "전");
        await _sync.AddEventAsync(original);
        original.ExcelRowIndex = 0; // 서버에서 받은 기록은 행 번호가 없다
        await _sync.UpdateEventAsync(At(11, category, "후", original.Id));
        Assert.Equal(new[] { $"11:00 {category} 후" }, await Rows());
    }

    [Theory]
    [InlineData(EventCategory.위생관리)]
    [InlineData(EventCategory.신체측정)]
    [InlineData(EventCategory.건강관리)]
    public async Task Delete_WithoutRowIndex_RemovesRow(EventCategory category)
    {
        var target = At(10, category, "전");
        await _sync.AddEventAsync(target);
        target.ExcelRowIndex = 0;
        await _sync.DeleteEventAsync(target);
        Assert.Empty(await Rows());
    }

    [Fact]
    public async Task EditAndDelete_AfterRowsShifted_TouchOnlyTheirOwnRow()
    {
        var a = At(10, EventCategory.배변, "소변");
        var b = At(12, EventCategory.건강관리, "감기약");
        await _sync.AddEventAsync(a);
        await _sync.AddEventAsync(b);
        await _sync.AddEventAsync(At(9, EventCategory.기타, "산책")); // a, b 가 한 줄씩 밀린다

        var edited = At(10, EventCategory.배변, "대변", a.Id);
        edited.ExcelRowIndex = a.ExcelRowIndex;
        await _sync.UpdateEventAsync(edited);
        Assert.Equal(new[] { "09:00 기타 산책", "10:00 배변 대변", "12:00 건강관리 감기약" }, await Rows());

        await _sync.DeleteEventAsync(b);
        Assert.Equal(new[] { "09:00 기타 산책", "10:00 배변 대변" }, await Rows());
    }

    [Fact]
    public async Task Delete_SameTimeAndDetail_PicksMatchingAmount()
    {
        var a = At(8, EventCategory.수유, "산양분유"); a.Amount = "100ml"; a.FormulaAmount = 100;
        var b = At(8, EventCategory.수유, "산양분유"); b.Amount = "40ml"; b.FormulaAmount = 40;
        await _sync.AddEventAsync(a);
        await _sync.AddEventAsync(b);
        b.ExcelRowIndex = 0;
        await _sync.DeleteEventAsync(b);
        Assert.Equal(100, (await _excel.LoadEventsAsync(_path)).Single().FormulaAmount);
    }
}
