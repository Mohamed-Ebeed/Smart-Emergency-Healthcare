
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartEmergency.Application.Auth.DTOs;
using SmartEmergency.Domain.Common;
using SmartEmergency.Web.Services.Api;

namespace SmartEmergency.Web.Controllers
{
    [Authorize(Roles = Roles.Admin)]
    public class AdminController : Controller
    {
        private readonly ApiClient _apiClient;

        public AdminController(ApiClient apiClient)
        {
            _apiClient = apiClient;
        }

        public IActionResult Index()
        {
            return View();
        }

        public async Task<IActionResult> Users()
        {
            var token = HttpContext.Session.GetString("AccessToken");

            if (string.IsNullOrEmpty(token))
                return RedirectToAction("Login", "Account");

            var users = await _apiClient.GetAsync<List<UserDto>>(
                "api/auth/users",
                token);

            return View(users ?? new List<UserDto>());
        }

        [HttpGet]
        public IActionResult CreateUser()
        {
            return View(new CreateUserDto());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateUser(CreateUserDto model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var token = HttpContext.Session.GetString("AccessToken");

            if (string.IsNullOrEmpty(token))
                return RedirectToAction("Login", "Account");

            try
            {
                await _apiClient.PostAsync<CreateUserDto, object>(
                    "api/auth/users",
                    model,
                    token);

                TempData["SuccessMessage"] = "User created successfully.";

                return RedirectToAction(nameof(Users));
            }
            catch (HttpRequestException)
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Unable to create user. Please check the entered data.");

                return View(model);
            }
        }
    }
}
