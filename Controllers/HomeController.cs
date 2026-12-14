using EgeMania.Data;
using EgeMania.Models;
using EgeMania.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace EgeMania.Controllers
{
    // ---------- Общая база для всех разделов Академии ----------
    [Authorize]
    public abstract class AcademyBaseController : Controller
    {
        protected readonly AppDbContext Db;
        protected readonly GameService Game;

        protected AcademyBaseController(AppDbContext db, GameService game)
        {
            Db = db;
            Game = game;
        }

        protected int Uid => User.GetUserId();

        protected Task<User> CurrentUserAsync()
        {
            var id = Uid;
            return Db.Users.FirstAsync(u => u.Id == id);
        }

        public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var authed = User.Identity?.IsAuthenticated == true;

            // Серия дней: заход на страницу (GET) засчитывается раз в сутки.
            // Потерянная серия не трогается: ученик выбирает «Возобновить» или «Начать заново».
            if (authed && HttpMethods.IsGet(Request.Method))
            {
                var uid = User.GetUserId();
                var user = await Db.Users.FirstOrDefaultAsync(u => u.Id == uid);
                if (user != null && await StreakInfo.VisitAsync(Game, user))
                    await Db.SaveChangesAsync();
            }

            var executed = await next();

            // Достижения по состоянию ученика: после любого успешного POST
            if (authed && HttpMethods.IsPost(Request.Method) && executed.Exception == null)
            {
                try
                {
                    var uid = User.GetUserId();
                    var user = await Db.Users.FirstOrDefaultAsync(u => u.Id == uid);
                    if (user != null)
                    {
                        var got = await MetaAchievements.CheckAsync(Db, Game, user);
                        if (got.Count > 0)
                        {
                            var text = "Новое достижение: " + string.Join(", ", got);
                            var old = TempData.Peek("Success") as string;
                            TempData["Success"] = string.IsNullOrEmpty(old) ? text : old + " · " + text;
                        }
                    }
                }
                catch
                {
                    // достижения не должны ломать основной ответ
                }
            }
        }
    }

    // ---------- Шапка: имя, ранг, аватар, серия дней, артефакты ----------
    public class StudentBarViewComponent : ViewComponent
    {
        private readonly AppDbContext _db;
        public StudentBarViewComponent(AppDbContext db) => _db = db;

        public async Task<IViewComponentResult> InvokeAsync()
        {
            var uid = HttpContext.User.GetUserId();
            var user = await _db.Users.AsNoTracking().FirstAsync(u => u.Id == uid);
            var artifacts = await _db.UserSubjects.CountAsync(x => x.UserId == uid && x.ArtifactObtained);

            ViewData["StreakLost"] = StreakInfo.IsLost(user);
            ViewData["LostDays"] = StreakInfo.LostDays(user);

            return View(new StudentBarVm
            {
                UserName = user.UserName,
                Rank = Ranks.GetTitle(user.Xp),
                Xp = user.Xp,
                Artifacts = artifacts,
                IsPremium = user.IsPremium,
                AvatarCode = user.AvatarCode,
                StreakDays = StreakInfo.Current(user)
            });
        }
    }

    // ---------- Лендинг и Главный зал ----------
    public class HomeController : AcademyBaseController
    {
        public HomeController(AppDbContext db, GameService game) : base(db, game) { }

        [AllowAnonymous]
        public IActionResult Index()
        {
            if (User.Identity?.IsAuthenticated == true) return RedirectToAction(nameof(Hall));
            return View();
        }

        [AllowAnonymous]
        public IActionResult Error() =>
            View(new ErrorViewModel { RequestId = HttpContext.TraceIdentifier });

        public async Task<IActionResult> Hall()
        {
            var user = await CurrentUserAsync();
            var uid = user.Id;
            var subjects = await Db.Subjects.AsNoTracking().OrderBy(s => s.SortOrder).ToListAsync();
            var mine = await Db.UserSubjects.AsNoTracking().Where(x => x.UserId == uid).ToListAsync();
            var percents = await Game.GetSubjectPercentsAsync(uid);
            var max = user.IsPremium ? 11 : 4;

            var vm = new HallVm
            {
                SelectedCount = mine.Count,
                MaxBooks = max,
                IsPremium = user.IsPremium,
                Books = subjects.Select(s =>
                {
                    var us = mine.FirstOrDefault(m => m.SubjectId == s.Id);
                    return new BookVm
                    {
                        Subject = s,
                        Selected = us != null,
                        Locked = us == null && mine.Count >= max,
                        BossDefeated = us?.BossDefeated ?? false,
                        Percent = us != null ? percents.GetValueOrDefault(s.Id) : 0,
                        Mandatory = GameService.MandatoryCodes.Contains(s.Code)
                    };
                }).ToList()
            };
            return View(vm);
        }

        [HttpPost]
        public async Task<IActionResult> Select(int id)
        {
            var user = await CurrentUserAsync();
            var uid = user.Id;

            if (!await Db.Subjects.AnyAsync(s => s.Id == id)) return NotFound();
            if (await Db.UserSubjects.AnyAsync(x => x.UserId == uid && x.SubjectId == id))
                return RedirectToAction(nameof(Hall));

            var count = await Db.UserSubjects.CountAsync(x => x.UserId == uid);
            var max = user.IsPremium ? 11 : 4;
            if (count >= max)
            {
                TempData["Error"] = "На бесплатном обучении можно выбрать только 4 книги. Остальные откроет Подписка Академии.";
            }
            else
            {
                Db.UserSubjects.Add(new UserSubject { UserId = uid, SubjectId = id });
                await Db.SaveChangesAsync();

                var ach = await Game.CheckBooksAchievementAsync(user);
                if (ach.Count > 0)
                {
                    await Db.SaveChangesAsync();
                    TempData["Success"] = "Новое достижение: " + string.Join(", ", ach);
                }
            }
            return RedirectToAction(nameof(Hall));
        }

        // confirm — слово «подтвердить» из модального окна (проверяется и на сервере)
        [HttpPost]
        public async Task<IActionResult> Unselect(int id, string? confirm)
        {
            var uid = Uid;
            var us = await Db.UserSubjects.Include(x => x.Subject)
                .FirstOrDefaultAsync(x => x.UserId == uid && x.SubjectId == id);
            if (us == null) return RedirectToAction(nameof(Hall));

            if (GameService.MandatoryCodes.Contains(us.Subject.Code))
            {
                TempData["Error"] = "Эта Первооснова входит в основное обучение Академии: от неё нельзя отказаться.";
                return RedirectToAction(nameof(Hall));
            }

            if (!string.Equals((confirm ?? "").Trim(), "подтвердить", StringComparison.OrdinalIgnoreCase))
            {
                TempData["Error"] = "Чтобы отказаться от древнего знания, введи слово «подтвердить».";
                return RedirectToAction(nameof(Hall));
            }

            if (await Db.UserProgress.AnyAsync(p => p.UserId == uid && p.Node.Level.SubjectId == id))
            {
                TempData["Error"] = "Путь по этой книге уже начат — отказаться от неё нельзя.";
            }
            else
            {
                Db.UserSubjects.Remove(us);
                await Db.SaveChangesAsync();
            }
            return RedirectToAction(nameof(Hall));
        }
    }

    // ---------- Тернистый путь ----------
    public class PathController : AcademyBaseController
    {
        public PathController(AppDbContext db, GameService game) : base(db, game) { }

        // /Path/Index/{id предмета}?level=1
        public async Task<IActionResult> Index(int id, int? level)
        {
            var uid = Uid;
            var us = await Db.UserSubjects.AsNoTracking().Include(x => x.Subject)
                .FirstOrDefaultAsync(x => x.UserId == uid && x.SubjectId == id);
            if (us == null) return RedirectToAction("Hall", "Home");

            var items = await Game.GetPathAsync(uid, id);
            var current = items.FirstOrDefault(i => !i.Completed);
            var active = level ?? current?.Node.Level.Number ?? 4;
            if (active < 1 || active > 4) active = 1;

            return View(new PathVm
            {
                Subject = us.Subject,
                Items = items,
                ActiveLevel = active,
                CurrentNodeId = current?.Node.Id,
                Percent = items.Count == 0 ? 0 : items.Count(i => i.Completed) * 100 / items.Count,
                Bookmarks = await Db.UserBookmarks.CountAsync(b => b.UserId == uid && b.Node.Level.SubjectId == id),
                Mistakes = await Db.UserMistakes.CountAsync(m => m.UserId == uid && !m.IsResolved && m.Question.SubjectId == id),
                BossDefeated = us.BossDefeated
            });
        }
    }
}
