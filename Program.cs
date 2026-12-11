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
}

app.Run();
