
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartEmergency.Application.Auth.DTOs;
using SmartEmergency.Application.Auth.Interfaces;
using SmartEmergency.Domain.Common;
using SmartEmergency.Infrastructure.Data;
using SmartEmergency.Infrastructure.Identity;
using SmartEmergency.Web.Services.Api;
using SmartEmergency.Web.ViewModels.Account;

namespace SmartEmergency.Web.Controllers
{
    public class AccountController : Controller
    {
        private readonly ApiClient _apiClient;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly ApplicationDbContext _db;
        private readonly IJwtTokenService _jwtTokenService;
        private readonly IConfiguration _configuration;

        public AccountController(
            ApiClient apiClient,
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            ApplicationDbContext db,
            IJwtTokenService jwtTokenService,
            IConfiguration configuration)
        {
            _apiClient = apiClient;
            _userManager = userManager;
            _signInManager = signInManager;
            _db = db;
            _jwtTokenService = jwtTokenService;
            _configuration = configuration;
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
            ViewBag.GoogleLoginEnabled = IsGoogleLoginConfigured();
            return View(new LoginViewModel
            {
                ReturnUrl = returnUrl
            });
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model)
        {
            ViewBag.GoogleLoginEnabled = IsGoogleLoginConfigured();

            if (!ModelState.IsValid)
                return View(model);

            try
            {
                var result = await _apiClient.PostAsync<LoginDto, AuthResponseDto>(
                    "api/auth/login",
                    new LoginDto
                    {
                        Email = model.Email,
                        Password = model.Password
                    });

                if (result?.User == null ||
                    string.IsNullOrWhiteSpace(result.Token))
                {
                    ModelState.AddModelError(
                        string.Empty,
                        "Invalid response from authentication service.");

                    return View(model);
                }

                await SignInUserAsync(result, model.RememberMe);

                if (!string.IsNullOrWhiteSpace(model.ReturnUrl) &&
                    Url.IsLocalUrl(model.ReturnUrl))
                {
                    return Redirect(model.ReturnUrl);
                }

                return RedirectToAction("Index", "Home");
            }
            catch (HttpRequestException)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Invalid email or password.");

                return View(model);
            }
            catch (Exception)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Unable to connect to the authentication service.");

                return View(model);
            }
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ExternalLogin(string provider, string? returnUrl = null)
        {
            if (!string.Equals(provider, "Google", StringComparison.OrdinalIgnoreCase) || !IsGoogleLoginConfigured())
            {
                TempData["Error"] = "Google sign-in is not configured yet.";
                return RedirectToAction(nameof(Login));
            }

            var redirectUrl = Url.Action(nameof(ExternalLoginCallback), new { returnUrl });
            var properties = _signInManager.ConfigureExternalAuthenticationProperties(provider, redirectUrl!);
            return Challenge(properties, provider);
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> ExternalLoginCallback(string? returnUrl = null, string? remoteError = null)
        {
            if (!string.IsNullOrWhiteSpace(remoteError))
            {
                TempData["Error"] = "Google sign-in was cancelled or could not be completed.";
                return RedirectToAction(nameof(Login));
            }

            var info = await _signInManager.GetExternalLoginInfoAsync();
            if (info is null)
            {
                TempData["Error"] = "Google sign-in information could not be read. Please try again.";
                return RedirectToAction(nameof(Login));
            }

            var verifiedClaim = info.Principal.FindFirst("urn:google:email_verified")?.Value;
            var email = info.Principal.FindFirstValue(ClaimTypes.Email);
            var fullName = info.Principal.FindFirstValue(ClaimTypes.Name);
            if (!string.Equals(verifiedClaim, "true", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(email))
            {
                await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
                TempData["Error"] = "Google must provide a verified email address to sign in.";
                return RedirectToAction(nameof(Login));
            }

            try
            {
                var user = await _userManager.FindByLoginAsync(info.LoginProvider, info.ProviderKey);
                if (user is null)
                {
                    user = await _userManager.FindByEmailAsync(email);
                    if (user is not null)
                    {
                        var linked = await _userManager.AddLoginAsync(user, info);
                        if (!linked.Succeeded)
                            throw new InvalidOperationException(string.Join("; ", linked.Errors.Select(e => e.Description)));
                    }
                    else
                    {
                        await using var transaction = await _db.Database.BeginTransactionAsync();
                        user = new ApplicationUser
                        {
                            UserName = email,
                            Email = email,
                            EmailConfirmed = true,
                            FullName = string.IsNullOrWhiteSpace(fullName) ? email : fullName
                        };

                        var created = await _userManager.CreateAsync(user);
                        if (!created.Succeeded)
                            throw new InvalidOperationException(string.Join("; ", created.Errors.Select(e => e.Description)));

                        var role = await _userManager.AddToRoleAsync(user, Roles.Patient);
                        if (!role.Succeeded)
                            throw new InvalidOperationException(string.Join("; ", role.Errors.Select(e => e.Description)));

                        _db.Patients.Add(new SmartEmergency.Domain.Entities.Patient { UserId = user.Id });
                        var login = await _userManager.AddLoginAsync(user, info);
                        if (!login.Succeeded)
                            throw new InvalidOperationException(string.Join("; ", login.Errors.Select(e => e.Description)));

                        await _db.SaveChangesAsync();
                        await transaction.CommitAsync();
                    }
                }

                var roles = await _userManager.GetRolesAsync(user);
                var roleName = roles.FirstOrDefault();
                if (string.IsNullOrWhiteSpace(roleName))
                    throw new InvalidOperationException("The account has no assigned role.");

                var token = _jwtTokenService.CreateToken(new UserDto
                {
                    Id = user.Id,
                    FullName = user.FullName,
                    Email = user.Email ?? email,
                    PhoneNumber = user.PhoneNumber ?? string.Empty,
                    Role = roleName
                });

                await SignInUserAsync(token, false);
                await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);

                if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                    return Redirect(returnUrl);

                return RedirectToAction("Index", "Home");
            }
            catch (Exception ex)
            {
                await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);
                // Keep provider details in server logs; do not expose them to the browser.
                HttpContext.RequestServices.GetRequiredService<ILogger<AccountController>>()
                    .LogError(ex, "Google external sign-in failed.");
                TempData["Error"] = "Google sign-in could not be completed for this account.";
                return RedirectToAction(nameof(Login));
            }
        }

        private bool IsGoogleLoginConfigured()
            => !string.IsNullOrWhiteSpace(_configuration["Authentication:Google:ClientId"])
               && !string.IsNullOrWhiteSpace(_configuration["Authentication:Google:ClientSecret"]);

        [AllowAnonymous]
        [HttpGet]
        public IActionResult Register()
        {
            return View(new RegisterViewModel());
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            try
            {
                var result = await _apiClient.PostAsync<RegisterDto, AuthResponseDto>(
                    "api/auth/register",
                    new RegisterDto
                    {
                        FullName = model.FullName,
                        Email = model.Email,
                        PhoneNumber = model.PhoneNumber,
                        Gender = model.Gender,
                        DateOfBirth = model.DateOfBirth,
                        Address = model.Address,
                        Password = model.Password,
                        ConfirmPassword = model.ConfirmPassword
                    });

                if (result?.User == null ||
                    string.IsNullOrWhiteSpace(result.Token))
                {
                    ModelState.AddModelError(
                        string.Empty,
                        "Registration could not be completed.");

                    return View(model);
                }

                await SignInUserAsync(result, false);

                return RedirectToAction("Index", "Home");
            }
            catch (HttpRequestException)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Registration failed. Please check your information.");

                return View(model);
            }
            catch (Exception)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Unable to connect to the authentication service.");

                return View(model);
            }
        }

        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            try
            {
                await _apiClient.PostAsync<object, object>(
                    "api/auth/logout",
                    new { });
            }
            catch
            {
                // Clear local authentication even if API logout fails.
            }

            HttpContext.Session.Clear();

            await HttpContext.SignOutAsync(
                IdentityConstants.ApplicationScheme);

            return RedirectToAction("Login");
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult AccessDenied()
        {
            return View();
        }

        private async Task SignInUserAsync(
            AuthResponseDto response,
            bool rememberMe)
        {
            HttpContext.Session.SetString(
                "AccessToken",
                response.Token);

            var claims = new List<Claim>
            {
                new Claim(
                    ClaimTypes.NameIdentifier,
                    response.User.Id),

                new Claim(
                    ClaimTypes.Name,
                    response.User.FullName),

                new Claim(
                    "FullName",
                    response.User.FullName),

                new Claim(
                    ClaimTypes.Email,
                    response.User.Email),

                new Claim(
                    ClaimTypes.Role,
                    response.User.Role)
            };

            var identity = new ClaimsIdentity(
                claims,
                IdentityConstants.ApplicationScheme);

            var principal = new ClaimsPrincipal(identity);

            var properties = new AuthenticationProperties
            {
                IsPersistent = rememberMe,
                ExpiresUtc = new DateTimeOffset(
                    response.ExpiresAt.ToUniversalTime())
            };

            await HttpContext.SignInAsync(
                IdentityConstants.ApplicationScheme,
                principal,
                properties);
        }
    }
}
