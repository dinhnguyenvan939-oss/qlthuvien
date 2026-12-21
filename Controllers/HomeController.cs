using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using qlthuvien.Models;

namespace qlthuvien.Controllers;

public class HomeController : Controller
{
    private readonly DataContext _db;

    public HomeController(DataContext db) => _db = db;

    public async Task<IActionResult> Index()
    {
        var books = await _db.tblSach.AsNoTracking()
            .Where(x => x.IsActive && x.Genre.IsActive && x.Genre.Category.IsActive)
            .Include(x => x.Genre).ThenInclude(x => x.Category)
            .Include(x => x.Publisher)
            .Include(x => x.BookAuthors).ThenInclude(x => x.Author)
            .Include(x => x.Copies)
            .Include(x => x.DigitalResources)
            .OrderByDescending(x => x.Id).Take(8).ToListAsync();

        return View(new CatalogIndexViewModel
        {
            Books = books.Select(CatalogBookCardViewModel.From).ToList()
        });
    }

    public IActionResult Privacy() => View();

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}