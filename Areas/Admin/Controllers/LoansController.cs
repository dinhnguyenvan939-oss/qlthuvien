using System.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using qlthuvien.Areas.Admin.Models;
using qlthuvien.Models;
using qlthuvien.Models.Entities;

namespace qlthuvien.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin,Librarian")]
public class LoansController : Controller
{
    private readonly DataContext _db;

    public LoansController(DataContext db) => _db = db;

    public async Task<IActionResult> Index(string? search, string? status)
    {
        var loans = _db.LoanRecords.AsNoTracking()
            .Include(x => x.Borrower)
            .Include(x => x.ProcessedBy)
            .Include(x => x.Items)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var keyword = search.Trim();
            loans = loans.Where(x => x.Borrower.FullName.Contains(keyword)
                || x.Borrower.UserName.Contains(keyword)
                || x.Items.Any(i => i.BookCopy.Barcode.Contains(keyword)
                    || i.BookCopy.Book.Title.Contains(keyword)));
        }

        var rows = await loans.OrderByDescending(x => x.BorrowedAtUtc)
            .Select(x => new LoanListItemViewModel
            {
                Id = x.Id,
                BorrowerName = x.Borrower.FullName,
                BorrowerUserName = x.Borrower.UserName,
                ProcessorName = x.ProcessedBy == null ? "—" : x.ProcessedBy.FullName,
                BorrowedAtUtc = x.BorrowedAtUtc,
                ItemCount = x.Items.Count,
                UnreturnedCount = x.Items.Count(i => i.ReturnedAtUtc == null)
            }).ToListAsync();

        if (status == "active") rows = rows.Where(x => !x.IsReturned).ToList();
        else if (status == "returned") rows = rows.Where(x => x.IsReturned).ToList();

        ViewBag.Search = search;
        ViewBag.Status = status;
        ViewBag.ActiveCount = await _db.LoanItems.CountAsync(x => x.ReturnedAtUtc == null);
        ViewBag.TodayCount = await _db.LoanRecords.CountAsync(x => x.BorrowedAtUtc >= DateTime.UtcNow.Date);
        return View(rows);
    }

    public async Task<IActionResult> Create()
    {
        var model = new LoanCreateViewModel();
        await LoadCreateOptionsAsync(model);
        return View(model);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(LoanCreateViewModel model)
    {
        if (model.DueDate.Date < DateTime.Today)
            ModelState.AddModelError(nameof(model.DueDate), "Hạn trả không được nằm trước hôm nay.");
        if (model.SelectedCopyIds.Count == 0)
            ModelState.AddModelError(nameof(model.SelectedCopyIds), "Chọn ít nhất một bản sách để lập phiếu.");
        if (model.SelectedCopyIds.Distinct().Count() != model.SelectedCopyIds.Count)
            ModelState.AddModelError(nameof(model.SelectedCopyIds), "Danh sách bản sách bị trùng.");

        var borrower = await _db.AdminUsers.Include(x => x.Role)
            .SingleOrDefaultAsync(x => x.UserID == model.BorrowerId && x.IsActive && x.Role.Ten_Vai_tro == "Reader");
        if (borrower is null)
            ModelState.AddModelError(nameof(model.BorrowerId), "Bạn đọc không tồn tại hoặc đang bị khóa.");

        if (!ModelState.IsValid)
        {
            await LoadCreateOptionsAsync(model);
            return View(model);
        }

        // Serialize checkout operations so the same physical copy cannot be issued twice.
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var selectedIds = model.SelectedCopyIds.Distinct().ToArray();
        var copies = await _db.BookCopies.Include(x => x.Book)
            .Where(x => selectedIds.Contains(x.Id)
                && x.Status == BookCopyStatus.Available
                && x.Book.IsActive)
            .ToListAsync();
        if (copies.Count != selectedIds.Length)
        {
            await transaction.RollbackAsync();
            ModelState.AddModelError(nameof(model.SelectedCopyIds), "Có bản sách vừa được mượn hoặc không còn khả dụng. Hãy chọn lại.");
            await LoadCreateOptionsAsync(model);
            return View(model);
        }

        var duplicateBook = copies.GroupBy(x => x.BookId).Any(group => group.Count() > 1);
        if (duplicateBook)
        {
            await transaction.RollbackAsync();
            ModelState.AddModelError(nameof(model.SelectedCopyIds), "Mỗi phiếu chỉ được chọn một bản cho mỗi đầu sách.");
            await LoadCreateOptionsAsync(model);
            return View(model);
        }

        var selectedBookIds = copies.Select(x => x.BookId).ToArray();
        var alreadyBorrowedBook = await _db.LoanItems.AnyAsync(x =>
            x.LoanRecord.BorrowerId == borrower!.UserID
            && x.ReturnedAtUtc == null
            && selectedBookIds.Contains(x.BookCopy.BookId));
        if (alreadyBorrowedBook)
        {
            await transaction.RollbackAsync();
            ModelState.AddModelError(nameof(model.SelectedCopyIds), "Bạn đọc đang mượn ít nhất một trong các đầu sách đã chọn. Chỉ có thể mượn thêm đầu sách khác hoặc trả bản đang mượn trước.");
            await LoadCreateOptionsAsync(model);
            return View(model);
        }

        var processorId = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : (int?)null;
        var dueAtUtc = DateTime.SpecifyKind(model.DueDate.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc);
        var record = new LoanRecord
        {
            BorrowerId = borrower!.UserID,
            ProcessedById = processorId,
            BorrowedAtUtc = DateTime.UtcNow,
            Notes = string.IsNullOrWhiteSpace(model.Notes) ? null : model.Notes.Trim()
        };

        foreach (var copy in copies)
        {
            copy.Status = BookCopyStatus.OnLoan;
            record.Items.Add(new LoanItem
            {
                BookCopyId = copy.Id,
                DueAtUtc = dueAtUtc,
                FineAmount = 0
            });
        }

        _db.LoanRecords.Add(record);
        try
        {
            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync();
            ModelState.AddModelError(string.Empty, "Không thể lập phiếu. Hãy tải lại trang và kiểm tra tình trạng bản sách.");
            await LoadCreateOptionsAsync(model);
            return View(model);
        }

        TempData["Success"] = $"Đã lập phiếu mượn #{record.Id} cho bạn đọc {borrower.FullName}.";
        return RedirectToAction(nameof(Details), new { id = record.Id });
    }

    public async Task<IActionResult> Details(int id)
    {
        var record = await _db.LoanRecords.AsNoTracking()
            .Include(x => x.Borrower)
            .Include(x => x.ProcessedBy)
            .Include(x => x.Items).ThenInclude(x => x.BookCopy).ThenInclude(x => x.Book)
            .SingleOrDefaultAsync(x => x.Id == id);
        return record is null ? NotFound() : View(record);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Return(int id, int loanId)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        var item = await _db.LoanItems.Include(x => x.BookCopy)
            .SingleOrDefaultAsync(x => x.Id == id && x.LoanRecordId == loanId);
        if (item is null) return NotFound();
        if (item.ReturnedAtUtc is not null)
        {
            await transaction.RollbackAsync();
            TempData["Error"] = "Cuốn sách này đã được ghi nhận trả trước đó.";
            return RedirectToAction(nameof(Details), new { id = loanId });
        }

        item.ReturnedAtUtc = DateTime.UtcNow;
        item.BookCopy.Status = BookCopyStatus.Available;
        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        TempData["Success"] = $"Đã ghi nhận trả sách {item.BookCopy.Barcode}.";
        return RedirectToAction(nameof(Details), new { id = loanId });
    }

    private async Task LoadCreateOptionsAsync(LoanCreateViewModel model)
    {
        var readers = await _db.AdminUsers.AsNoTracking()
            .Where(x => x.IsActive && x.Role.Ten_Vai_tro == "Reader")
            .OrderBy(x => x.FullName)
            .Select(x => new { x.UserID, Display = x.FullName + " (" + x.UserName + ")" })
            .ToListAsync();
        ViewBag.Borrowers = new SelectList(readers, "UserID", "Display", model.BorrowerId);
        model.AvailableCopies = await _db.BookCopies.AsNoTracking()
            .Where(x => x.Status == BookCopyStatus.Available && x.Book.IsActive)
            .OrderBy(x => x.Book.Title).ThenBy(x => x.Barcode)
            .Select(x => new AvailableBookCopyViewModel
            {
                Id = x.Id,
                Barcode = x.Barcode,
                BookTitle = x.Book.Title,
                ISBN = x.Book.ISBN
            }).ToListAsync();
    }
}
