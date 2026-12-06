
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartEmergency.Application.Auth.DTOs;
using SmartEmergency.Web.Services.Api;
using SmartEmergency.Web.ViewModels.Account;

namespace SmartEmergency.Web.Controllers
{
    public class AccountController : Controller
    {
        private readonly ApiClient _apiClient;

        public AccountController(ApiClient apiClient)
        {
            _apiClient = apiClient;
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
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
