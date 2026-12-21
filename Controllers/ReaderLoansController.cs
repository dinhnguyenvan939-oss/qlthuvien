using System.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using qlthuvien.Models;
using qlthuvien.Models.Entities;

namespace qlthuvien.Controllers;

[Authorize(Roles = "Reader")]
public class ReaderLoansController : Controller
{
    private readonly DataContext _db;

    public ReaderLoansController(DataContext db) => _db = db;

    public async Task<IActionResult> Index()
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var readerId))
            return Forbid();

        var loans = await _db.LoanRecords.AsNoTracking()
            .Where(x => x.BorrowerId == readerId)
            .OrderByDescending(x => x.BorrowedAtUtc)
            .Select(x => new Areas.Admin.Models.ReaderLoanViewModel
            {
                Id = x.Id,
                BorrowedAtUtc = x.BorrowedAtUtc,
                Items = x.Items.Select(item => new Areas.Admin.Models.ReaderLoanItemViewModel
                {
                    Id = item.Id,
                    BookTitle = item.BookCopy.Book.Title,
                    Barcode = item.BookCopy.Barcode,
                    DueAtUtc = item.DueAtUtc,
                    ReturnedAtUtc = item.ReturnedAtUtc,
                    FineAmount = item.FineAmount
                }).ToList()
            }).ToListAsync();

        return View(loans);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Borrow(int bookId)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var readerId))
            return Forbid();

        var readerIsActive = await _db.AdminUsers.AnyAsync(x =>
            x.UserID == readerId && x.IsActive && x.Role.Ten_Vai_tro == "Reader");
        if (!readerIsActive) return Forbid();

        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var hasActiveLoan = await _db.LoanItems.AnyAsync(x =>
            x.LoanRecord.BorrowerId == readerId
            && x.BookCopy.BookId == bookId
            && x.ReturnedAtUtc == null);
        if (hasActiveLoan)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Bạn đang mượn một bản của đầu sách này. Hãy trả sách đó trước khi mượn thêm bản cùng đầu sách.";
            return RedirectToAction("Details", "Catalog", new { id = bookId });
        }

        var copy = await _db.BookCopies
            .Where(x => x.BookId == bookId && x.Status == BookCopyStatus.Available
                && x.Book.IsActive && x.Book.Genre.IsActive && x.Book.Genre.Category.IsActive)
            .OrderBy(x => x.Id)
            .FirstOrDefaultAsync();
        if (copy is null)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Sách hiện không còn bản có thể mượn.";
            return RedirectToAction("Details", "Catalog", new { id = bookId });
        }

        copy.Status = BookCopyStatus.OnLoan;
        var loan = new LoanRecord
        {
            BorrowerId = readerId,
            BorrowedAtUtc = DateTime.UtcNow,
            Notes = "Bạn đọc lập phiếu từ trang trực tuyến",
            Items =
            [
                new LoanItem
                {
                    BookCopyId = copy.Id,
                    DueAtUtc = DateTime.UtcNow.Date.AddDays(14).AddTicks(-1),
                    FineAmount = 0
                }
            ]
        };
        _db.LoanRecords.Add(loan);
        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        TempData["Success"] = $"Đã lập phiếu mượn #{loan.Id}. Hạn trả sau 14 ngày.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Return(int id)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var readerId))
            return Forbid();

        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var item = await _db.LoanItems.Include(x => x.LoanRecord).Include(x => x.BookCopy)
            .SingleOrDefaultAsync(x => x.Id == id && x.LoanRecord.BorrowerId == readerId);
        if (item is null) return NotFound();
        if (item.ReturnedAtUtc is not null)
        {
            TempData["Error"] = "Cuốn sách này đã được ghi nhận trả.";
            return RedirectToAction(nameof(Index));
        }
        if (item.DueAtUtc < DateTime.UtcNow)
        {
            TempData["Error"] = "Sách đã quá hạn. Vui lòng mang sách đến thư viện để nhân viên ghi nhận trả và tiền phạt.";
            return RedirectToAction(nameof(Index));
        }

        item.ReturnedAtUtc = DateTime.UtcNow;
        if (item.BookCopy.Status == BookCopyStatus.OnLoan)
            item.BookCopy.Status = BookCopyStatus.Available;
        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        TempData["Success"] = "Đã ghi nhận trả sách.";
        return RedirectToAction(nameof(Index));
    }
}
