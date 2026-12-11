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

        // Профиль: Книга мага (гримуар) и достижения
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
                CanStartFinal = artifacts >= 4,
                Bookmarks = await Db.UserBookmarks.CountAsync(b => b.UserId == uid),
                OpenMistakes = await Db.UserMistakes.CountAsync(m => m.UserId == uid && !m.IsResolved)
            });
        }

        // Священный Алтарь — отдельная страница
        public async Task<IActionResult> Altar()
        {
            var user = await CurrentUserAsync();
            var uid = user.Id;

            var obtained = await Db.UserSubjects.AsNoTracking().Include(x => x.Subject)
                .Where(x => x.UserId == uid && x.ArtifactObtained)
                .OrderBy(x => x.BossDefeatedAt)
                .ToListAsync();

            var slots = obtained.Take(4).Select(x => new AltarSlotVm
            {
                Filled = true,
                ArtifactName = x.Subject.ArtifactName,
                WizardName = x.Subject.WizardName,
                SubjectName = x.Subject.Name,
                SubjectCode = x.Subject.Code,
                Color = x.Subject.MagicColor
            }).ToList();
            while (slots.Count < 4) slots.Add(new AltarSlotVm());

            return View(new AltarVm
            {
                Slots = slots,
                Obtained = Math.Min(4, obtained.Count),
                CanStartFinal = obtained.Count >= 4,
                FinalDefeated = user.FinalBossDefeated
            });
        }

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

        // Зал испытаний: настройка (предмет + 5/10 заданий), затем start=true
        public async Task<IActionResult> Trials(int? subjectId, int count = 5, bool start = false)
        {
            if (count != 10) count = 5;
            var uid = Uid;

            var subjects = await Db.UserSubjects.AsNoTracking()
                .Where(x => x.UserId == uid).OrderBy(x => x.Subject.SortOrder)
                .Select(x => x.Subject).ToListAsync();

            var pool = Db.Questions.AsNoTracking()
                .Where(q => Db.UserSubjects.Any(us => us.UserId == uid && us.SubjectId == q.SubjectId) &&
                            (subjectId == null || q.SubjectId == subjectId));
            var poolSize = await pool.CountAsync();

            var vm = new TrialsVm
            {
                Subjects = subjects,
                SubjectId = subjectId,
                Count = count,
                PoolSize = poolSize,
                BonusXp = GameService.TrialBonus(count)
            };

            if (start && poolSize > 0)
            {
                var questions = await pool.OrderBy(q => Guid.NewGuid()).Take(count).ToListAsync();
                vm.Started = true;
                vm.Questions = questions.Select(QuestionDto.From).ToList();
                GameService.SaveTrial(HttpContext.Session, new TrialState
                {
                    SubjectId = subjectId,
                    Ids = questions.Select(q => q.Id).ToList()
                });
            }
            return View(vm);
        }

        // Итог испытания: считается по ответам, которые сервер запомнил в сессии
        [HttpPost]
        public async Task<IActionResult> TrialFinish()
        {
            var t = GameService.LoadTrial(HttpContext.Session);
            if (t == null || t.Ids.Count == 0) return BadRequest();

            var total = t.Ids.Count;
            var correct = t.Answers.Count(a => a.Value && t.Ids.Contains(a.Key));
            var percent = correct * 100 / total;
            var won = percent >= 60;
            var flawless = correct == total;

            var bonus = 0;
            var achievements = new List<string>();

            if (!t.Finished)
            {
                var user = await CurrentUserAsync();
                t.Finished = true;

                if (flawless)
                {
                    bonus = GameService.TrialBonus(total);
                    user.Xp += bonus;
                }
                if (won) achievements.AddRange(await Game.GrantAllAsync(user, "trial_first"));

                await Game.TouchStreakAsync(user);
                await Db.SaveChangesAsync();
                GameService.SaveTrial(HttpContext.Session, t);
            }

            return Json(new
            {
                correct,
                total,
                percent,
                won,
                flawless,
                bonusXp = bonus,
                newAchievements = achievements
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
