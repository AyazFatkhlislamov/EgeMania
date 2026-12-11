using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using EgeMania.Data;
using EgeMania.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace EgeMania.Services
{
    public static class ClaimsExtensions
    {
        public static int GetUserId(this ClaimsPrincipal p) =>
            int.Parse(p.FindFirstValue(ClaimTypes.NameIdentifier)!);
    }

    public class GameService
    {
        private readonly AppDbContext _db;
        public GameService(AppDbContext db) => _db = db;

        // Обязательные Первоосновы: входят в основное обучение, от них нельзя отказаться
        public static readonly string[] MandatoryCodes = { "russian", "math" };

        // ---------- Проверка ответа ----------
        public static string Normalize(string? s) =>
            (s ?? "").Trim().ToLowerInvariant()
                .Replace(" ", "").Replace(',', '.').Replace('−', '-').Replace('–', '-');

        public static bool IsCorrect(Question q, string? answer)
        {
            var a = Normalize(answer);
            var c = Normalize(q.CorrectAnswer);
            if (a.Length == 0) return false;

            const NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
            if (decimal.TryParse(a, style, CultureInfo.InvariantCulture, out var x) &&
                decimal.TryParse(c, style, CultureInfo.InvariantCulture, out var y))
                return x == y;

            return a == c;
        }

        // Правильный ответ в виде, понятном ученику
        public static string CorrectText(Question q)
        {
            if (q.QuestionType != "choice") return q.CorrectAnswer.Replace('.', ',');
            return (q.CorrectAnswer switch
            {
                "A" => q.OptionA,
                "B" => q.OptionB,
                "C" => q.OptionC,
                _ => q.OptionD
            }) ?? "";
        }

        // ---------- Путь ----------
        public async Task<List<PathItem>> GetPathAsync(int userId, int subjectId)
        {
            var nodes = await _db.PathNodes.AsNoTracking()
                .Include(n => n.Level)
                .Where(n => n.Level.SubjectId == subjectId)
                .OrderBy(n => n.Level.Number).ThenBy(n => n.OrderIndex)
                .ToListAsync();

            var done = (await _db.UserProgress.AsNoTracking()
                .Where(p => p.UserId == userId && p.IsCompleted && p.Node.Level.SubjectId == subjectId)
                .Select(p => p.NodeId)
                .ToListAsync()).ToHashSet();

            var result = new List<PathItem>();
            var prevDone = true;
            foreach (var n in nodes)
            {
                var d = done.Contains(n.Id);
                result.Add(new PathItem { Node = n, Completed = d, Unlocked = d || prevDone });
                prevDone = d;
            }
            return result;
        }

        // Узел, если он принадлежит выбранной книге и уже открыт; иначе null
        public async Task<PathNode?> GetAccessibleNodeAsync(int userId, int nodeId)
        {
            var node = await _db.PathNodes.AsNoTracking()
                .Include(n => n.Level).ThenInclude(l => l.Subject)
                .FirstOrDefaultAsync(n => n.Id == nodeId);
            if (node == null) return null;

            var subjectId = node.Level.SubjectId;
            if (!await _db.UserSubjects.AnyAsync(us => us.UserId == userId && us.SubjectId == subjectId))
                return null;

            var path = await GetPathAsync(userId, subjectId);
            return path.Any(p => p.Node.Id == nodeId && p.Unlocked) ? node : null;
        }

        // Возвращает начисленный опыт (0, если узел уже был пройден или не сдан)
        public async Task<int> CompleteNodeAsync(User user, PathNode node, int score, bool passed)
        {
            var userId = user.Id;
            var nodeId = node.Id;
            var p = await _db.UserProgress.FirstOrDefaultAsync(x => x.UserId == userId && x.NodeId == nodeId);
            if (p == null)
            {
                p = new UserProgress { UserId = userId, NodeId = nodeId };
                _db.UserProgress.Add(p);
            }

            p.Attempts++;
            if (score > p.BestScore) p.BestScore = score;

            var gained = 0;
            if (passed && !p.IsCompleted)
            {
                p.IsCompleted = true;
                p.CompletedAt = DateTime.Now;
                gained = node.XpReward;
                user.Xp += gained;
            }
            return gained;
        }

        public async Task<Dictionary<int, int>> GetSubjectPercentsAsync(int userId)
        {
            var totals = await _db.PathNodes
                .GroupBy(n => n.Level.SubjectId)
                .Select(g => new { SubjectId = g.Key, C = g.Count() })
                .ToListAsync();

            var done = await _db.UserProgress
                .Where(p => p.UserId == userId && p.IsCompleted)
                .GroupBy(p => p.Node.Level.SubjectId)
                .Select(g => new { SubjectId = g.Key, C = g.Count() })
                .ToListAsync();

            return totals.ToDictionary(
                t => t.SubjectId,
                t => t.C == 0 ? 0 : (done.FirstOrDefault(d => d.SubjectId == t.SubjectId)?.C ?? 0) * 100 / t.C);
        }

        // ---------- Достижения и серия ----------
        public async Task<Achievement?> GrantAsync(User user, string code)
        {
            var a = await _db.Achievements.FirstOrDefaultAsync(x => x.Code == code);
            if (a == null) return null;

            var userId = user.Id;
            var achId = a.Id;
            if (_db.UserAchievements.Local.Any(x => x.UserId == userId && x.AchievementId == achId)) return null;
            if (await _db.UserAchievements.AnyAsync(x => x.UserId == userId && x.AchievementId == achId)) return null;

            _db.UserAchievements.Add(new UserAchievement { UserId = userId, AchievementId = achId });
            user.Xp += a.XpReward;
            return a;
        }

        // Выдаёт несколько достижений, возвращает тексты для уведомлений
        public async Task<List<string>> GrantAllAsync(User user, params string[] codes)
        {
            var result = new List<string>();
            foreach (var code in codes)
            {
                var a = await GrantAsync(user, code);
                if (a != null) result.Add($"{a.Title} (+{a.XpReward} ОП)");
            }
            return result;
        }

        // «Хранитель свитков»: 3 конспекта в закладках (вызывать после SaveChanges)
        public async Task<List<string>> CheckBookmarkAchievementsAsync(User user)
        {
            var uid = user.Id;
            if (await _db.UserBookmarks.CountAsync(b => b.UserId == uid) >= 3)
                return await GrantAllAsync(user, "scroll_keeper");
            return new List<string>();
        }

        // «Работа над ошибками»: исправлено 5 ошибок (вызывать после SaveChanges)
        public async Task<List<string>> CheckMistakeAchievementsAsync(User user)
        {
            var uid = user.Id;
            if (await _db.UserMistakes.CountAsync(m => m.UserId == uid && m.IsResolved) >= 5)
                return await GrantAllAsync(user, "mistakes_5");
            return new List<string>();
        }

        // «Повелитель четырёх стихий»: выбрано 4 книги (вызывать после SaveChanges)
        public async Task<List<string>> CheckBooksAchievementAsync(User user)
        {
            var uid = user.Id;
            if (await _db.UserSubjects.CountAsync(x => x.UserId == uid) >= 4)
                return await GrantAllAsync(user, "four_elements");
            return new List<string>();
        }

        public async Task TouchStreakAsync(User user)
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            if (user.LastActivityDate == today) return;

            user.StreakDays = user.LastActivityDate == today.AddDays(-1) ? user.StreakDays + 1 : 1;
            user.LastActivityDate = today;
            if (user.StreakDays >= 7) await GrantAsync(user, "streak_7");
        }

        // ---------- Ошибки ----------
        public async Task AddMistakeAsync(int userId, int questionId, string? answer, string source)
        {
            if (_db.UserMistakes.Local.Any(m => m.UserId == userId && m.QuestionId == questionId && !m.IsResolved)) return;
            if (await _db.UserMistakes.AnyAsync(m => m.UserId == userId && m.QuestionId == questionId && !m.IsResolved)) return;

            if (answer != null && answer.Length > 200) answer = answer[..200];
            _db.UserMistakes.Add(new UserMistake
            {
                UserId = userId,
                QuestionId = questionId,
                UserAnswer = answer,
                Source = source
            });
        }

        // ---------- Зал испытаний (состояние хранится в сессии) ----------
        private const string TrialKey = "trial";

        public static TrialState? LoadTrial(ISession session)
        {
            var json = session.GetString(TrialKey);
            return json == null ? null : JsonSerializer.Deserialize<TrialState>(json);
        }

        public static void SaveTrial(ISession session, TrialState t) =>
            session.SetString(TrialKey, JsonSerializer.Serialize(t));

        // Бонусный опыт за прохождение испытания без ошибок
        public static int TrialBonus(int total) => total switch
        {
            <= 0 => 0,
            5 => 30,
            10 => 80,
            _ => total * 6
        };
    }
}
