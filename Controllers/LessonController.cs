using System.Text.Json;
using EgeMania.Data;
using EgeMania.Models;
using EgeMania.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EgeMania.Controllers
{
    public class LessonController : AcademyBaseController
    {
        private readonly IWebHostEnvironment _env;

        public LessonController(AppDbContext db, GameService game, IWebHostEnvironment env) : base(db, game)
        {
            _env = env;
        }

        private static string Key(int nodeId) => "test_" + nodeId;

        private Dictionary<int, bool> LoadAnswers(int nodeId)
        {
            var json = HttpContext.Session.GetString(Key(nodeId));
            return json == null
                ? new Dictionary<int, bool>()
                : JsonSerializer.Deserialize<Dictionary<int, bool>>(json) ?? new Dictionary<int, bool>();
        }

        // Тест — свои задания; экзамен — все задания модуля
        private Task<List<Question>> LoadQuestionsAsync(PathNode node)
        {
            var nodeId = node.Id;
            var levelId = node.LevelId;
            var query = node.NodeType == NodeTypes.Exam
                ? Db.Questions.Where(q => q.Node!.LevelId == levelId)
                : Db.Questions.Where(q => q.NodeId == nodeId);
            return query.AsNoTracking().OrderBy(q => q.Id).ToListAsync();
        }

        // /Lesson/Open/{id узла}
        public async Task<IActionResult> Open(int id)
        {
            var uid = Uid;
            var node = await Game.GetAccessibleNodeAsync(uid, id);
            if (node == null)
            {
                TempData["Error"] = "Этот этап пути ещё закрыт.";
                return RedirectToAction("Hall", "Home");
            }

            var subject = node.Level.Subject;
            if (node.NodeType == NodeTypes.Boss)
                return RedirectToAction("Start", "Battle", new { id = subject.Id });

            if (node.NodeType == NodeTypes.Note)
            {
                return View("Note", new NoteVm
                {
                    Node = node,
                    Subject = subject,
                    Bookmarked = await Db.UserBookmarks.AnyAsync(b => b.UserId == uid && b.NodeId == id),
                    Completed = await Db.UserProgress.AnyAsync(p => p.UserId == uid && p.NodeId == id && p.IsCompleted)
                });
            }

            var questions = await LoadQuestionsAsync(node);
            HttpContext.Session.Remove(Key(id));
            return View("Test", new TestVm
            {
                Node = node,
                Subject = subject,
                Questions = questions.Select(QuestionDto.From).ToList(),
                Source = node.NodeType == NodeTypes.Exam ? "exam" : "test",
                PassPercent = node.NodeType == NodeTypes.Exam ? 65 : 50
            });
        }

        // Завершить конспект (или пустой тест у ещё не наполненного предмета)
        [HttpPost]
        public async Task<IActionResult> Complete(int id)
        {
            var node = await Game.GetAccessibleNodeAsync(Uid, id);
            if (node == null) return RedirectToAction("Hall", "Home");

            var isNote = node.NodeType == NodeTypes.Note;
            if (node.NodeType == NodeTypes.Boss ||
                (!isNote && (await LoadQuestionsAsync(node)).Count > 0))
                return RedirectToAction(nameof(Open), new { id });

            var user = await CurrentUserAsync();
            var uid = user.Id;
            var subjectId = node.Level.SubjectId;

            var xp = await Game.CompleteNodeAsync(user, node, 100, true);
            await Game.TouchStreakAsync(user);
            if (isNote) await Game.GrantAsync(user, "first_spell");
            await Db.SaveChangesAsync();

            if (isNote)
            {
                var total = await Db.PathNodes.CountAsync(n =>
                    n.Level.SubjectId == subjectId && n.NodeType == NodeTypes.Note);
                var done = await Db.UserProgress.CountAsync(p =>
                    p.UserId == uid && p.IsCompleted &&
                    p.Node.NodeType == NodeTypes.Note && p.Node.Level.SubjectId == subjectId);
                if (total > 0 && done >= total && await Game.GrantAsync(user, "lore_master") != null)
                    await Db.SaveChangesAsync();
            }

            if (xp > 0) TempData["Success"] = $"Этап пройден: +{xp} XP";
            return RedirectToAction("Index", "Path", new { id = subjectId, level = node.Level.Number });
        }

        // Проверка ответа без перезагрузки (тест, экзамен, испытания, работа над ошибками)
        [HttpPost]
        public async Task<IActionResult> Answer([FromBody] AnswerRequest req)
        {
            var uid = Uid;
            var q = await Db.Questions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == req.QuestionId);
            if (q == null) return NotFound();

            var subjectId = q.SubjectId;
            if (!await Db.UserSubjects.AnyAsync(us => us.UserId == uid && us.SubjectId == subjectId))
                return StatusCode(403);

            var ok = GameService.IsCorrect(q, req.Answer);
            var source = req.Source is "test" or "exam" or "trial" or "mistake" ? req.Source : "test";
            var newAchievements = new List<string>();

            if (source == "mistake")
            {
                if (ok)
                {
                    var qid = q.Id;
                    var open = await Db.UserMistakes
                        .Where(m => m.UserId == uid && m.QuestionId == qid && !m.IsResolved)
                        .ToListAsync();
                    if (open.Count > 0)
                    {
                        open.ForEach(m => m.IsResolved = true);
                        await Db.SaveChangesAsync();
                        var user = await CurrentUserAsync();
                        newAchievements.AddRange(await Game.CheckMistakeAchievementsAsync(user));
                    }
                }
            }
            else if (!ok)
            {
                await Game.AddMistakeAsync(uid, q.Id, req.Answer, source);
            }

            // Засчитывается только первый ответ на задание
            if (req.NodeId is int nodeId && (source is "test" or "exam"))
            {
                var answers = LoadAnswers(nodeId);
                if (!answers.ContainsKey(q.Id))
                {
                    answers[q.Id] = ok;
                    HttpContext.Session.SetString(Key(nodeId), JsonSerializer.Serialize(answers));
                }
            }

            // Испытание: сервер запоминает первый ответ на каждое задание
            if (source == "trial")
            {
                var t = GameService.LoadTrial(HttpContext.Session);
                if (t != null && !t.Finished && t.Ids.Contains(q.Id) && !t.Answers.ContainsKey(q.Id))
                {
                    t.Answers[q.Id] = ok;
                    GameService.SaveTrial(HttpContext.Session, t);
                }
            }

            await Db.SaveChangesAsync();
            return Json(new
            {
                correct = ok,
                correctAnswer = GameService.CorrectText(q),
                explanation = q.Explanation,
                newAchievements
            });
        }

        // DEV: показать правильный ответ (работает только в режиме Development, ничего не записывает)
        [HttpPost]
        public async Task<IActionResult> ShowAnswer([FromBody] ShowAnswerRequest req)
        {
            if (!_env.IsDevelopment()) return NotFound();

            var uid = Uid;
            var q = await Db.Questions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == req.QuestionId);
            if (q == null) return NotFound();

            var subjectId = q.SubjectId;
            if (!await Db.UserSubjects.AnyAsync(us => us.UserId == uid && us.SubjectId == subjectId))
                return StatusCode(403);

            return Json(new
            {
                correctAnswer = GameService.CorrectText(q),
                rawAnswer = q.CorrectAnswer,
                explanation = q.Explanation
            });
        }

        // Завершение теста или экзамена
        [HttpPost]
        public async Task<IActionResult> Finish(int id)
        {
            var node = await Game.GetAccessibleNodeAsync(Uid, id);
            if (node == null || node.NodeType == NodeTypes.Note || node.NodeType == NodeTypes.Boss)
                return StatusCode(403);

            var questions = await LoadQuestionsAsync(node);
            var answers = LoadAnswers(id);
            var correct = questions.Count(q => answers.TryGetValue(q.Id, out var ok) && ok);
            var score = questions.Count == 0 ? 100 : correct * 100 / questions.Count;
            var need = node.NodeType == NodeTypes.Exam ? 65 : 50;
            var passed = score >= need;

            var user = await CurrentUserAsync();
            var xp = await Game.CompleteNodeAsync(user, node, score, passed);
            await Game.TouchStreakAsync(user);

            var newAchievements = new List<string>();
            if (passed && node.NodeType == NodeTypes.Exam && questions.Count > 0 && score == 100)
                newAchievements.AddRange(await Game.GrantAllAsync(user, "module_ace"));

            await Db.SaveChangesAsync();
            HttpContext.Session.Remove(Key(id));

            return Json(new
            {
                passed,
                score,
                correct,
                total = questions.Count,
                xp,
                rank = Ranks.GetTitle(user.Xp),
                newAchievements,
                retryUrl = Url.Action(nameof(Open), new { id }),
                pathUrl = Url.Action("Index", "Path", new { id = node.Level.SubjectId, level = node.Level.Number })
            });
        }

        // Закладка: добавить или убрать
        [HttpPost]
        public async Task<IActionResult> Bookmark([FromBody] BookmarkRequest req)
        {
            var uid = Uid;
            var nodeId = req.NodeId;
            var existing = await Db.UserBookmarks.FirstOrDefaultAsync(b => b.UserId == uid && b.NodeId == nodeId);
            var newAchievements = new List<string>();

            if (existing != null)
            {
                Db.UserBookmarks.Remove(existing);
                await Db.SaveChangesAsync();
            }
            else
            {
                if (await Game.GetAccessibleNodeAsync(uid, nodeId) == null) return StatusCode(403);
                Db.UserBookmarks.Add(new UserBookmark { UserId = uid, NodeId = nodeId });
                await Db.SaveChangesAsync();

                var user = await CurrentUserAsync();
                newAchievements.AddRange(await Game.CheckBookmarkAchievementsAsync(user));
                await Db.SaveChangesAsync();
            }

            return Json(new { bookmarked = existing == null, newAchievements });
        }
    }
}
