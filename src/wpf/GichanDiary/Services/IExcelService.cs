using GichanDiary.Models;

namespace GichanDiary.Services;

public interface IExcelService
{
    Task<List<BabyEvent>> LoadEventsAsync(string filePath);
    bool IsFileLocked(string filePath);
    Task AppendEventAsync(string filePath, BabyEvent newEvent);
    /// <param name="original">수정 전 기록. 행 번호가 없을 때 이 값으로 행을 찾는다.</param>
    Task UpdateEventAsync(string filePath, BabyEvent updated, BabyEvent? original = null);
    Task DeleteEventAsync(string filePath, BabyEvent target);
    Task<List<BabyEvent>> ImportEventsAsync(string filePath, ImportMode mode);
    Task ExportEventsAsync(string targetPath, List<BabyEvent> events);
    Task<string> CreateBackupAsync(string filePath, string? targetPath = null);
    Task CreateAutoBackupIfNeededAsync(string filePath);
    Task CreateNewFileAsync(string filePath);
}
