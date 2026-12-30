using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using GichanDiary.Models;

namespace GichanDiary.Services;

/// <summary>
/// Firestore REST API client for CRUD operations.
/// Uses Firebase Auth ID token for authentication.
/// </summary>
public class FirestoreService
{
    private const string PROJECT_ID = "gichan-diary";
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(100) };
    private string? _userId;
    private string? _idToken;

    private string BaseUrl => $"https://firestore.googleapis.com/v1/projects/{PROJECT_ID}/databases/(default)/documents";
    private string EventsUrl => $"{BaseUrl}/users/{_userId}/events";

    public void SetCredentials(string userId, string? idToken = null)
    {
        _userId = userId;
        UpdateAuthToken(idToken);
    }

    /// <summary>
    /// idToken만 갱신 (userId는 그대로). 토큰 만료 갱신 후 호출.
    /// </summary>
    public void UpdateAuthToken(string? idToken)
    {
        _idToken = idToken;
        if (!string.IsNullOrEmpty(idToken))
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", idToken);
        else
            _http.DefaultRequestHeaders.Authorization = null;
    }

    public bool IsConfigured => !string.IsNullOrEmpty(_userId);

    // ── CRUD ──

    public async Task<List<BabyEvent>> LoadEventsAsync()
    {
        var events = new List<BabyEvent>();
        var url = $"{EventsUrl}?pageSize=1000&orderBy=date";
        string? nextPageToken = null;

        do
        {
            var reqUrl = nextPageToken != null ? $"{url}&pageToken={nextPageToken}" : url;
            var response = await _http.GetAsync(reqUrl);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);

            if (doc.RootElement.TryGetProperty("documents", out var docs))
            {
                foreach (var d in docs.EnumerateArray())
                {
                    var evt = MapFromFirestore(d);
                    if (evt != null) events.Add(evt);
                }
            }

            nextPageToken = doc.RootElement.TryGetProperty("nextPageToken", out var token)
                ? token.GetString() : null;
        } while (nextPageToken != null);

        return events.OrderBy(e => e.FullDateTime).ToList();
    }

    public async Task AddEventAsync(BabyEvent evt)
    {
        var docId = evt.Id.ToString();
        var url = $"{EventsUrl}/{docId}";
        var body = MapToFirestore(evt, "wpf", isNew: true);
        var content = new StringContent(body, Encoding.UTF8, "application/json");
        var request = new HttpRequestMessage(new HttpMethod("PATCH"), url) { Content = content };
        var response = await _http.SendAsync(request);
        response.EnsureSuccessStatusCode();
    }

    public async Task UpdateEventAsync(BabyEvent evt)
    {
        var docId = evt.Id.ToString();
        var url = $"{EventsUrl}/{docId}";
        var body = MapToFirestore(evt, "wpf", isNew: false);
        var content = new StringContent(body, Encoding.UTF8, "application/json");
        var request = new HttpRequestMessage(new HttpMethod("PATCH"), url) { Content = content };
        var response = await _http.SendAsync(request);
        response.EnsureSuccessStatusCode();
    }

    public async Task DeleteEventAsync(string eventId)
    {
        var url = $"{EventsUrl}/{eventId}";
        var response = await _http.DeleteAsync(url);
        response.EnsureSuccessStatusCode();
    }

    /// <summary>
    /// Firestore의 모든 이벤트를 삭제한다 (리셋용).
    /// </summary>
    public async Task DeleteAllEventsAsync(IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var events = await LoadEventsAsync();
        var total = events.Count;
        for (int i = 0; i < total; i++)
        {
            ct.ThrowIfCancellationRequested();
            await DeleteEventAsync(events[i].Id.ToString());
            progress?.Report($"기존 데이터 삭제 중... ({i + 1}/{total})");
        }
    }

    /// <summary>
    /// 이벤트 목록을 Firestore에 일괄 업로드한다.
    /// Excel에는 쓰지 않음 (이미 Excel에 있는 데이터를 올리는 용도).
    /// </summary>
    public async Task BulkAddEventsAsync(List<BabyEvent> events, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var total = events.Count;
        for (int i = 0; i < total; i++)
        {
            ct.ThrowIfCancellationRequested();
            await AddEventAsync(events[i]);
            progress?.Report($"업로드 중... ({i + 1}/{total})");
        }
        await TouchLastUpdatedAsync();
    }

    // ── Meta document (변경 감지용 경량 문서) ──

    private string MetaUrl => $"{BaseUrl}/users/{_userId}/meta/lastUpdated";

    /// <summary>
    /// meta/lastUpdated 문서의 updatedAt 타임스탬프만 읽어온다 (1 read).
    /// </summary>
    public async Task<string?> GetLastUpdatedTimestampAsync()
    {
        var response = await _http.GetAsync(MetaUrl);
        if (!response.IsSuccessStatusCode) return null;
        var json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.TryGetProperty("fields", out var f))
            return GetStr(f, "updatedAt") ?? GetTimestamp(f, "updatedAt")?.ToString("o");
        return null;
    }

    /// <summary>
    /// meta/lastUpdated 문서를 현재 시각으로 갱신한다.
    /// </summary>
    public async Task TouchLastUpdatedAsync()
    {
        var body = JsonSerializer.Serialize(new
        {
            fields = new Dictionary<string, object>
            {
                ["updatedAt"] = TsVal(DateTime.UtcNow),
                ["source"] = SVal("wpf"),
            }
        });
        var content = new StringContent(body, Encoding.UTF8, "application/json");
        var request = new HttpRequestMessage(new HttpMethod("PATCH"), MetaUrl) { Content = content };
        var response = await _http.SendAsync(request);
        response.EnsureSuccessStatusCode();
    }

    // ── Mapping: BabyEvent → Firestore JSON ──

    internal static string MapToFirestore(BabyEvent evt, string source, bool isNew)
    {
        var fields = new Dictionary<string, object>
        {
            ["id"] = SVal(evt.Id.ToString()),
            ["date"] = TsVal(evt.FullDateTime ?? evt.Date),
            ["category"] = SVal(evt.Category.ToString()),
            ["detail"] = SVal(evt.Detail),
            ["amount"] = SVal(evt.Amount),
            ["note"] = SVal(evt.Note),
            ["source"] = SVal(source),
            ["updatedAt"] = TsVal(DateTime.UtcNow),
        };

        if (isNew) fields["createdAt"] = TsVal(DateTime.UtcNow);
        if (evt.Time.HasValue) fields["time"] = SVal(evt.Time.Value.ToString(@"hh\:mm"));
        if (evt.DayNumber.HasValue) fields["dayNumber"] = IVal(evt.DayNumber.Value);
        if (evt.DailyFeedTotal.HasValue) fields["dailyFeedTotal"] = DVal(evt.DailyFeedTotal.Value);
        if (evt.FormulaProduct != null) fields["formulaProduct"] = SVal(evt.FormulaProduct);
        if (evt.FormulaAmount.HasValue) fields["formulaAmount"] = IVal(evt.FormulaAmount.Value);
        if (evt.BreastfeedAmount.HasValue) fields["breastfeedAmount"] = IVal(evt.BreastfeedAmount.Value);
        if (evt.FeedingCount.HasValue) fields["feedingCount"] = IVal(evt.FeedingCount.Value);
        if (evt.FeedingInterval.HasValue) fields["feedingInterval"] = SVal(evt.FeedingInterval.Value.ToString(@"hh\:mm"));
        if (evt.NextExpected.HasValue) fields["nextExpected"] = SVal(evt.NextExpected.Value.ToString(@"hh\:mm"));
        if (evt.HasUrine.HasValue) fields["hasUrine"] = BVal(evt.HasUrine.Value);
        if (evt.HasStool.HasValue) fields["hasStool"] = BVal(evt.HasStool.Value);
        if (evt.ImmediateNotice.HasValue) fields["immediateNotice"] = BVal(evt.ImmediateNotice.Value);
        if (evt.SolidAmount.HasValue) fields["solidAmount"] = IVal(evt.SolidAmount.Value);
        if (evt.SolidCount.HasValue) fields["solidCount"] = IVal(evt.SolidCount.Value);
        if (evt.Allergens.Count > 0) fields["allergens"] = AllergensVal(evt.Allergens);

        return JsonSerializer.Serialize(new { fields });
    }

    // ── Mapping: Firestore JSON → BabyEvent ──

    internal static BabyEvent? MapFromFirestore(JsonElement doc)
    {
        if (!doc.TryGetProperty("fields", out var f)) return null;

        var evt = new BabyEvent
        {
            Detail = GetStr(f, "detail") ?? "",
            Amount = GetStr(f, "amount") ?? "-",
            Note = GetStr(f, "note") ?? "",
        };

        var idStr = GetStr(f, "id");
        if (Guid.TryParse(idStr, out var guid)) evt.Id = guid;

        var catStr = GetStr(f, "category") ?? "기타";
        if (Enum.TryParse<EventCategory>(catStr, out var cat)) evt.Category = cat;
        else evt.Category = EventCategory.기타;

        if (GetTimestamp(f, "date") is DateTime dt)
        {
            evt.Date = dt.Date;
            if (dt.TimeOfDay.TotalSeconds > 0)
                evt.Time = dt.TimeOfDay;
        }

        var timeStr = GetStr(f, "time");
        if (timeStr != null && TimeSpan.TryParse(timeStr, out var ts))
            evt.Time = ts;

        evt.DayNumber = GetInt(f, "dayNumber");
        evt.DailyFeedTotal = GetDouble(f, "dailyFeedTotal");
        evt.FormulaProduct = GetStr(f, "formulaProduct");
        evt.FormulaAmount = GetInt(f, "formulaAmount");
        evt.BreastfeedAmount = GetInt(f, "breastfeedAmount");
        evt.FeedingCount = GetInt(f, "feedingCount");
        evt.HasUrine = GetBool(f, "hasUrine");
        evt.HasStool = GetBool(f, "hasStool");
        evt.ImmediateNotice = GetBool(f, "immediateNotice");
        evt.SolidAmount = GetInt(f, "solidAmount");
        evt.SolidCount = GetInt(f, "solidCount");
        evt.Allergens = GetAllergens(f);

        var intervalStr = GetStr(f, "feedingInterval");
        if (intervalStr != null && TimeSpan.TryParse(intervalStr, out var fi))
            evt.FeedingInterval = fi;

        return evt;
    }

    // ── Firestore value helpers ──
    private static object SVal(string v) => new { stringValue = v };
    private static object IVal(int v) => new { integerValue = v.ToString() };
    private static object DVal(double v) => new { doubleValue = v };
    private static object BVal(bool v) => new { booleanValue = v };
    private static object TsVal(DateTime v) => new { timestampValue = v.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ") };

    private static object AllergensVal(IEnumerable<Allergen> items) => new
    {
        arrayValue = new
        {
            values = items.Select(a => new
            {
                mapValue = new
                {
                    fields = new { name = SVal(a.Name), status = SVal(AllergenFormat.ToCode(a.Status)) }
                }
            }).ToArray()
        }
    };

    private static List<Allergen> GetAllergens(JsonElement f)
    {
        var list = new List<Allergen>();
        if (!f.TryGetProperty("allergens", out var prop)
            || !prop.TryGetProperty("arrayValue", out var arr)
            || !arr.TryGetProperty("values", out var values)) return list;

        foreach (var v in values.EnumerateArray())
        {
            if (!v.TryGetProperty("mapValue", out var map) || !map.TryGetProperty("fields", out var item)) continue;
            var name = GetStr(item, "name");
            if (!string.IsNullOrWhiteSpace(name))
                list.Add(new Allergen(name, AllergenFormat.FromCode(GetStr(item, "status"))));
        }
        return list;
    }

    private static string? GetStr(JsonElement f, string key)
    {
        if (f.TryGetProperty(key, out var prop) && prop.TryGetProperty("stringValue", out var sv))
            return sv.GetString();
        return null;
    }

    private static int? GetInt(JsonElement f, string key)
    {
        if (f.TryGetProperty(key, out var prop) && prop.TryGetProperty("integerValue", out var iv))
            return int.TryParse(iv.GetString(), out var n) ? n : null;
        return null;
    }

    private static double? GetDouble(JsonElement f, string key)
    {
        if (f.TryGetProperty(key, out var prop) && prop.TryGetProperty("doubleValue", out var dv))
            return dv.GetDouble();
        return null;
    }

    private static bool? GetBool(JsonElement f, string key)
    {
        if (f.TryGetProperty(key, out var prop) && prop.TryGetProperty("booleanValue", out var bv))
            return bv.GetBoolean();
        return null;
    }

    private static DateTime? GetTimestamp(JsonElement f, string key)
    {
        if (f.TryGetProperty(key, out var prop) && prop.TryGetProperty("timestampValue", out var tv))
            return DateTime.TryParse(tv.GetString(), out var dt) ? dt.ToLocalTime() : null;
        return null;
    }
}
