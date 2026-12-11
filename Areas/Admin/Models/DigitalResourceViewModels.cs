using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace qlthuvien.Areas.Admin.Models;

public class DigitalResourceFormViewModel
{
    public int Id { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn sách.")]
    [Display(Name = "Sách")]
    public int BookId { get; set; }

    [Required, StringLength(250)]
    [Display(Name = "Tên tài liệu")]
    public string Title { get; set; } = string.Empty;

    [Display(Name = "Tệp tài liệu")]
    public IFormFile? Upload { get; set; }

    [Display(Name = "Đang hoạt động")]
    public bool IsActive { get; set; } = true;
}
