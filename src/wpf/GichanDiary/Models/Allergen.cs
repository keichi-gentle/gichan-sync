namespace GichanDiary.Models;

public enum AllergyStatus { 확인중, 통과, 불가 }

/// <summary>기록 하나에 적은 알러지 항목 (음식명 + 상태)</summary>
public record Allergen(string Name, AllergyStatus Status);

/// <summary>
/// 알러지 항목의 저장 형식 변환.
/// Excel: "소고기:통과, 쌀:확인 중" / Firestore: status = wait | ok | no
/// </summary>
public static class AllergenFormat
{
    public static string ToText(AllergyStatus s) => s == AllergyStatus.확인중 ? "확인 중" : s.ToString();

    public static string ToCode(AllergyStatus s) => s switch
    {
        AllergyStatus.통과 => "ok",
        AllergyStatus.불가 => "no",
        _ => "wait",
    };

    public static AllergyStatus FromCode(string? code) => code switch
    {
        "ok" => AllergyStatus.통과,
        "no" => AllergyStatus.불가,
        _ => AllergyStatus.확인중,
    };

    /// <summary>음식명 정리. ','와 ':'는 Excel 구분자라 공백으로 바꾼다.</summary>
    public static string CleanName(string? name)
        => (name ?? "").Replace(',', ' ').Replace(':', ' ').Trim();

    public static string ToExcel(IEnumerable<Allergen> items)
        => string.Join(", ", items.Select(a => $"{CleanName(a.Name)}:{ToText(a.Status)}"));

    public static List<Allergen> FromExcel(string? text)
    {
        var list = new List<Allergen>();
        foreach (var part in (text ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split(':', 2);
            var name = pair[0].Trim();
            if (name.Length == 0) continue;
            var status = (pair.Length > 1 ? pair[1].Trim() : "") switch
            {
                "통과" => AllergyStatus.통과,
                "불가" => AllergyStatus.불가,
                _ => AllergyStatus.확인중,
            };
            list.Add(new Allergen(name, status));
        }
        return list;
    }
}
