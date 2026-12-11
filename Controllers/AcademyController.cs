using EgeMania.Data;
using EgeMania.Models;
using EgeMania.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EgeMania.Controllers
{
    public class AcademyController : AcademyBaseController
    {
        public AcademyController(AppDbContext db, GameService game) : base(db, game) { }

        // Профиль, Книга мага, Достижения, Священный Алтарь
        public async Task<IActionResult> Profile()
        {
            var user = await CurrentUserAsync();
            var uid = user.Id;

            var mine = await Db.UserSubjects.AsNoTracking().Include(x => x.Subject)
                .Where(x => x.UserId == uid).OrderBy(x => x.SelectedAt).ToListAsync();
            var percents = await Game.GetSubjectPercentsAsync(uid);
            var earned = await Db.UserAchievements.AsNoTracking()
                .Where(x => x.UserId == uid).Select(x => x.AchievementId).ToListAsync();
            var all = await Db.Achievements.AsNoTracking().OrderBy(a => a.Id).ToListAsync();
            var artifacts = mine.Count(x => x.ArtifactObtained);

            return View(new ProfileVm
            {
                User = user,
                Rank = Ranks.GetTitle(user.Xp),
                NextXp = Ranks.GetNextThreshold(user.Xp),
                AcademyPercent = mine.Count == 0 ? 0 : (int)mine.Average(m => percents.GetValueOrDefault(m.SubjectId)),
                BossesDefeated = mine.Count(x => x.BossDefeated),
                CompletedNodes = await Db.UserProgress.CountAsync(p => p.UserId == uid && p.IsCompleted),
                MaxBooks = user.IsPremium ? 11 : 4,
                MageBook = mine,
                Achievements = all.Select(a => new AchievementVm { Achievement = a, Earned = earned.Contains(a.Id) }).ToList(),
                Artifacts = artifacts,
                CanStartFinal = artifacts >= 4
            });
        }

        public IActionResult Altar() => Redirect(Url.Action(nameof(Profile)) + "#altar");

        // Библиотека: изученные конспекты и закладки
        public async Task<IActionResult> Library()
        {
            var uid = Uid;
            var notes = await Db.PathNodes.AsNoTracking()
                .Include(n => n.Level).ThenInclude(l => l.Subject)
                .Where(n => n.NodeType == NodeTypes.Note &&
                            Db.UserProgress.Any(p => p.UserId == uid && p.NodeId == n.Id && p.IsCompleted))
                .OrderBy(n => n.Level.Subject.SortOrder).ThenBy(n => n.Level.Number).ThenBy(n => n.OrderIndex)
                .ToListAsync();

            var bookmarks = await Db.PathNodes.AsNoTracking()
                .Include(n => n.Level).ThenInclude(l => l.Subject)
                .Where(n => Db.UserBookmarks.Any(b => b.UserId == uid && b.NodeId == n.Id))
                .OrderBy(n => n.Level.Subject.SortOrder).ThenBy(n => n.Level.Number).ThenBy(n => n.OrderIndex)
                .ToListAsync();

            return View(new LibraryVm { Notes = notes, Bookmarks = bookmarks });
        }

        // Зал артефактов
        public async Task<IActionResult> Artifacts()
        {
            var uid = Uid;
            var items = await Db.UserSubjects.AsNoTracking().Include(x => x.Subject)
                .Where(x => x.UserId == uid).OrderBy(x => x.Subject.SortOrder).ToListAsync();
            return View(new ArtifactsVm { Items = items });
        }

        // Работа над ошибками
        public async Task<IActionResult> Mistakes(int? subjectId)
        {
            var uid = Uid;
            var list = await Db.UserMistakes.AsNoTracking()
                .Include(m => m.Question).ThenInclude(q => q.Subject)
                .Where(m => m.UserId == uid && !m.IsResolved &&
                            (subjectId == null || m.Question.SubjectId == subjectId))
                .OrderByDescending(m => m.CreatedAt)
                .ToListAsync();

            return View(new MistakesVm
            {
                SubjectId = subjectId,
                Items = list.Select(m => new MistakeItemVm
                {
                    SubjectName = m.Question.Subject.Name,
                    Source = m.Source,
                    UserAnswer = m.UserAnswer,
                    Question = QuestionDto.From(m.Question)
                }).ToList()
            });
        }

        // Зал испытаний: 5 случайных заданий по выбранным предметам
        public async Task<IActionResult> Trials(int? subjectId)
        {
            var uid = Uid;
            var subjects = await Db.UserSubjects.AsNoTracking()
                .Where(x => x.UserId == uid).OrderBy(x => x.Subject.SortOrder)
                .Select(x => x.Subject).ToListAsync();

            var questions = await Db.Questions.AsNoTracking()
                .Where(q => Db.UserSubjects.Any(us => us.UserId == uid && us.SubjectId == q.SubjectId) &&
                            (subjectId == null || q.SubjectId == subjectId))
                .OrderBy(q => Guid.NewGuid())
                .Take(5)
                .ToListAsync();

            return View(new TrialsVm
            {
                Subjects = subjects,
                SubjectId = subjectId,
                Questions = questions.Select(QuestionDto.From).ToList()
            });
        }

        // Лазарет: восстановить сердца
        [HttpPost]
        public async Task<IActionResult> Heal()
        {
            var user = await CurrentUserAsync();
            user.Hearts = 3;
            await Db.SaveChangesAsync();
            TempData["Success"] = "Лазарет исцелил твои раны: сердца восстановлены.";
            return RedirectToAction(nameof(Profile));
        }

        // Демо-подписка Академии (без настоящей оплаты)
        [HttpPost]
        public async Task<IActionResult> Subscribe()
        {
            var user = await CurrentUserAsync();
            user.IsPremium = !user.IsPremium;
            await Db.SaveChangesAsync();
            TempData["Success"] = user.IsPremium
                ? "Подписка Академии оформлена: открыты все 11 книг."
                : "Подписка Академии отключена.";
            return RedirectToAction(nameof(Profile));
        }
    }
}
