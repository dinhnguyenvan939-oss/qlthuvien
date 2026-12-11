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
public class DigitalResourcesController : Controller
{
    private const long MaxUploadBytes = 25 * 1024 * 1024;
    private const string StorageFolder = "App_Data/DigitalResources";

    private static readonly IReadOnlyDictionary<string, string> AllowedExtensions =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".pdf"] = "application/pdf",
            [".epub"] = "application/epub+zip",
            [".doc"] = "application/msword",
            [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            [".txt"] = "text/plain"
        };

    private readonly DataContext _db;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<DigitalResourcesController> _logger;

    public DigitalResourcesController(
        DataContext db,
        IWebHostEnvironment environment,
        ILogger<DigitalResourcesController> logger)
    {
        _db = db;
        _environment = environment;
        _logger = logger;
    }

    public async Task<IActionResult> Index(string? search)
    {
        var query = _db.DigitalResources.AsNoTracking().Include(x => x.Book).AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var keyword = search.Trim();
            query = query.Where(x => x.Title.Contains(keyword) || x.Book.Title.Contains(keyword));
        }

        ViewBag.Search = search;
        var resources = await query.OrderBy(x => x.Book.Title).ThenBy(x => x.Title).ToListAsync();
        return View(resources);
    }

    public async Task<IActionResult> Create()
    {
        await LoadBooksAsync();
        ViewData["FormAction"] = nameof(Create);
        return View("Form", new DigitalResourceFormViewModel());
    }

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(27 * 1024 * 1024)]
    public async Task<IActionResult> Create(DigitalResourceFormViewModel model)
    {
        if (model.Upload is null)
            ModelState.AddModelError(nameof(model.Upload), "Vui lòng chọn tệp tài liệu.");

        if (ModelState.IsValid && !await _db.tblSach.AnyAsync(x => x.Id == model.BookId))
            ModelState.AddModelError(nameof(model.BookId), "Sách được chọn không tồn tại.");

        StoredUpload? upload = null;
        if (ModelState.IsValid)
            upload = await SaveUploadAsync(model.Upload!);

        if (!ModelState.IsValid || upload is null)
        {
            await PrepareFormAsync(model, nameof(Create));
            return View("Form", model);
        }

        var resource = new DigitalResource
        {
            BookId = model.BookId,
            Title = model.Title.Trim(),
            FilePath = upload.RelativePath,
            MediaType = upload.MediaType,
            IsActive = model.IsActive,
            UploadedAtUtc = DateTime.UtcNow
        };

        _db.DigitalResources.Add(resource);
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            TryDeleteStoredFile(upload.RelativePath);
            ModelState.AddModelError(string.Empty, "Không thể lưu tài liệu. Hãy kiểm tra sách được chọn và thử lại.");
            await PrepareFormAsync(model, nameof(Create));
            return View("Form", model);
        }

        TempData["Success"] = "Đã thêm tài liệu số.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Edit(int id)
    {
        var resource = await _db.DigitalResources.FindAsync(id);
        if (resource is null) return NotFound();

        var model = new DigitalResourceFormViewModel
        {
            Id = resource.Id,
            BookId = resource.BookId,
            Title = resource.Title,
            IsActive = resource.IsActive
        };
        await PrepareFormAsync(model, nameof(Edit), resource.FilePath);
        return View("Form", model);
    }

    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(27 * 1024 * 1024)]
    public async Task<IActionResult> Edit(DigitalResourceFormViewModel model)
    {
        var resource = await _db.DigitalResources.FindAsync(model.Id);
        if (resource is null) return NotFound();

        if (ModelState.IsValid && !await _db.tblSach.AnyAsync(x => x.Id == model.BookId))
            ModelState.AddModelError(nameof(model.BookId), "Sách được chọn không tồn tại.");

        StoredUpload? replacement = null;
        if (ModelState.IsValid && model.Upload is not null)
            replacement = await SaveUploadAsync(model.Upload);

        if (!ModelState.IsValid)
        {
            await PrepareFormAsync(model, nameof(Edit), resource.FilePath);
            return View("Form", model);
        }

        resource.BookId = model.BookId;
        resource.Title = model.Title.Trim();
        resource.IsActive = model.IsActive;
        var previousPath = resource.FilePath;
        if (replacement is not null)
        {
            resource.FilePath = replacement.RelativePath;
            resource.MediaType = replacement.MediaType;
        }

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            if (replacement is not null) TryDeleteStoredFile(replacement.RelativePath);
            ModelState.AddModelError(string.Empty, "Không thể cập nhật tài liệu. Hãy kiểm tra thông tin và thử lại.");
            await PrepareFormAsync(model, nameof(Edit), previousPath);
            return View("Form", model);
        }

        if (replacement is not null) TryDeleteStoredFile(previousPath);
        TempData["Success"] = "Đã cập nhật tài liệu số.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Delete(int id)
    {
        var resource = await _db.DigitalResources.AsNoTracking().Include(x => x.Book)
            .FirstOrDefaultAsync(x => x.Id == id);
        return resource is null ? NotFound() : View(resource);
    }

    [HttpPost, ActionName("Delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var resource = await _db.DigitalResources.FindAsync(id);
        if (resource is null) return NotFound();

        var storedPath = resource.FilePath;
        _db.DigitalResources.Remove(resource);
        await _db.SaveChangesAsync();
        TryDeleteStoredFile(storedPath);

        TempData["Success"] = "Đã xóa tài liệu số.";
        return RedirectToAction(nameof(Index));
    }

    public async Task<IActionResult> Download(int id)
    {
        var resource = await _db.DigitalResources.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (resource is null || !resource.IsActive) return NotFound();
        if (!TryResolveStoredFile(resource.FilePath, out var fullPath) || !System.IO.File.Exists(fullPath))
            return NotFound("Không tìm thấy tệp đã tải lên.");

        var extension = Path.GetExtension(fullPath);
        var downloadName = $"{resource.Title}{extension}";
        var contentType = string.IsNullOrWhiteSpace(resource.MediaType)
            ? "application/octet-stream"
            : resource.MediaType;
        return PhysicalFile(fullPath, contentType, downloadName);
    }

    private async Task PrepareFormAsync(
        DigitalResourceFormViewModel model,
        string action,
        string? currentFilePath = null)
    {
        await LoadBooksAsync(model.BookId);
        ViewData["FormAction"] = action;
        ViewBag.CurrentFilePath = currentFilePath;
    }

    private async Task LoadBooksAsync(int? selectedBookId = null)
    {
        var books = await _db.tblSach.AsNoTracking()
            .OrderBy(x => x.Title)
            .Select(x => new SelectListItem($"{x.Title} — {x.ISBN}", x.Id.ToString(), x.Id == selectedBookId))
            .ToListAsync();
        ViewBag.Books = books;
    }

    private async Task<StoredUpload?> SaveUploadAsync(Microsoft.AspNetCore.Http.IFormFile file)
    {
        if (file.Length <= 0)
        {
            ModelState.AddModelError(nameof(DigitalResourceFormViewModel.Upload), "Tệp được chọn đang trống.");
            return null;
        }
        if (file.Length > MaxUploadBytes)
        {
            ModelState.AddModelError(nameof(DigitalResourceFormViewModel.Upload), "Dung lượng tệp tối đa là 25 MB.");
            return null;
        }

        var extension = Path.GetExtension(Path.GetFileName(file.FileName));
        if (!AllowedExtensions.TryGetValue(extension, out var mediaType))
        {
            ModelState.AddModelError(nameof(DigitalResourceFormViewModel.Upload), "Chỉ nhận tệp PDF, EPUB, DOC, DOCX hoặc TXT.");
            return null;
        }

        var fileName = $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}";
        var relativePath = $"{StorageFolder}/{fileName}";
        var fullPath = Path.Combine(_environment.ContentRootPath, "App_Data", "DigitalResources", fileName);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);

        try
        {
            await using var stream = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
            await file.CopyToAsync(stream);
        }
        catch
        {
            TryDeleteStoredFile(relativePath);
            throw;
        }

        return new StoredUpload(relativePath, mediaType);
    }

    private bool TryResolveStoredFile(string relativePath, out string fullPath)
    {
        fullPath = string.Empty;
        var normalized = relativePath.Replace('\\', '/');
        var prefix = StorageFolder + "/";
        if (!normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;

        var storageRoot = Path.GetFullPath(Path.Combine(_environment.ContentRootPath, "App_Data", "DigitalResources"));
        var candidate = Path.GetFullPath(Path.Combine(_environment.ContentRootPath, normalized.Replace('/', Path.DirectorySeparatorChar)));
        var rootWithSeparator = storageRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!candidate.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase)) return false;

        fullPath = candidate;
        return true;
    }

    private void TryDeleteStoredFile(string relativePath)
    {
        if (!TryResolveStoredFile(relativePath, out var fullPath)) return;
        try
        {
            if (System.IO.File.Exists(fullPath)) System.IO.File.Delete(fullPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(exception, "Could not remove stored digital resource file {FilePath}.", relativePath);
        }
    }

    private sealed record StoredUpload(string RelativePath, string MediaType);
}
