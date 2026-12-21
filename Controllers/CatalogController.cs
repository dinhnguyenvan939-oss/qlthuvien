using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using qlthuvien.Models;
using qlthuvien.Models.Entities;

namespace qlthuvien.Controllers;

public class CatalogController : Controller
{
    private const string StorageFolder = "App_Data/DigitalResources";
    private readonly DataContext _db;
    private readonly IWebHostEnvironment _environment;

    public CatalogController(DataContext db, IWebHostEnvironment environment)
    {
        _db = db;
        _environment = environment;
    }

    public async Task<IActionResult> Index(string? search, int? categoryId, int? genreId)
    {
        var query = _db.tblSach.AsNoTracking()
            .Where(x => x.IsActive && x.Genre.IsActive && x.Genre.Category.IsActive)
            .Include(x => x.Genre).ThenInclude(x => x.Category)
            .Include(x => x.Publisher)
            .Include(x => x.BookAuthors).ThenInclude(x => x.Author)
            .Include(x => x.Copies)
            .Include(x => x.DigitalResources)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var keyword = search.Trim();
            query = query.Where(x => x.Title.Contains(keyword)
                || x.ISBN.Contains(keyword)
                || x.Publisher.Name.Contains(keyword)
                || x.BookAuthors.Any(author => author.Author.FullName.Contains(keyword)));
        }

        if (categoryId.HasValue)
            query = query.Where(x => x.Genre.CategoryId == categoryId.Value);
        if (genreId.HasValue)
            query = query.Where(x => x.GenreId == genreId.Value);

        var books = await query.OrderBy(x => x.Title).ToListAsync();
        var model = new CatalogIndexViewModel
        {
            Search = search,
            CategoryId = categoryId,
            GenreId = genreId,
            Books = books.Select(CatalogBookCardViewModel.From).ToList(),
            Categories = await _db.tblDanhMuc.AsNoTracking()
                .Where(x => x.IsActive).OrderBy(x => x.Name)
                .Select(x => new CatalogOptionViewModel { Id = x.Id, Name = x.Name }).ToListAsync()
        };

        var genres = _db.tblTheLoai.AsNoTracking().Where(x => x.IsActive);
        if (categoryId.HasValue)
            genres = genres.Where(x => x.CategoryId == categoryId.Value);
        model.Genres = await genres.OrderBy(x => x.Name)
            .Select(x => new CatalogOptionViewModel { Id = x.Id, Name = x.Name }).ToListAsync();

        return View(model);
    }

    public async Task<IActionResult> Details(int id)
    {
        var book = await _db.tblSach.AsNoTracking()
            .Where(x => x.Id == id && x.IsActive && x.Genre.IsActive && x.Genre.Category.IsActive)
            .Include(x => x.Genre).ThenInclude(x => x.Category)
            .Include(x => x.Publisher)
            .Include(x => x.BookAuthors).ThenInclude(x => x.Author)
            .Include(x => x.Copies)
            .Include(x => x.DigitalResources.Where(resource => resource.IsActive))
            .SingleOrDefaultAsync();
        if (book is null) return NotFound();

        var isCurrentReaderBorrowing = false;
        if (User.IsInRole("Reader")
            && int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var readerId))
        {
            isCurrentReaderBorrowing = await _db.LoanItems.AsNoTracking().AnyAsync(x =>
                x.LoanRecord.BorrowerId == readerId
                && x.BookCopy.BookId == id
                && x.ReturnedAtUtc == null);
        }

        return View(new CatalogBookDetailsViewModel
        {
            Book = CatalogBookCardViewModel.From(book),
            IsCurrentReaderBorrowing = isCurrentReaderBorrowing,
            DigitalResources = book.DigitalResources.Select(resource => new CatalogDigitalResourceViewModel
            {
                Id = resource.Id,
                Title = resource.Title,
                MediaType = resource.MediaType
            }).ToList()
        });
    }

    [Authorize(Roles = "Reader,Admin,Librarian")]
    public async Task<IActionResult> Download(int id)
    {
        var resource = await _db.DigitalResources.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && x.IsActive);
        if (resource is null || !TryResolveFile(resource.FilePath, out var fullPath) || !System.IO.File.Exists(fullPath))
            return NotFound();

        var downloadName = $"{resource.Title}{Path.GetExtension(fullPath)}";
        return PhysicalFile(fullPath, resource.MediaType ?? "application/octet-stream", downloadName);
    }

    private bool TryResolveFile(string relativePath, out string fullPath)
    {
        fullPath = string.Empty;
        var normalized = relativePath.Replace('\\', '/');
        if (!normalized.StartsWith(StorageFolder + "/", StringComparison.OrdinalIgnoreCase))
            return false;

        var storageRoot = Path.GetFullPath(Path.Combine(_environment.ContentRootPath, StorageFolder));
        var candidate = Path.GetFullPath(Path.Combine(_environment.ContentRootPath, normalized.Replace('/', Path.DirectorySeparatorChar)));
        var rootPrefix = storageRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!candidate.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            return false;

        fullPath = candidate;
        return true;
    }
}
