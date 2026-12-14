using EgeMania.Data;
using EgeMania.Services;
using Microsoft.AspNetCore.Mvc;

namespace EgeMania.Controllers
{
    public class StreakController : AcademyBaseController
    {
        public StreakController(AppDbContext db, GameService game) : base(db, game) { }

        [HttpPost]
        public async Task<IActionResult> Restore()
        {
            var user = await CurrentUserAsync();
            if (await StreakInfo.RestoreAsync(Game, user))
            {
                await Db.SaveChangesAsync();
                TempData["Success"] = $"Серия возобновлена: {user.StreakDays} дн. Огонь Академии снова горит.";
            }
            else TempData["Error"] = "Серия не потеряна, возобновлять нечего.";
            return Back();
        }

        [HttpPost]
        public async Task<IActionResult> Restart()
        {
            var user = await CurrentUserAsync();
            if (await StreakInfo.RestartAsync(Game, user))
            {
                await Db.SaveChangesAsync();
                TempData["Success"] = "Новая серия началась: день 1. Удачи, маг!";
            }
            else TempData["Error"] = "Серия не потеряна, начинать заново не нужно.";
            return Back();
        }

        // Возврат на страницу, с которой нажали кнопку
        private IActionResult Back()
        {
            if (Uri.TryCreate(Request.Headers.Referer.ToString(), UriKind.Absolute, out var uri) &&
                Url.IsLocalUrl(uri.PathAndQuery))
                return LocalRedirect(uri.PathAndQuery);
            return RedirectToAction("Hall", "Home");
        }
    }
}
