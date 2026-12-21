using qlthuvien.Areas.Admin.Models;
using qlthuvien.Models.Entities;

namespace qlthuvien.Models;

public class CatalogIndexViewModel
{
    public string? Search { get; set; }
    public int? CategoryId { get; set; }
    public int? GenreId { get; set; }
    public List<CatalogOptionViewModel> Categories { get; set; } = [];
    public List<CatalogOptionViewModel> Genres { get; set; } = [];
    public List<CatalogBookCardViewModel> Books { get; set; } = [];
}

public class CatalogOptionViewModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}

public class CatalogBookCardViewModel
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string ISBN { get; set; } = string.Empty;
    public string AuthorNames { get; set; } = string.Empty;
    public string GenreName { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public string PublisherName { get; set; } = string.Empty;
    public int? PublishedYear { get; set; }
    public string? Description { get; set; }
    public int AvailableCopies { get; set; }
    public bool HasDigitalResource { get; set; }

    public static CatalogBookCardViewModel From(tblSach book) => new()
    {
        Id = book.Id,
        Title = book.Title,
        ISBN = book.ISBN,
        AuthorNames = string.Join(", ", book.BookAuthors.Select(x => x.Author.FullName)),
        GenreName = book.Genre.Name,
        CategoryName = book.Genre.Category.Name,
        PublisherName = book.Publisher.Name,
        PublishedYear = book.PublishedYear,
        Description = book.Description,
        AvailableCopies = book.Copies.Count(x => x.Status == BookCopyStatus.Available),
        HasDigitalResource = book.DigitalResources.Any(x => x.IsActive)
    };
}

public class CatalogBookDetailsViewModel
{
    public CatalogBookCardViewModel Book { get; set; } = new();
    public List<CatalogDigitalResourceViewModel> DigitalResources { get; set; } = [];
    public bool IsCurrentReaderBorrowing { get; set; }
}

public class CatalogDigitalResourceViewModel
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? MediaType { get; set; }
}
