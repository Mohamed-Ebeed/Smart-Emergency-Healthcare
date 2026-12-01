
using SmartEmergency.Application.DependencyInjection;
using SmartEmergency.Infrastructure.DependencyInjection;
using SmartEmergency.Infrastructure.Identity;

var builder = WebApplication.CreateBuilder(args);

// Dependency Injection
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

// MVC
builder.Services.AddControllersWithViews();

var app = builder.Build();

// HTTP Request Pipeline
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

// First admin account (development only)
if (app.Environment.IsDevelopment())
    await app.Services.SeedAdminAsync(app.Configuration);
app.Run();
