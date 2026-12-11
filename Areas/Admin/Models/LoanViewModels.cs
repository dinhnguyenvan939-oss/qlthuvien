using System.ComponentModel.DataAnnotations;

namespace qlthuvien.Areas.Admin.Models;

public class LoanCreateViewModel
{
    [Display(Name = "Bạn đọc")]
    [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn bạn đọc.")]
    public int BorrowerId { get; set; }

    [Display(Name = "Hạn trả")]
    [DataType(DataType.Date)]
    public DateTime DueDate { get; set; } = DateTime.Today.AddDays(14);

    [Display(Name = "Ghi chú")]
    [StringLength(1000)]
    public string? Notes { get; set; }

    [Display(Name = "Các bản sách")]
    public List<int> SelectedCopyIds { get; set; } = new();

    public IReadOnlyList<AvailableBookCopyViewModel> AvailableCopies { get; set; } = Array.Empty<AvailableBookCopyViewModel>();
}

public class AvailableBookCopyViewModel
{
    public int Id { get; set; }
    public string Barcode { get; set; } = string.Empty;
    public string BookTitle { get; set; } = string.Empty;
    public string ISBN { get; set; } = string.Empty;
}

public class LoanListItemViewModel
{
    public int Id { get; set; }
    public string BorrowerName { get; set; } = string.Empty;
    public string BorrowerUserName { get; set; } = string.Empty;
    public string ProcessorName { get; set; } = string.Empty;
    public DateTime BorrowedAtUtc { get; set; }
    public int ItemCount { get; set; }
    public int UnreturnedCount { get; set; }
    public bool IsReturned => UnreturnedCount == 0;
}
