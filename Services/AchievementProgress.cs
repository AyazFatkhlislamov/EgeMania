using EgeMania.Data;
using EgeMania.Models;
using Microsoft.EntityFrameworkCore;

namespace EgeMania.Services
{
    // Прогресс достижений для полосок в профиле.
    // Для одноразовых событий (например, «Первая кровь») счётчика в БД нет, поэтому у них 0 / 1.
    public static class AchievementProgress
    {
        public static async Task<Dictionary<string, (int Current, int Target)>> LoadAsync(AppDbContext db, User user)
        {
            var uid = user.Id;
            var r = new Dictionary<string, (int Current, int Target)>();

            var subs = await db.UserSubjects.AsNoTracking().Where(x => x.UserId == uid).ToListAsync();
            var bosses = subs.Count(x => x.BossDefeated);
            var artifacts = subs.Count(x => x.ArtifactObtained);
            var resolved = await db.UserMistakes.CountAsync(m => m.UserId == uid && m.IsResolved);
            var marks = await db.UserBookmarks.CountAsync(b => b.UserId == uid);

            var noteTotals = await db.PathNodes
                .Where(n => n.NodeType == NodeTypes.Note)
                .GroupBy(n => n.Level.SubjectId)
                .Select(g => new { SubjectId = g.Key, C = g.Count() })
                .ToListAsync();
            var noteDone = await db.UserProgress
                .Where(p => p.UserId == uid && p.IsCompleted && p.Node.NodeType == NodeTypes.Note)
                .GroupBy(p => p.Node.Level.SubjectId)
                .Select(g => new { SubjectId = g.Key, C = g.Count() })
                .ToListAsync();

            // «Хранитель знаний»: лучшая из выбранных книг по доле изученных конспектов
            var mine = subs.Select(s => s.SubjectId).ToHashSet();
            var best = (Current: 0, Target: 1);
            var bestRatio = -1.0;
            foreach (var t in noteTotals.Where(t => mine.Contains(t.SubjectId)))
            {
                var d = noteDone.FirstOrDefault(x => x.SubjectId == t.SubjectId)?.C ?? 0;
                var ratio = t.C == 0 ? 0 : (double)d / t.C;
                if (ratio > bestRatio)
                {
                    bestRatio = ratio;
                    best = (Math.Min(d, t.C), Math.Max(1, t.C));
                }
            }
            if (bestRatio < 0 && noteTotals.Count > 0) best = (0, noteTotals.Max(t => t.C));

            r["first_spell"] = (Math.Min(noteDone.Sum(x => x.C), 1), 1);
            r["lore_master"] = best;
            r["streak_7"] = (Math.Min(user.StreakDays, 7), 7);
            r["keeper_down"] = (Math.Min(bosses, 1), 1);
            r["collector"] = (Math.Min(artifacts, 4), 4);
            r["chosen"] = (user.FinalBossDefeated ? 1 : 0, 1);
            r["mistakes_5"] = (Math.Min(resolved, 5), 5);
            r["scroll_keeper"] = (Math.Min(marks, 3), 3);
            r["four_elements"] = (Math.Min(subs.Count, 4), 4);
            return r;
        }
    }
}
