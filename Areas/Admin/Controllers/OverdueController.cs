using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using qlthuvien.Areas.Admin.Models;
using qlthuvien.Models;
using qlthuvien.Models.Entities;

namespace qlthuvien.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin,Librarian")]
public class OverdueController : Controller
{
    private readonly DataContext _db;

    public OverdueController(DataContext db) => _db = db;

    public async Task<IActionResult> Index(string? searchTerm)
    {
        var now = DateTime.UtcNow;
        searchTerm = searchTerm?.Trim();
        var query = _db.LoanItems.AsNoTracking()
            .Where(x => x.ReturnedAtUtc == null && x.DueAtUtc < now);

        if (!string.IsNullOrEmpty(searchTerm))
        {
            query = query.Where(x =>
                x.LoanRecord.Borrower.FullName.Contains(searchTerm)
                || x.BookCopy.Book.Title.Contains(searchTerm)
                || x.BookCopy.Barcode.Contains(searchTerm));
        }

        var overdueLoans = await query
            .OrderBy(x => x.DueAtUtc)
            .Select(x => new OverdueLoanViewModel
            {
                LoanItemId = x.Id,
                BorrowerName = x.LoanRecord.Borrower.FullName,
                BookTitle = x.BookCopy.Book.Title,
                Barcode = x.BookCopy.Barcode,
                BorrowedAtUtc = x.LoanRecord.BorrowedAtUtc,
                DueAtUtc = x.DueAtUtc,
                FineAmount = x.FineAmount
            })
            .ToListAsync();

        foreach (var loan in overdueLoans)
        {
            loan.OverdueDays = (int)Math.Ceiling((now - loan.DueAtUtc).TotalDays);
        }

        ViewData["SearchTerm"] = searchTerm;
        return View(overdueLoans);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordReturn(RecordOverdueReturnViewModel model, string? searchTerm)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Tiền phạt không hợp lệ.";
            return RedirectToAction(nameof(Index), new { searchTerm });
        }

        var now = DateTime.UtcNow;
        var loanItem = await _db.LoanItems
            .Include(x => x.BookCopy)
            .SingleOrDefaultAsync(x => x.Id == model.LoanItemId);

        if (loanItem is null) return NotFound();
        if (loanItem.ReturnedAtUtc.HasValue || loanItem.DueAtUtc >= now)
        {
            TempData["Error"] = "Khoản mượn này đã được trả hoặc không còn quá hạn.";
            return RedirectToAction(nameof(Index), new { searchTerm });
        }

        loanItem.ReturnedAtUtc = now;
        loanItem.FineAmount = model.FineAmount;
        if (loanItem.BookCopy.Status == BookCopyStatus.OnLoan)
        {
            loanItem.BookCopy.Status = BookCopyStatus.Available;
        }

        await _db.SaveChangesAsync();
        TempData["Success"] = "Đã ghi nhận trả sách và tiền phạt.";
        return RedirectToAction(nameof(Index), new { searchTerm });
    }
}
