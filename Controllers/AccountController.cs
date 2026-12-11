using System.Security.Claims;
using EgeMania.Data;
using EgeMania.Models;
using EgeMania.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EgeMania.Controllers
{
    public class AccountController : Controller
    {
        private readonly AppDbContext _db;
        private readonly PasswordHasher<User> _hasher = new();

        public AccountController(AppDbContext db) => _db = db;

        [HttpGet]
        public IActionResult Register() => View(new RegisterVm());

        [HttpPost]
        public async Task<IActionResult> Register(RegisterVm vm)
        {
            if (!ModelState.IsValid) return View(vm);

            var name = vm.UserName.Trim();
            var email = vm.Email.Trim().ToLowerInvariant();

            if (await _db.Users.AnyAsync(u => u.UserName == name))
                ModelState.AddModelError(nameof(vm.UserName), "Это имя уже занято другим учеником");
            if (await _db.Users.AnyAsync(u => u.Email == email))
                ModelState.AddModelError(nameof(vm.Email), "Ученик с такой почтой уже зачислен");
            if (!ModelState.IsValid) return View(vm);

            var user = new User { UserName = name, Email = email };
            user.PasswordHash = _hasher.HashPassword(user, vm.Password);

            // Основное обучение Академии: русский язык и математика добавляются сразу
            var codes = GameService.MandatoryCodes;
            var mandatoryIds = await _db.Subjects
                .Where(s => codes.Contains(s.Code))
                .Select(s => s.Id)
                .ToListAsync();
            foreach (var sid in mandatoryIds)
                user.Subjects.Add(new UserSubject { SubjectId = sid });

            _db.Users.Add(user);
            await _db.SaveChangesAsync();

            await SignInAsync(user, true);
            return RedirectToAction("Hall", "Home");
        }

        [HttpGet]
        public IActionResult Login() => View(new LoginVm());

        [HttpPost]
        public async Task<IActionResult> Login(LoginVm vm)
        {
            if (!ModelState.IsValid) return View(vm);

            var login = vm.Login.Trim();
            var email = login.ToLowerInvariant();
            var user = await _db.Users.FirstOrDefaultAsync(u => u.UserName == login || u.Email == email);

            if (user == null ||
                _hasher.VerifyHashedPassword(user, user.PasswordHash, vm.Password) == PasswordVerificationResult.Failed)
            {
                ModelState.AddModelError(string.Empty, "Неверное имя или пароль");
                return View(vm);
            }

            await SignInAsync(user, vm.RememberMe);
            return RedirectToAction("Hall", "Home");
        }

        [HttpPost]
        public async Task<IActionResult> Logout()
        {
            HttpContext.Session.Clear();
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction("Index", "Home");
        }

        private async Task SignInAsync(User user, bool persistent)
        {
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new(ClaimTypes.Name, user.UserName)
            };
            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity),
                new AuthenticationProperties { IsPersistent = persistent });
        }
    }
}
