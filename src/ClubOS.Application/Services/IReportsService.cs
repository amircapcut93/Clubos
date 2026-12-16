using ClubOS.Application.DTOs;

namespace ClubOS.Application.Services;

public interface IReportsService
{
    Task<ComprehensiveReportDto> GetComprehensiveReportAsync(
        ReportPeriod period,
        bool allowSampleFallback = true,
        CancellationToken cancellationToken = default);

    Task<string> ExportSummaryCsvAsync(
        ComprehensiveReportDto report,
        string exportDirectory,
        CancellationToken cancellationToken = default);
}
