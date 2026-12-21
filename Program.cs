using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using qlthuvien.Areas.Admin.Models;
using qlthuvien.Models;
using qlthuvien.Models.Entities;
using qlthuvien.Utilities;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' was not found.");

builder.Services.AddDbContext<DataContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Admin/Login/Index";
        options.AccessDeniedPath = "/Admin/Login/AccessDenied";
        options.Cookie.Name = "QuanLyThuVien.Auth";
        options.SlidingExpiration = true;
    });
builder.Services.AddAuthorization();
builder.Services.AddControllersWithViews();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Dashboard}/{action=Index}/{id?}");
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<DataContext>();
    await db.Database.EnsureCreatedAsync();
    var statisticsMenuExists = await db.AdminMenu.AnyAsync(x =>
        x.AreaName == "Admin" && x.ControllerName == "Statistics" && x.ActionName == "Index");
    if (!statisticsMenuExists)
    {
        db.AdminMenu.Add(new AdminMenu
        {
            ItemName = "Thống kê",
            ItemLevel = 1,
            ParentLevel = 0,
            ItemOrder = 8,
            IsActive = true,
            AreaName = "Admin",
            ControllerName = "Statistics",
            ActionName = "Index",
            Icon = "bi bi-bar-chart-line"
        });
        await db.SaveChangesAsync();
    }
    var overdueMenuExists = await db.AdminMenu.AnyAsync(x =>
        x.AreaName == "Admin" && x.ControllerName == "Overdue" && x.ActionName == "Index");
    if (!overdueMenuExists)
    {
        db.AdminMenu.Add(new AdminMenu
        {
            ItemName = "Quản lý quá hạn",
            ItemLevel = 1,
            ParentLevel = 0,
            ItemOrder = 7,
            IsActive = true,
            AreaName = "Admin",
            ControllerName = "Overdue",
            ActionName = "Index",
            Icon = "bi bi-clock-history"
        });
        await db.SaveChangesAsync();
    }

    if (!await db.AdminMenu.AnyAsync(x => x.ControllerName == "Loans" && x.ActionName == "Index"))
    {
        db.AdminMenu.Add(new AdminMenu
        {
            ItemName = "Quản lý mượn trả",
            ItemLevel = 1,
            ParentLevel = 0,
            ItemOrder = 6,
            IsActive = true,
            AreaName = "Admin",
            ControllerName = "Loans",
            ActionName = "Index",
            Icon = "bi bi-arrow-left-right"
        });
        await db.SaveChangesAsync();
    }

    // Seed a demo reader and loan history only when the connected database has no loans.
    var demoReader = await db.AdminUsers.Include(x => x.Role)
        .FirstOrDefaultAsync(x => x.UserName == "docgia1");
    if (demoReader is null)
    {
        var readerRole = await db.tblVaiTro.FirstOrDefaultAsync(x => x.Ten_Vai_tro == "Reader");
        if (readerRole is not null)
        {
            demoReader = new AdminUser
            {
                UserName = "docgia1",
                Email = "docgia1@example.com",
                PasswordHash = PasswordService.Hash("DocGia@123"),
                FullName = "Nguyễn Minh Anh",
                IsActive = true,
                RoleId = readerRole.Ma_Vai_tro,
                CreatedAtUtc = DateTime.UtcNow
            };
            db.AdminUsers.Add(demoReader);
            await db.SaveChangesAsync();
        }
    }

    if (demoReader is not null && !await db.LoanRecords.AnyAsync())
    {
        var availableCopies = await db.BookCopies.Include(x => x.Book)
            .Where(x => x.Status == BookCopyStatus.Available && x.Book.IsActive)
            .OrderBy(x => x.Id).Take(2).ToListAsync();
        if (availableCopies.Count > 0)
        {
            var staffId = await db.AdminUsers.Where(x => x.IsActive && (x.Role.Ten_Vai_tro == "Admin" || x.Role.Ten_Vai_tro == "Librarian"))
                .Select(x => (int?)x.UserID).FirstOrDefaultAsync();
            var now = DateTime.UtcNow;
            var activeRecord = new LoanRecord
            {
                BorrowerId = demoReader.UserID,
                ProcessedById = staffId,
                BorrowedAtUtc = now.AddDays(-2),
                Notes = "Phiếu mẫu: đang mượn sách",
                Items = new List<LoanItem>
                {
                    new() { BookCopyId = availableCopies[0].Id, DueAtUtc = now.AddDays(12), FineAmount = 0 }
                }
            };
            availableCopies[0].Status = BookCopyStatus.OnLoan;
            db.LoanRecords.Add(activeRecord);

            if (availableCopies.Count > 1)
            {
                var returnedRecord = new LoanRecord
                {
                    BorrowerId = demoReader.UserID,
                    ProcessedById = staffId,
                    BorrowedAtUtc = now.AddDays(-20),
                    Notes = "Phiếu mẫu: đã trả sách",
                    Items = new List<LoanItem>
                    {
                        new()
                        {
                            BookCopyId = availableCopies[1].Id,
                            DueAtUtc = now.AddDays(-15),
                            ReturnedAtUtc = now.AddDays(-18),
                            FineAmount = 0
                        }
                    }
                };
                db.LoanRecords.Add(returnedRecord);
            }

            await db.SaveChangesAsync();
        }
    }

    var copyTargets = new Dictionary<int, int> { [1] = 5, [2] = 7, [3] = 4, [4] = 10, [5] = 6 };
    foreach (var (bookId, targetCount) in copyTargets)
    {
        if (!await db.tblSach.AnyAsync(x => x.Id == bookId)) continue;
        var currentCount = await db.BookCopies.CountAsync(x => x.BookId == bookId);
        for (var number = currentCount + 1; number <= targetCount; number++)
        {
            db.BookCopies.Add(new BookCopy
            {
                BookId = bookId,
                Barcode = $"LIB-DEMO-{bookId}-{number:D3}",
                Status = BookCopyStatus.Available,
                AcquiredAtUtc = DateTime.UtcNow
            });
        }
    }

    var digitalSamples = new (int BookId, string Title, string FileName)[]
    {
        (1, "Phiếu đọc hiểu – Mắt biếc (tài liệu mẫu)", "mat-biec-doc-hieu.txt"),
        (2, "Phiếu đọc hiểu – Dế Mèn phiêu lưu ký (tài liệu mẫu)", "de-men-phieu-luu-ky-doc-hieu.txt"),
        (3, "Phiếu đọc hiểu – Chí Phèo (tài liệu mẫu)", "chi-pheo-doc-hieu.txt"),
        (4, "Ghi chú học tập – Clean Code (tài liệu mẫu)", "clean-code-ghi-chu.txt"),
        (5, "Phiếu đọc hiểu – 1984 (tài liệu mẫu)", "1984-doc-hieu.txt")
    };
    foreach (var sample in digitalSamples)
    {
        var filePath = $"App_Data/DigitalResources/{sample.FileName}";
        if (!await db.tblSach.AnyAsync(x => x.Id == sample.BookId)
            || await db.DigitalResources.AnyAsync(x => x.FilePath == filePath)) continue;

        db.DigitalResources.Add(new DigitalResource
        {
            BookId = sample.BookId,
            Title = sample.Title,
            FilePath = filePath,
            MediaType = "text/plain",
            IsActive = true,
            UploadedAtUtc = DateTime.UtcNow
        });
    }
    await db.SaveChangesAsync();
}

app.Run();
