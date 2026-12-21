using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using qlthuvien.Areas.Admin.Models;
using qlthuvien.Models;
using qlthuvien.Models.Entities;

namespace qlthuvien.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin,Librarian")]
public class StatisticsController : Controller
{
    private readonly DataContext _db;

    public StatisticsController(DataContext db) => _db = db;

    public async Task<IActionResult> Index(int? year)
    {
        var currentYear = DateTime.UtcNow.Year;
        var years = await _db.LoanRecords
            .Select(x => x.BorrowedAtUtc.Year)
            .Distinct()
            .OrderByDescending(x => x)
            .ToListAsync();

        if (!years.Contains(currentYear))
            years.Insert(0, currentYear);

        var selectedYear = year.HasValue && years.Contains(year.Value)
            ? year.Value
            : currentYear;
        var start = new DateTime(selectedYear, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var end = start.AddYears(1);

        var monthlyCounts = await _db.LoanRecords
            .Where(x => x.BorrowedAtUtc >= start && x.BorrowedAtUtc < end)
            .GroupBy(x => x.BorrowedAtUtc.Month)
            .Select(group => new { Month = group.Key, Count = group.Count() })
            .ToListAsync();

        var model = new StatisticsViewModel
        {
            Year = selectedYear,
            AvailableYears = years,
            ActiveBookCount = await _db.tblSach.CountAsync(x => x.IsActive),
            CopyCount = await _db.BookCopies.CountAsync(),
            AvailableCopyCount = await _db.BookCopies.CountAsync(x => x.Status == BookCopyStatus.Available),
            ReaderCount = await _db.AdminUsers.CountAsync(x => x.IsActive && x.Role.Ten_Vai_tro == "Reader"),
            LoanRecordCount = monthlyCounts.Sum(x => x.Count),
            ActiveLoanItemCount = await _db.LoanItems.CountAsync(x => x.ReturnedAtUtc == null),
            OverdueItemCount = await _db.LoanItems.CountAsync(x => x.ReturnedAtUtc == null && x.DueAtUtc < DateTime.UtcNow),
            RecordedFines = await _db.LoanItems
                .Where(x => x.ReturnedAtUtc >= start && x.ReturnedAtUtc < end)
                .SumAsync(x => (decimal?)x.FineAmount) ?? 0,
            MonthlyLoans = Enumerable.Range(1, 12)
                .Select(month => new MonthlyLoanStatistic
                {
                    Month = $"Tháng {month}",
                    Count = monthlyCounts.FirstOrDefault(x => x.Month == month)?.Count ?? 0
                })
                .ToList(),
            PopularBooks = await _db.LoanItems.AsNoTracking()
                .Where(x => x.LoanRecord.BorrowedAtUtc >= start && x.LoanRecord.BorrowedAtUtc < end)
                .GroupBy(x => x.BookCopy.Book.Title)
                .Select(group => new PopularBookStatistic
                {
                    Title = group.Key,
                    BorrowCount = group.Count()
                })
                .OrderByDescending(x => x.BorrowCount)
                .ThenBy(x => x.Title)
                .Take(10)
                .ToListAsync()
        };

        return View(model);
    }
}