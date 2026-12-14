using System.Text.Json;
using EgeMania.Data;
using EgeMania.Models;
using EgeMania.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EgeMania.Controllers
{
    public class BattleController : AcademyBaseController
    {
        private const string Key = "battle";
        private const int MaxHearts = 3;
        private readonly IWebHostEnvironment _env;

        public BattleController(AppDbContext db, GameService game, IWebHostEnvironment env) : base(db, game)
        {
            _env = env;
        }

        private BattleState? Load()
        {
            var json = HttpContext.Session.GetString(Key);
            return json == null ? null : JsonSerializer.Deserialize<BattleState>(json);
        }

        private void Save(BattleState s) =>
            HttpContext.Session.SetString(Key, JsonSerializer.Serialize(s));

        private static string Line(BattleState s)
        {
            if (s.Finished) return s.Won ? "Нет... Этого не может быть..." : "Тебе недостаточно сил, чтобы одолеть меня!";
            return s.Phase switch
            {
                1 => "Твой разум слаб. Покажи, чему тебя учили.",
                2 => "Неплохо, ученик. Но это была лишь разминка!",
                _ => "Довольно! Познай истинную мощь Первоосновы!"
            };
        }

        // Сколько осталось ждать до реванша
        private static TimeSpan CooldownLeft(DateTime? until) =>
            until is DateTime u && u > DateTime.Now ? u - DateTime.Now : TimeSpan.Zero;

        private static string CooldownMessage(TimeSpan left)
        {
            var sec = (int)Math.Ceiling(left.TotalSeconds);
            return $"Колдун залечивает раны. Отдохни и повтори конспекты: до реванша осталось {sec / 60}:{sec % 60:00}.";
        }

        // Выбор следующего задания: по фазе, без повторов; sameAs — для плаща-невидимки
        private async Task<int> PickAsync(BattleState s, Question? sameAs = null)
        {
            var uid = Uid;
            var subjectId = s.SubjectId;
            var query = s.IsFinal
                ? Db.Questions.Where(q => Db.UserSubjects.Any(us =>
                      us.UserId == uid && us.ArtifactObtained && us.SubjectId == q.SubjectId))
                : Db.Questions.Where(q => q.SubjectId == subjectId);

            var all = await query
                .Select(q => new { q.Id, q.Difficulty, q.EgeTaskNumber, q.SubjectId })
                .ToListAsync();

            var fresh = all.Where(q => !s.UsedIds.Contains(q.Id)).ToList();
            if (fresh.Count == 0)
            {
                s.UsedIds.Clear();
                fresh = all;
            }

            var pick = sameAs == null
                ? fresh.Where(q => false).ToList()
                : fresh.Where(q => q.EgeTaskNumber == sameAs.EgeTaskNumber && q.SubjectId == sameAs.SubjectId).ToList();
            if (pick.Count == 0) pick = fresh.Where(q => q.Difficulty == s.Phase).ToList();
            if (pick.Count == 0) pick = fresh;

            var id = pick[Random.Shared.Next(pick.Count)].Id;
            s.UsedIds.Add(id);
            return id;
        }

        // /Battle/Start/{id предмета}
        public async Task<IActionResult> Start(int id)
        {
            var user = await CurrentUserAsync();
            var uid = user.Id;
            var us = await Db.UserSubjects.Include(x => x.Subject)
                .FirstOrDefaultAsync(x => x.UserId == uid && x.SubjectId == id);
            if (us == null) return RedirectToAction("Hall", "Home");

            var path = await Game.GetPathAsync(uid, id);
            var boss = path.FirstOrDefault(p => p.Node.NodeType == NodeTypes.Boss);
            if (boss == null || !boss.Unlocked)
            {
                TempData["Error"] = "Сначала сдай экзамен модуля «Закрепление».";
                return RedirectToAction("Index", "Path", new { id });
            }
            if (!await Db.Questions.AnyAsync(q => q.SubjectId == id))
            {
                TempData["Error"] = "Колдун этой Первоосновы ещё не готов к бою: задания не добавлены.";
                return RedirectToAction("Index", "Path", new { id });
            }

            var left = CooldownLeft(us.BossCooldownUntil);
            if (left > TimeSpan.Zero)
            {
                TempData["Error"] = CooldownMessage(left);
                return RedirectToAction("Index", "Path", new { id });
            }

            us.BossCooldownUntil = null;
            us.BossAttempts++;
            var s = new BattleState
            {
                SubjectId = id,
                BossNodeId = boss.Node.Id,
                BossName = us.Subject.WizardName,
                BossTitle = "Хранитель Первоосновы: " + us.Subject.Name,
                ArtifactName = us.Subject.ArtifactName,
                BossMaxHp = 9,
                BossHp = 9,
                Hearts = MaxHearts,
                StartHearts = MaxHearts,
                RankBefore = Ranks.GetTitle(user.Xp)
            };
            s.CurrentQuestionId = await PickAsync(s);

            await Db.SaveChangesAsync();
            Save(s);
            return RedirectToAction(nameof(Index));
        }

        // Финальное испытание: Великий Искуситель
        public async Task<IActionResult> StartFinal()
        {
            var user = await CurrentUserAsync();
            var uid = user.Id;
            var artifacts = await Db.UserSubjects.CountAsync(x => x.UserId == uid && x.ArtifactObtained);
            if (artifacts < 4)
            {
                TempData["Error"] = "Алтарь молчит: нужно собрать 4 Артефакта Первооснов.";
                return RedirectToAction("Altar", "Academy");
            }

            var left = CooldownLeft(user.FinalBossCooldownUntil);
            if (left > TimeSpan.Zero)
            {
                TempData["Error"] = CooldownMessage(left).Replace("Колдун залечивает раны", "Великий Искуситель восстанавливает силы");
                return RedirectToAction("Altar", "Academy");
            }
            user.FinalBossCooldownUntil = null;

            var s = new BattleState
            {
                IsFinal = true,
                BossName = "Великий Искуситель",
                BossTitle = "Дух, породивший тьму",
                BossMaxHp = 12,
                BossHp = 12,
                Hearts = MaxHearts,
                StartHearts = MaxHearts,
                RankBefore = Ranks.GetTitle(user.Xp)
            };
            s.CurrentQuestionId = await PickAsync(s);

            await Db.SaveChangesAsync();
            Save(s);
            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Index()
        {
            var s = Load();
            if (s == null) return RedirectToAction("Hall", "Home");
            if (s.Finished) return RedirectToAction(nameof(Result));

            var qid = s.CurrentQuestionId;
            var q = await Db.Questions.AsNoTracking().FirstAsync(x => x.Id == qid);
            return View(new BattleVm { State = s, Question = QuestionDto.From(q), Line = Line(s) });
        }

        [HttpPost]
        public async Task<IActionResult> Answer([FromBody] BattleAnswerRequest req)
        {
            var s = Load();
            if (s == null || s.Finished) return BadRequest();

            var user = await CurrentUserAsync();
            var qid = s.CurrentQuestionId;
            var q = await Db.Questions.AsNoTracking().FirstAsync(x => x.Id == qid);
            var ok = GameService.IsCorrect(q, req.Answer);
            var comboStrike = false;

            if (ok)
            {
                s.Correct++;
                s.Combo++;
                var damage = 1;
                if (s.Combo >= 3)
                {
                    damage = 2;
                    s.Combo = 0;
                    comboStrike = true;
                    s.ComboStrikes++;
                    await GrantAsync(s, user, "combo");
                    if (s.ComboStrikes >= 2) await GrantAsync(s, user, "combo_master");
                }
                s.BossHp = Math.Max(0, s.BossHp - damage);
            }
            else
            {
                s.Wrong++;
                s.Combo = 0;
                s.Hearts = Math.Max(0, s.Hearts - 1);
                s.MistakeIds.Add(q.Id);
                await Game.AddMistakeAsync(user.Id, q.Id, req.Answer, s.IsFinal ? "final" : "boss");
            }

            var r = new Dictionary<string, object?>
            {
                ["correct"] = ok,
                ["comboStrike"] = comboStrike,
                ["correctAnswer"] = GameService.CorrectText(q),
                ["explanation"] = q.Explanation
            };
            return await RespondAsync(s, user, r, advance: true);
        }

        // DEV: показать правильный ответ текущего задания (только в Development, ничего не меняет)
        [HttpPost]
        public async Task<IActionResult> ShowAnswer()
        {
            if (!_env.IsDevelopment()) return NotFound();

            var s = Load();
            if (s == null || s.Finished) return BadRequest();

            var qid = s.CurrentQuestionId;
            var q = await Db.Questions.AsNoTracking().FirstAsync(x => x.Id == qid);
            return Json(new
            {
                correctAnswer = GameService.CorrectText(q),
                rawAnswer = q.CorrectAnswer,
                explanation = q.Explanation
            });
        }

        [HttpPost]
        public async Task<IActionResult> Artifact([FromBody] ArtifactRequest req)
        {
            var s = Load();
            if (s == null || s.Finished) return BadRequest();

            var user = await CurrentUserAsync();
            var qid = s.CurrentQuestionId;
            var q = await Db.Questions.AsNoTracking().FirstAsync(x => x.Id == qid);
            var r = new Dictionary<string, object?> { ["type"] = req.Type };
            var advance = false;

            switch (req.Type)
            {
                case "cloak":
                    if (s.CloakUsed) return BadRequest();
                    s.CloakUsed = true;
                    s.CurrentQuestionId = await PickAsync(s, q);
                    r["message"] = "Плащ-невидимка укрыл тебя: колдун сменил атаку.";
                    break;

                case "wand":
                    if (s.WandUsed) return BadRequest();
                    s.WandUsed = true;
                    s.BossHp = Math.Max(0, s.BossHp - 1);
                    advance = true;
                    r["message"] = "Магическая палочка отбила атаку и ранила колдуна.";
                    break;

                case "book":
                    if (s.BookUsed) return BadRequest();
                    s.BookUsed = true;
                    var egeNo = q.EgeTaskNumber;
                    var subjectId = q.SubjectId;
                    var note = await Db.PathNodes.AsNoTracking().FirstOrDefaultAsync(n =>
                        n.NodeType == NodeTypes.Note && n.EgeTaskNumber == egeNo && n.Level.SubjectId == subjectId);
                    // FormulaText теперь HTML (<sup>, <sub>, <br>): клиент безопасно отображает только эти теги
                    var parts = new[] { note?.Title == null ? null : note.Title + ".", note?.FormulaText, note?.RememberText, q.Hint };
                    r["hint"] = string.Join(" ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
                    r["message"] = "Древняя книга знаний раскрылась на нужной странице.";
                    break;

                case "mushroom":
                    if (s.MushroomUsed) return BadRequest();
                    s.MushroomUsed = true;
                    if (Random.Shared.Next(2) == 0)
                    {
                        r["hint"] = q.Hint ?? "Гриб молчит, но ты чувствуешь прилив уверенности.";
                        r["message"] = "Гриб оказался добрым: держи подсказку.";
                    }
                    else
                    {
                        s.Hearts = Math.Max(0, s.Hearts - 1);
                        r["message"] = "Гриб оказался ядовитым: ты теряешь сердце.";
                    }
                    break;

                default:
                    return BadRequest();
            }

            return await RespondAsync(s, user, r, advance);
        }

        // Общий хвост хода: победа, поражение или следующее задание
        private async Task<IActionResult> RespondAsync(BattleState s, User user, Dictionary<string, object?> r, bool advance)
        {
            if (s.BossHp <= 0) await WinAsync(s, user);
            else if (s.Hearts <= 0) await LoseAsync(s, user);
            else if (advance) s.CurrentQuestionId = await PickAsync(s);

            await Db.SaveChangesAsync();
            Save(s);

            r["hearts"] = s.Hearts;
            r["bossHp"] = s.BossHp;
            r["bossMaxHp"] = s.BossMaxHp;
            r["phase"] = s.Phase;
            r["combo"] = s.Combo;
            r["line"] = Line(s);
            r["finished"] = s.Finished;
            r["resultUrl"] = Url.Action(nameof(Result));
            r["used"] = new { cloak = s.CloakUsed, wand = s.WandUsed, book = s.BookUsed, mushroom = s.MushroomUsed };

            if (!s.Finished)
            {
                var qid = s.CurrentQuestionId;
                var next = await Db.Questions.AsNoTracking().FirstAsync(x => x.Id == qid);
                r["question"] = QuestionDto.From(next);
            }
            return Json(r);
        }

        private async Task GrantAsync(BattleState s, User user, string code)
        {
            var a = await Game.GrantAsync(user, code);
            if (a == null) return;
            s.NewAchievements.Add(a.Title);
            s.XpGained += a.XpReward;
        }

        // Поражение: бой окончен, до реванша нужно подождать
        private async Task LoseAsync(BattleState s, User user)
        {
            s.Finished = true;
            s.Won = false;

            var until = DateTime.Now.AddMinutes(GameRules.BossCooldownMinutes);
            if (s.IsFinal)
            {
                user.FinalBossCooldownUntil = until;
                return;
            }

            var uid = user.Id;
            var subjectId = s.SubjectId;
            var us = await Db.UserSubjects.FirstOrDefaultAsync(x => x.UserId == uid && x.SubjectId == subjectId);
            if (us != null) us.BossCooldownUntil = until;
        }

        private async Task WinAsync(BattleState s, User user)
        {
            s.Finished = true;
            s.Won = true;
            var uid = user.Id;

            if (s.IsFinal)
            {
                if (!user.FinalBossDefeated)
                {
                    user.FinalBossDefeated = true;
                    user.Xp += 500;
                    s.XpGained += 500;
                }
                user.FinalBossCooldownUntil = null;
                await GrantAsync(s, user, "chosen");
                return;
            }

            var subjectId = s.SubjectId;
            var us = await Db.UserSubjects.Include(x => x.Subject)
                .FirstAsync(x => x.UserId == uid && x.SubjectId == subjectId);
            us.BossCooldownUntil = null;
            if (!us.BossDefeated)
            {
                us.BossDefeated = true;
                us.ArtifactObtained = true;
                us.BossDefeatedAt = DateTime.Now;
            }

            var nodeId = s.BossNodeId;
            var node = await Db.PathNodes.AsNoTracking().FirstAsync(n => n.Id == nodeId);
            s.XpGained += await Game.CompleteNodeAsync(user, node, 100, true);

            await GrantAsync(s, user, "keeper_down");
            if (s.Hearts == s.StartHearts) await GrantAsync(s, user, "no_scratch");
            if (us.Subject.Code == "physics") await GrantAsync(s, user, "storm");
            if (us.Subject.Code == "chemistry") await GrantAsync(s, user, "alchemist");

            var others = await Db.UserSubjects.CountAsync(x =>
                x.UserId == uid && x.ArtifactObtained && x.SubjectId != subjectId);
            if (others + 1 >= 4) await GrantAsync(s, user, "collector");
        }

        // Победа или Кабинет профессора
        public async Task<IActionResult> Result()
        {
            var s = Load();
            if (s == null) return RedirectToAction("Hall", "Home");
            if (!s.Finished) return RedirectToAction(nameof(Index));

            var user = await CurrentUserAsync();
            var uid = user.Id;

            // После поражения: сколько секунд осталось до реванша
            var cooldown = 0;
            if (!s.Won)
            {
                DateTime? until;
                if (s.IsFinal)
                {
                    until = user.FinalBossCooldownUntil;
                }
                else
                {
                    var sid = s.SubjectId;
                    until = await Db.UserSubjects.AsNoTracking()
                        .Where(x => x.UserId == uid && x.SubjectId == sid)
                        .Select(x => x.BossCooldownUntil)
                        .FirstOrDefaultAsync();
                }
                cooldown = (int)Math.Ceiling(CooldownLeft(until).TotalSeconds);
            }

            var mistakes = new List<Question>();
            foreach (var id in s.MistakeIds.Distinct())
            {
                var q = await Db.Questions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
                if (q != null) mistakes.Add(q);
            }

            var vm = new BattleResultVm
            {
                State = s,
                Mistakes = mistakes,
                RankNow = Ranks.GetTitle(user.Xp),
                CooldownSeconds = cooldown,
                RetryUrl = (s.IsFinal
                    ? Url.Action(nameof(StartFinal))
                    : Url.Action(nameof(Start), new { id = s.SubjectId })) ?? "/"
            };
            return View(s.Won ? "Victory" : "Defeat", vm);
        }
    }
}
