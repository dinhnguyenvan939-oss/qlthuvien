using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using qlthuvien.Areas.Admin.Models;
using qlthuvien.Models;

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
            ItemOrder = 4,
            IsActive = true,
            AreaName = "Admin",
            ControllerName = "Overdue",
            ActionName = "Index",
            Icon = "bi bi-clock-history"
        });
        await db.SaveChangesAsync();
    }
}

app.Run();