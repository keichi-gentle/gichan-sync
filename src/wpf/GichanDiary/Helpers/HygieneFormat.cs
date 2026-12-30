namespace GichanDiary.Helpers;

/// <summary>
/// 위생 항목은 일반/샤워/머리감기/손발톱 4개로 통합했다.
/// 과거에 적은 세안, 눈꼽청소 등은 원문을 그대로 두고 화면에서만 "일반"으로 묶는다.
/// </summary>
public static class HygieneFormat
{
    public const string General = "일반";

    public static List<string> Split(string? detail)
        => (detail ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    /// <summary>통합 전 항목(세안, 코청소 등)이면 "일반", 아니면 화면에 쓰는 이름</summary>
    public static string Group(string item)
        => item.Contains("샤워") || item.Contains("목욕") ? "샤워"
         : item.Contains("머리감기") ? "머리감기"
         : item.Contains("손톱") || item.Contains("발톱") ? "손발톱"
         : General;

    public static bool Has(string? detail, string group) => Split(detail).Any(i => Group(i) == group);

    public static string ToDisplay(string? detail)
        => string.Join(", ", Split(detail).Select(Group).Distinct());
}
