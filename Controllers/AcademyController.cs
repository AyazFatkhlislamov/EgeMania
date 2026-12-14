using EgeMania.Data;
using EgeMania.Models;
using EgeMania.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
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

            ViewData["AchProgress"] = await AchievementProgress.LoadAsync(Db, user);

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

        // Выбор тематической аватарки
        [HttpPost]
        public async Task<IActionResult> SetAvatar(string? code)
        {
            if (!Avatars.IsValid(code))
            {
                TempData["Error"] = "Такого облика в Академии нет.";
                return RedirectToAction(nameof(Profile));
            }

            var user = await CurrentUserAsync();
            user.AvatarCode = code!;
            await Db.SaveChangesAsync();
            TempData["Success"] = "Новый облик выбран.";
            return RedirectToAction(nameof(Profile));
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
                BonusXp = GameService.TrialBonus(count),
                PassPercent = GameRules.TrialPassPercent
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
            var won = percent >= GameRules.TrialPassPercent;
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
                passPercent = GameRules.TrialPassPercent,
                won,
                flawless,
                bonusXp = bonus,
                newAchievements = achievements
            });
        }

        // ---------- Настройки ----------
        public async Task<IActionResult> Settings(string? tab)
        {
            var user = await CurrentUserAsync();
            var allowed = new[] { "general", "plan", "about", "contacts", "help" };

            return View(new SettingsVm
            {
                User = user,
                Tab = tab != null && allowed.Contains(tab) ? tab : "general",
                Plans = SubscriptionPlans.All,
                Current = user.IsPremium ? SubscriptionPlans.Find(user.SubscriptionPlan) ?? SubscriptionPlans.All[0] : null,
                Version = GameRules.SiteVersion
            });
        }

        // Оформление подписки (демо, без настоящей оплаты)
        [HttpPost]
        public async Task<IActionResult> Subscribe(string? plan)
        {
            var p = SubscriptionPlans.Find(plan);
            if (p == null)
            {
                TempData["Error"] = "Выбери тариф подписки.";
                return RedirectToAction(nameof(Settings), new { tab = "plan" });
            }

            var user = await CurrentUserAsync();
            user.IsPremium = true;
            user.SubscriptionPlan = p.Code;
            await Db.SaveChangesAsync();

            TempData["Success"] = $"Подписка Академии оформлена на {p.Title.ToLowerInvariant()}: открыты все 11 книг.";
            return RedirectToAction(nameof(Settings), new { tab = "plan" });
        }

        // Отмена подписки: выбранные книги остаются, но новые выбрать нельзя
        [HttpPost]
        public async Task<IActionResult> CancelSubscription()
        {
            var user = await CurrentUserAsync();
            if (!user.IsPremium)
            {
                TempData["Error"] = "Подписка и так не оформлена.";
                return RedirectToAction(nameof(Settings), new { tab = "plan" });
            }

            user.IsPremium = false;
            user.SubscriptionPlan = null;
            await Db.SaveChangesAsync();

            TempData["Success"] = "Подписка Академии отменена. Уже выбранные книги остаются в твоей Книге мага.";
            return RedirectToAction(nameof(Settings), new { tab = "plan" });
        }

        // Удаление аккаунта: нужно ввести слово «удалить»
        [HttpPost]
        public async Task<IActionResult> DeleteAccount(string? confirm)
        {
            if (!string.Equals((confirm ?? "").Trim(), "удалить", StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] = "Чтобы удалить аккаунт, введи слово «удалить».";
                return RedirectToAction(nameof(Settings));
            }

            var uid = Uid;
            await using (var tx = await Db.Database.BeginTransactionAsync())
            {
                await Db.UserAchievements.Where(x => x.UserId == uid).ExecuteDeleteAsync();
                await Db.UserBookmarks.Where(x => x.UserId == uid).ExecuteDeleteAsync();
                await Db.UserMistakes.Where(x => x.UserId == uid).ExecuteDeleteAsync();
                await Db.UserProgress.Where(x => x.UserId == uid).ExecuteDeleteAsync();
                await Db.UserSubjects.Where(x => x.UserId == uid).ExecuteDeleteAsync();
                await Db.Users.Where(x => x.Id == uid).ExecuteDeleteAsync();
                await tx.CommitAsync();
            }

            HttpContext.Session.Clear();
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            TempData["Success"] = "Аккаунт удалён. Двери Академии всегда открыты, если захочешь вернуться.";
            return RedirectToAction("Index", "Home");
        }
    }
}
