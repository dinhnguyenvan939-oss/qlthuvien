using System.ComponentModel.DataAnnotations;

namespace qlthuvien.Areas.Admin.Models;

public class OverdueLoanViewModel
{
    public int LoanItemId { get; set; }
    public string BorrowerName { get; set; } = string.Empty;
    public string BookTitle { get; set; } = string.Empty;
    public string Barcode { get; set; } = string.Empty;
    public DateTime BorrowedAtUtc { get; set; }
    public DateTime DueAtUtc { get; set; }
    public int OverdueDays { get; set; }
    public decimal FineAmount { get; set; }
}

public class RecordOverdueReturnViewModel
{
    public int LoanItemId { get; set; }

    [Range(typeof(decimal), "0", "99999999.99", ErrorMessage = "Tiền phạt phải từ 0 đến 99.999.999,99 VNĐ.")]
    public decimal FineAmount { get; set; }
}
