namespace qlthuvien.Areas.Admin.Models;

public class StatisticsViewModel
{
    public int Year { get; set; }
    public List<int> AvailableYears { get; set; } = [];
    public int ActiveBookCount { get; set; }
    public int CopyCount { get; set; }
    public int AvailableCopyCount { get; set; }
    public int ReaderCount { get; set; }
    public int LoanRecordCount { get; set; }
    public int ActiveLoanItemCount { get; set; }
    public int OverdueItemCount { get; set; }
    public decimal RecordedFines { get; set; }
    public List<MonthlyLoanStatistic> MonthlyLoans { get; set; } = [];
    public List<PopularBookStatistic> PopularBooks { get; set; } = [];
}

public class MonthlyLoanStatistic
{
    public string Month { get; set; } = string.Empty;
    public int Count { get; set; }
}

public class PopularBookStatistic
{
    public string Title { get; set; } = string.Empty;
    public int BorrowCount { get; set; }
}