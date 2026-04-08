using LoopWebStream.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace LoopWebStream.Controllers
{
    public class AccountController : Controller
    {
        private readonly UserService _users;
        private readonly IConfiguration _config;

        public AccountController(UserService users, IConfiguration config)
        {
            _users = users;
            _config = config;
        }

        // ── LOGIN ────────────────────────────────────────────────────

        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Home");

            ViewBag.ReturnUrl = returnUrl;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string usernameOrEmail, string password, string? returnUrl = null)
        {
            if (string.IsNullOrWhiteSpace(usernameOrEmail) || string.IsNullOrWhiteSpace(password))
            {
                ViewBag.Error = "Por favor completa todos los campos.";
                ViewBag.ReturnUrl = returnUrl;
                return View();
            }

            var user = _users.Login(usernameOrEmail, password);

            if (user is null)
            {
                ViewBag.Error = "Usuario o contraseña incorrectos.";
                ViewBag.ReturnUrl = returnUrl;
                return View();
            }

            // Crear claims
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.Username),
                new Claim(ClaimTypes.Name,           user.Username),
                new Claim(ClaimTypes.GivenName,      user.FirstName),
                new Claim(ClaimTypes.Surname,        user.LastName),
                new Claim(ClaimTypes.Email,          user.Email),
            };

            var identity  = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                new AuthenticationProperties
                {
                    IsPersistent = true,
                    ExpiresUtc   = DateTimeOffset.UtcNow.AddDays(7)
                });

            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);

            return RedirectToAction("Index", "Home");
        }

        // ── REGISTRO ─────────────────────────────────────────────────

        [HttpGet]
        public IActionResult Register()
        {
            // La vista cargará un modal de autorización antes de mostrar el formulario
            return View();
        }

        /// <summary>
        /// Endpoint AJAX: valida la contraseña de acceso a la página de registro.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult ValidateRegisterPassword([FromBody] PasswordValidationRequest req)
        {
            var expected = _config["RegistrationPassword"] ?? string.Empty;

            if (req?.Password == expected)
                return Json(new { success = true });

            return Json(new { success = false, message = "Contraseña de autorización incorrecta." });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Register(
            string username, string firstName, string lastName,
            string email, string password, string confirmPassword)
        {
            void ReturnWithError(string msg)
            {
                ViewBag.Error       = msg;
                ViewBag.FormVisible = true;
                ViewBag.Username    = username;
                ViewBag.FirstName   = firstName;
                ViewBag.LastName    = lastName;
                ViewBag.Email       = email;
            }

            if (string.IsNullOrWhiteSpace(username)    ||
                string.IsNullOrWhiteSpace(firstName)   ||
                string.IsNullOrWhiteSpace(lastName)    ||
                string.IsNullOrWhiteSpace(email)       ||
                string.IsNullOrWhiteSpace(password)    ||
                string.IsNullOrWhiteSpace(confirmPassword))
            {
                ReturnWithError("Por favor completa todos los campos.");
                return View();
            }

            if (password != confirmPassword)
            {
                ReturnWithError("Las contraseñas no coinciden.");
                return View();
            }

            if (password.Length < 6)
            {
                ReturnWithError("La contraseña debe tener al menos 6 caracteres.");
                return View();
            }

            var (ok, error) = _users.Register(username, firstName, lastName, email, password);

            if (!ok)
            {
                ReturnWithError(error);
                return View();
            }

            TempData["Success"] = "Cuenta creada exitosamente. Ya puedes iniciar sesión.";
            return RedirectToAction("Login");
        }

        // ── LOGOUT ───────────────────────────────────────────────────

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction("Login");
        }
    }

    public class PasswordValidationRequest
    {
        public string? Password { get; set; }
    }
}
