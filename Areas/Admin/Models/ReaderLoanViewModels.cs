namespace qlthuvien.Areas.Admin.Models;

public class ReaderLoanViewModel
{
    public int Id { get; set; }
    public DateTime BorrowedAtUtc { get; set; }
    public List<ReaderLoanItemViewModel> Items { get; set; } = [];
}

public class ReaderLoanItemViewModel
{
    public int Id { get; set; }
    public string BookTitle { get; set; } = string.Empty;
    public string Barcode { get; set; } = string.Empty;
    public DateTime DueAtUtc { get; set; }
    public DateTime? ReturnedAtUtc { get; set; }
    public decimal FineAmount { get; set; }
}
