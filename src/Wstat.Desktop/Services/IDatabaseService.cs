using Wstat.Desktop.Models;

namespace Wstat.Desktop.Services;

public interface IDatabaseService
{
    void InsertOrUpdateActive(ActivityRecord record);
    void CloseActive(ActivityRecord record);
    void CloseOrphanedRecords();
    void UpdateBrowserUrl(int recordId, string url);
    (DateTime start, DateTime? end) GetDateRange(DateFilter filter, DateTime? specificDate = null,
        DateTime? rangeStart = null, DateTime? rangeEnd = null);
    List<AppSummary> GetAppSummary(DateFilter filter, DateTime? specificDate = null,
        DateTime? rangeStart = null, DateTime? rangeEnd = null);
    List<UrlSummary> GetUrlSummary(DateFilter filter, DateTime? specificDate = null,
        DateTime? rangeStart = null, DateTime? rangeEnd = null);
    List<TimelineEntry> GetTimeline(DateFilter filter, DateTime? specificDate = null,
        DateTime? rangeStart = null, DateTime? rangeEnd = null);
    int DeleteRecordsForDay(DateTime day);
    int DeleteProblematicRecordsForDay(DateTime day);
    int DeleteRecordsByIds(List<int> ids);
    int DeleteRecordsOlderThan(int retentionDays);
}
