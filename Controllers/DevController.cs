using EgeMania.Data;
using EgeMania.Models;
using EgeMania.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EgeMania.Controllers
{
    // Инструменты для проверки: в рабочей среде возвращают 404
    public class DevController : AcademyBaseController
    {
        private readonly IWebHostEnvironment _env;

        public DevController(AppDbContext db, GameService game, IWebHostEnvironment env) : base(db, game)
        {
            _env = env;
        }

        // /Dev/UnlockBoss/{id предмета}: отмечает пройденными все узлы книги до босса, без начисления XP
        public async Task<IActionResult> UnlockBoss(int id)
        {
            if (!_env.IsDevelopment()) return NotFound();

            var uid = Uid;
            var us = await Db.UserSubjects.FirstOrDefaultAsync(x => x.UserId == uid && x.SubjectId == id);
            if (us == null)
            {
                TempData["Error"] = "Сначала выбери эту книгу в Главном зале.";
                return RedirectToAction("Hall", "Home");
            }

            var nodes = await Db.PathNodes
                .Where(n => n.Level.SubjectId == id && n.NodeType != NodeTypes.Boss)
                .ToListAsync();
            var have = await Db.UserProgress
                .Where(p => p.UserId == uid && p.Node.Level.SubjectId == id)
                .ToListAsync();

            foreach (var n in nodes)
            {
                var p = have.FirstOrDefault(x => x.NodeId == n.Id);
                if (p == null)
                {
                    p = new UserProgress { UserId = uid, NodeId = n.Id };
                    Db.UserProgress.Add(p);
                }
                if (!p.IsCompleted)
                {
                    p.IsCompleted = true;
                    p.BestScore = 100;
                    p.Attempts = Math.Max(p.Attempts, 1);
                    p.CompletedAt = DateTime.Now;
                }
            }
            us.BossCooldownUntil = null;
            await Db.SaveChangesAsync();

            TempData["Success"] = "DEV: путь открыт до Колдуна (опыт не начислялся).";
            return RedirectToAction("Index", "Path", new { id, level = 4 });
        }
    }
}
